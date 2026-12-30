using System.ComponentModel;
using System.Net;
using System.Text;
using System.Text.Json;
using McpAzureDevOps.Services;
using ModelContextProtocol.Server;

namespace McpAzureDevOps.Tools;

[McpServerToolType]
public sealed class WitTools
{
    private readonly AzureDevOpsClient _client;
    private readonly MutationGuard _writes;
    private const string Patch = "application/json-patch+json";
    private const int MaxBatchSize = 200;

    public WitTools(AzureDevOpsClient client, MutationGuard writes)
    {
        _client = client;
        _writes = writes;
    }

    [McpServerTool(Name = "wit_get_work_item"), Description("Obtém um work item pelo ID ou URL.")]
    public Task<string> GetWorkItem(
        [Description(EntityRefs.IdDescription)] JsonElement id,
        string? project = null,
        string? asOf = null,
        string? expand = null,
        string? fields = null)
    {
        var item = Resolve(id);
        return _client.GetAsync($"{Prefix(project ?? item.Project)}_apis/wit/workitems/{item.RequireId()}", QueryParams.Of(
            ("asOf", asOf),
            ("$expand", expand),
            ("fields", fields)));
    }

    [McpServerTool(Name = "wit_get_work_items_batch_by_ids"), Description("Obtém vários work items por IDs ou URLs separados por vírgula.")]
    public Task<string> GetWorkItemsBatchByIds(string project, string ids, string? fields = null)
    {
        var idList = ids.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(value => EntityRefs.Resolve(value, EntityKind.WorkItem, _client.Config).RequireId());
        return _client.PostAsync($"{Uri.EscapeDataString(project)}/_apis/wit/workitemsbatch", new
        {
            ids = idList,
            fields = string.IsNullOrWhiteSpace(fields) ? null : fields.Split(',', StringSplitOptions.TrimEntries),
        });
    }

    [McpServerTool(Name = "wit_get_work_item_type"), Description("Obtém o tipo de work item.")]
    public Task<string> GetWorkItemType(string project, string workItemType) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/wit/workitemtypes/{Uri.EscapeDataString(workItemType)}");

    [McpServerTool(Name = "wit_get_work_item_attachment"), Description("Obtém metadados/conteúdo de um anexo de work item.")]
    public async Task<string> GetWorkItemAttachment(string id, string? fileName = null, bool download = false)
    {
        var payload = await _client.GetAsync($"_apis/wit/attachments/{Uri.EscapeDataString(id)}", QueryParams.Of(
            ("fileName", fileName),
            ("download", download)));
        if (!download)
        {
            return JsonUtil.Serialize(new
            {
                id,
                fileName,
                download = false,
                bytes = payload.Length,
                content = (string?)null,
                note = "download=false omite o conteúdo. Passe download=true para o anexo, ainda sujeito a limite.",
            });
        }

        const int maxChars = 32_000;
        if (payload.Length <= maxChars)
        {
            return payload;
        }

        return payload[..maxChars] +
               $"\n[truncated] Exibidos {maxChars} de {payload.Length} caracteres. Use download=false para só metadados.";
    }

    [McpServerTool(Name = "wit_list_work_item_comments"), Description("Lista comentários de um work item.")]
    public Task<string> ListWorkItemComments([Description(EntityRefs.IdDescription)] JsonElement workItemId, string? project = null, int? top = null)
    {
        var item = Resolve(workItemId);
        return _client.GetAsync($"{RequiredProject(project, item)}/_apis/wit/workItems/{item.RequireId()}/comments", QueryParams.Of(("$top", top)), apiVersion: "7.1-preview.4");
    }

    [McpServerTool(Name = "wit_list_work_item_revisions"), Description("Lista revisões de um work item.")]
    public Task<string> ListWorkItemRevisions([Description(EntityRefs.IdDescription)] JsonElement workItemId, string? project = null, string? expand = null, int? skip = null, int? top = null)
    {
        var item = Resolve(workItemId);
        return _client.GetAsync($"{Prefix(project ?? item.Project)}_apis/wit/workItems/{item.RequireId()}/revisions", QueryParams.Of(
            ("$expand", expand),
            ("$skip", skip),
            ("$top", top)));
    }

    [McpServerTool(Name = "wit_my_work_items"), Description("Lista work items do usuário autenticado.")]
    public Task<string> MyWorkItems(string project, bool? includeCompleted = null, int? top = 50, string? type = "assignedtome") =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/work/predefinedQueries/{Uri.EscapeDataString(type ?? "assignedtome")}", QueryParams.Of(
            ("includeCompleted", includeCompleted),
            ("$top", top)), apiVersion: "7.1-preview.1");

    [McpServerTool(Name = "wit_get_work_items_for_iteration"), Description("Lista work items de uma iteração.")]
    public Task<string> GetWorkItemsForIteration(string project, string iterationId, string? team = null)
    {
        var teamPart = string.IsNullOrWhiteSpace(team) ? string.Empty : Uri.EscapeDataString(team) + "/";
        return _client.GetAsync($"{Uri.EscapeDataString(project)}/{teamPart}_apis/work/teamsettings/iterations/{Uri.EscapeDataString(iterationId)}/workitems");
    }

    [McpServerTool(Name = "wit_list_backlogs"), Description("Lista backlogs de um time.")]
    public Task<string> ListBacklogs(string project, string team) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/{Uri.EscapeDataString(team)}/_apis/work/backlogs");

    [McpServerTool(Name = "wit_list_backlog_work_items"), Description("Lista work items de um backlog.")]
    public Task<string> ListBacklogWorkItems(string project, string team, string backlogId) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/{Uri.EscapeDataString(team)}/_apis/work/backlogs/{Uri.EscapeDataString(backlogId)}/workItems");

    [McpServerTool(Name = "wit_get_query"), Description("Obtém uma query pelo ID ou caminho.")]
    public Task<string> GetQuery(string project, string query, int? depth = null, string? expand = null, bool? includeDeleted = null) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/wit/queries/{query.TrimStart('/')}", QueryParams.Of(
            ("$depth", depth),
            ("$expand", expand),
            ("$includeDeleted", includeDeleted)));

    [McpServerTool(Name = "wit_get_query_results_by_id"), Description("Executa uma query salva pelo ID.")]
    public Task<string> GetQueryResultsById(string id, string? project = null, string? team = null, bool? timePrecision = null, int? top = null)
    {
        var prefix = string.IsNullOrWhiteSpace(project) ? string.Empty : Uri.EscapeDataString(project) + "/";
        var teamPart = string.IsNullOrWhiteSpace(team) ? string.Empty : Uri.EscapeDataString(team) + "/";
        return _client.GetAsync($"{prefix}{teamPart}_apis/wit/wiql/{Uri.EscapeDataString(id)}", QueryParams.Of(
            ("timePrecision", timePrecision),
            ("$top", top)));
    }

    [McpServerTool(Name = "wit_query_by_wiql"), Description(
        "Executa WIQL (somente leitura). Ex: SELECT [System.Id] FROM WorkItems WHERE [System.AssignedTo] = @Me. " +
        "Sem project a consulta cobre todos os projetos acessíveis. Com fields, retorna os work items já detalhados (lotes de 200) e indica se o resultado foi truncado por top.")]
    public async Task<string> QueryByWiql(
        string wiql,
        string? project = null,
        int? top = 50,
        bool? timePrecision = null,
        [Description("Campos separados por vírgula para detalhar os IDs (ex.: System.Title,System.State,System.AssignedTo). Omitido: retorna a resposta WIQL bruta.")] string? fields = null)
    {
        if (string.IsNullOrWhiteSpace(fields))
        {
            var prefix = string.IsNullOrWhiteSpace(project) ? string.Empty : Uri.EscapeDataString(project) + "/";
            return await _client.PostAsync($"{prefix}_apis/wit/wiql", new { query = wiql }, QueryParams.Of(
                ("$top", top),
                ("timePrecision", timePrecision)));
        }

        var result = await QueryWithDetailsAsync(wiql, project, top ?? 50, fields.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), timePrecision);
        return JsonUtil.Serialize(new
        {
            status = result.IsComplete ? "success" : "partial",
            scope = new { organization = _client.Config.Organization, project },
            query = wiql,
            result.QueryType,
            returned = result.Items.Count,
            result.IsComplete,
            warnings = result.Warnings,
            workItems = result.Items,
            result.Relations,
        });
    }

    internal async Task<WiqlResult> QueryWithDetailsAsync(string wiql, string? project, int top, IReadOnlyList<string> fields, bool? timePrecision = null)
    {
        var prefix = string.IsNullOrWhiteSpace(project) ? string.Empty : Uri.EscapeDataString(project) + "/";
        using var doc = JsonDocument.Parse(await _client.PostAsync($"{prefix}_apis/wit/wiql", new { query = wiql }, QueryParams.Of(
            ("$top", top),
            ("timePrecision", timePrecision))));
        var root = doc.RootElement;
        var queryType = root.TryGetProperty("queryType", out var qt) ? qt.GetString() : null;
        var ids = new List<int>();
        object? relations = null;
        if (root.TryGetProperty("workItems", out var flat) && flat.ValueKind == JsonValueKind.Array)
        {
            ids.AddRange(flat.EnumerateArray().Select(w => w.GetProperty("id").GetInt32()));
        }
        else if (root.TryGetProperty("workItemRelations", out var links) && links.ValueKind == JsonValueKind.Array)
        {
            var pairs = links.EnumerateArray()
                .Select(l => new
                {
                    source = l.TryGetProperty("source", out var s) && s.ValueKind == JsonValueKind.Object ? s.GetProperty("id").GetInt32() : (int?)null,
                    target = l.GetProperty("target").GetProperty("id").GetInt32(),
                    rel = l.TryGetProperty("rel", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null,
                })
                .ToList();
            relations = pairs;
            ids.AddRange(pairs.Select(p => p.target));
            ids.AddRange(pairs.Where(p => p.source is not null).Select(p => p.source!.Value));
        }

        ids = ids.Distinct().ToList();
        var warnings = new List<string>();
        var isComplete = ids.Count < top;
        if (!isComplete)
        {
            warnings.Add($"A consulta retornou {ids.Count} IDs (= top). Pode haver mais resultados; aumente top ou refine o filtro.");
        }

        var items = await GetWorkItemsAsync(ids, fields);
        if (items.Count < ids.Count)
        {
            warnings.Add($"{ids.Count - items.Count} work item(s) não retornados no detalhamento (sem permissão ou removidos).");
        }

        return new WiqlResult(queryType, items, relations, isComplete, warnings);
    }

    internal async Task<List<JsonElement>> GetWorkItemsAsync(IEnumerable<int> ids, IReadOnlyList<string>? fields)
    {
        var items = new List<JsonElement>();
        foreach (var chunk in ids.Distinct().Chunk(MaxBatchSize))
        {
            using var batch = JsonDocument.Parse(await _client.PostAsync("_apis/wit/workitemsbatch", new
            {
                ids = chunk,
                fields = fields is { Count: > 0 } ? fields : null,
                errorPolicy = "omit",
            }));
            if (batch.RootElement.TryGetProperty("value", out var values) && values.ValueKind == JsonValueKind.Array)
            {
                items.AddRange(values.EnumerateArray().Where(v => v.ValueKind == JsonValueKind.Object).Select(v => v.Clone()));
            }
        }

        return items;
    }

    internal sealed record WiqlResult(string? QueryType, List<JsonElement> Items, object? Relations, bool IsComplete, List<string> Warnings);

    [McpServerTool(Name = "wit_create_work_item"), Description("Cria um work item. fields é JSON {campo:valor}.")]
    public Task<string> CreateWorkItem(string project, string workItemType, string fields, bool confirm = true)
    {
        _writes.EnsureAllowed("wit_create_work_item", confirm);
        return _client.PostAsync(
            $"{Uri.EscapeDataString(project)}/_apis/wit/workitems/${Uri.EscapeDataString(workItemType)}",
            ToPatch(fields),
            contentType: Patch);
    }

    [McpServerTool(Name = "wit_update_work_item"), Description("Atualiza campos de um work item. updates é JSON {campo:valor}.")]
    public Task<string> UpdateWorkItem([Description(EntityRefs.IdDescription)] JsonElement id, string updates, bool confirm = true, string? project = null)
    {
        _writes.EnsureAllowed("wit_update_work_item", confirm);
        var item = Resolve(id);
        return _client.PatchAsync($"{Prefix(project ?? item.Project)}_apis/wit/workitems/{item.RequireId()}", ToPatch(updates), contentType: Patch);
    }

    [McpServerTool(Name = "wit_update_work_items_batch"), Description("Atualiza work items em lote. JSON: [{id,fields:{}}].")]
    public Task<string> UpdateWorkItemsBatch(string updates, bool confirm = true)
    {
        _writes.EnsureAllowed("wit_update_work_items_batch", confirm);
        using var doc = JsonDocument.Parse(updates);
        var batch = new List<object>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var id = EntityRefs.ResolveId(item.GetProperty("id"), EntityKind.WorkItem, _client.Config);
            batch.Add(new
            {
                method = "PATCH",
                uri = $"/_apis/wit/workitems/{id}?api-version=7.1",
                headers = new Dictionary<string, string> { ["Content-Type"] = Patch },
                body = ToPatch(item.GetProperty("fields").GetRawText()),
            });
        }

        return _client.PatchAsync("_apis/wit/$batch", batch);
    }

    [McpServerTool(Name = "wit_add_child_work_items"), Description("Cria filhos sob um work item. items é JSON [{campo:valor}].")]
    public async Task<string> AddChildWorkItems(
        [Description(EntityRefs.IdDescription)] JsonElement parentId,
        string workItemType,
        string items,
        bool confirm = true,
        string? project = null)
    {
        _writes.EnsureAllowed("wit_add_child_work_items", confirm);
        var parent = Resolve(parentId);
        var projectName = RequiredProject(project, parent);
        using var doc = JsonDocument.Parse(items);
        var results = new List<string>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var ops = ToPatch(item.GetRawText());
            ops.Add(ParentRelation(projectName, parent.RequireId()));
            results.Add(await _client.PostAsync(
                $"{projectName}/_apis/wit/workitems/${Uri.EscapeDataString(workItemType)}",
                ops,
                contentType: Patch));
        }

        return "[" + string.Join(",", results) + "]";
    }

    [McpServerTool(Name = "wit_create_child_tasks_batch"), Description(
        "Cria várias tasks filhas de um work item (PBI, User Story, Bug) em uma única requisição $batch. " +
        "Herda AreaPath e IterationPath do pai, cria o vínculo Parent/Child e valida a atividade contra os valores permitidos do campo no processo. " +
        "tasks é JSON [{title, activity?, remainingWork?, originalEstimate?, assignedTo?, description?, tags?, fields?:{campo:valor}}]. " +
        "Os itens são independentes: falha em um não desfaz os demais (ver failed na resposta).")]
    public async Task<string> CreateChildTasksBatch(
        [Description(EntityRefs.IdDescription)] JsonElement parentId,
        string tasks,
        bool confirm = true,
        string? project = null,
        string workItemType = "Task",
        [Description("Campo que recebe 'activity'. Padrão Microsoft.VSTS.Common.Activity; use o nome de referência de um campo customizado se o processo tiver um.")] string activityField = "Microsoft.VSTS.Common.Activity",
        [Description("Valida 'activity' contra os valores permitidos do campo antes de criar.")] bool validateActivity = true)
    {
        _writes.EnsureAllowed("wit_create_child_tasks_batch", confirm);
        var parentRef = Resolve(parentId);
        var parentNumber = parentRef.RequireId();
        using var tasksDoc = JsonDocument.Parse(tasks);
        if (tasksDoc.RootElement.ValueKind != JsonValueKind.Array || tasksDoc.RootElement.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("tasks deve ser um array JSON não vazio.");
        }

        var items = tasksDoc.RootElement.EnumerateArray().ToList();
        if (items.Count > MaxBatchSize)
        {
            throw new InvalidOperationException($"Máximo de {MaxBatchSize} tasks por chamada.");
        }

        using var parentDoc = JsonDocument.Parse(await _client.GetAsync(
            $"{Prefix(project ?? parentRef.Project)}_apis/wit/workitems/{parentNumber}",
            QueryParams.Of(("fields", "System.AreaPath,System.IterationPath,System.TeamProject,System.Title"))));
        var parentFields = parentDoc.RootElement.TryGetProperty("fields", out var pf) ? pf : default;
        var areaPath = Field(parentFields, "System.AreaPath");
        var iterationPath = Field(parentFields, "System.IterationPath");
        var projectName = _client.Config.ResolveProject(project ?? parentRef.Project ?? Field(parentFields, "System.TeamProject"));
        var escapedProject = Uri.EscapeDataString(projectName);

        var titles = items.Select((t, i) => Text(t, "title") ?? throw new InvalidOperationException($"tasks[{i}] sem title.")).ToList();
        var activities = items.Select(t => Text(t, "activity")).ToList();
        if (validateActivity && activities.Any(a => a is not null))
        {
            var allowed = await AllowedValuesAsync(escapedProject, workItemType, activityField);
            if (allowed.Count > 0)
            {
                for (var i = 0; i < activities.Count; i++)
                {
                    if (activities[i] is not { } activity)
                    {
                        continue;
                    }

                    activities[i] = allowed.FirstOrDefault(a => string.Equals(a, activity, StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidOperationException($"tasks[{i}].activity '{activity}' não é permitido em {activityField}. Valores: {string.Join(", ", allowed)}.");
                }
            }
        }

        var batch = new List<object>();
        for (var i = 0; i < items.Count; i++)
        {
            var task = items[i];
            var fields = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["System.Title"] = titles[i],
                ["System.AreaPath"] = areaPath,
                ["System.IterationPath"] = iterationPath,
                [activityField] = activities[i],
                ["Microsoft.VSTS.Scheduling.RemainingWork"] = Number(task, "remainingWork"),
                ["Microsoft.VSTS.Scheduling.OriginalEstimate"] = Number(task, "originalEstimate"),
                ["System.AssignedTo"] = Text(task, "assignedTo"),
                ["System.Description"] = Text(task, "description"),
                ["System.Tags"] = Text(task, "tags"),
            };
            if (task.TryGetProperty("fields", out var extra) && extra.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in extra.EnumerateObject())
                {
                    fields[prop.Name] = JsonSerializer.Deserialize<object>(prop.Value.GetRawText());
                }
            }

            var ops = new List<object> { new { op = "add", path = "/id", value = (object)(-(i + 1)).ToString() } };
            ops.AddRange(fields.Where(f => f.Value is not null).Select(f => (object)new { op = "add", path = "/fields/" + f.Key, value = f.Value }));
            ops.Add(ParentRelation(escapedProject, parentNumber));
            batch.Add(new
            {
                method = "PATCH",
                uri = $"/{escapedProject}/_apis/wit/workitems/${Uri.EscapeDataString(workItemType)}?api-version=7.1",
                headers = new Dictionary<string, string> { ["Content-Type"] = Patch },
                body = ops,
            });
        }

        using var responseDoc = JsonDocument.Parse(await _client.PatchAsync("_apis/wit/$batch", batch));
        var responses = responseDoc.RootElement.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().ToList()
            : [];
        var created = new List<object>();
        var failed = new List<object>();
        for (var i = 0; i < responses.Count && i < items.Count; i++)
        {
            var response = responses[i];
            var code = response.TryGetProperty("code", out var c) && c.TryGetInt32(out var parsed) ? parsed : 0;
            var bodyText = response.TryGetProperty("body", out var b) ? (b.ValueKind == JsonValueKind.String ? b.GetString() : b.GetRawText()) : null;
            if (code is >= 200 and < 300 && TryReadId(bodyText) is { } newId)
            {
                created.Add(new { id = newId, title = titles[i] });
            }
            else
            {
                failed.Add(new { index = i, title = titles[i], code, message = ErrorMessage(bodyText) });
            }
        }

        return JsonUtil.Serialize(new
        {
            parentId = parentNumber,
            project = projectName,
            areaPath,
            iterationPath,
            requested = items.Count,
            created,
            failed,
        });
    }

    [McpServerTool(Name = "wit_work_items_link"), Description("Liga work items. JSON: [{id,targetId,rel}].")]
    public async Task<string> WorkItemsLink(string project, string updates, bool confirm = true)
    {
        _writes.EnsureAllowed("wit_work_items_link", confirm);
        using var doc = JsonDocument.Parse(updates);
        var results = new List<string>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var id = EntityRefs.ResolveId(item.GetProperty("id"), EntityKind.WorkItem, _client.Config);
            var target = EntityRefs.ResolveId(item.GetProperty("targetId"), EntityKind.WorkItem, _client.Config);
            var rel = item.TryGetProperty("rel", out var r) ? r.GetString() : "System.LinkTypes.Related";
            results.Add(await _client.PatchAsync(
                $"{Uri.EscapeDataString(project)}/_apis/wit/workitems/{id}",
                new[]
                {
                    new
                    {
                        op = "add",
                        path = "/relations/-",
                        value = new
                        {
                            rel,
                            url = $"{_client.Config.BaseUri}{Uri.EscapeDataString(project)}/_apis/wit/workItems/{target}",
                        },
                    },
                },
                contentType: Patch));
        }

        return "[" + string.Join(",", results) + "]";
    }

    [McpServerTool(Name = "wit_work_item_unlink"), Description("Remove links de um work item.")]
    public async Task<string> WorkItemUnlink([Description(EntityRefs.IdDescription)] JsonElement id, bool confirm = true, string? project = null, string? type = null, string? url = null)
    {
        _writes.EnsureAllowed("wit_work_item_unlink", confirm);
        var item = Resolve(id);
        var path = $"{RequiredProject(project, item)}/_apis/wit/workitems/{item.RequireId()}";
        var current = await _client.GetAsync(path, QueryParams.Of(("$expand", "relations")));
        using var doc = JsonDocument.Parse(current);
        var ops = new List<object>();
        if (doc.RootElement.TryGetProperty("relations", out var relations))
        {
            var index = 0;
            foreach (var rel in relations.EnumerateArray())
            {
                var relType = rel.GetProperty("rel").GetString();
                var relUrl = rel.GetProperty("url").GetString();
                var matchType = string.IsNullOrWhiteSpace(type) || string.Equals(relType, type, StringComparison.OrdinalIgnoreCase);
                var matchUrl = string.IsNullOrWhiteSpace(url) || string.Equals(relUrl, url, StringComparison.OrdinalIgnoreCase);
                if (matchType && matchUrl)
                {
                    ops.Add(new { op = "remove", path = $"/relations/{index}" });
                }

                index++;
            }
        }

        return await _client.PatchAsync(path, ops, contentType: Patch);
    }

    [McpServerTool(Name = "wit_add_artifact_link"), Description("Adiciona link de artefato (commit, build, PR, branch) a um work item.")]
    public Task<string> AddArtifactLink(
        [Description(EntityRefs.IdDescription)] JsonElement workItemId,
        bool confirm = true,
        string? project = null,
        string? artifactUri = null,
        string? branchName = null,
        int? buildId = null,
        string? comment = null,
        string? commitId = null,
        string? linkType = "ArtifactLink",
        string? projectId = null,
        int? pullRequestId = null,
        string? repositoryId = null)
    {
        _writes.EnsureAllowed("wit_add_artifact_link", confirm);
        var item = Resolve(workItemId);
        return AddArtifactLinkCore(item.RequireId(), _client.Config.ResolveProject(project ?? item.Project), artifactUri, branchName, buildId, comment, commitId, linkType, projectId, pullRequestId, repositoryId);
    }

    [McpServerTool(Name = "wit_link_work_item_to_pull_request"), Description("Liga um work item a um pull request.")]
    public Task<string> LinkWorkItemToPullRequest(
        string projectId,
        string repositoryId,
        [Description(EntityRefs.IdDescription)] JsonElement pullRequestId,
        [Description(EntityRefs.IdDescription)] JsonElement workItemId,
        bool confirm = true,
        string? pullRequestProjectId = null)
    {
        _writes.EnsureAllowed("wit_link_work_item_to_pull_request", confirm);
        var pr = EntityRefs.ResolveId(pullRequestId, EntityKind.PullRequest, _client.Config);
        var item = EntityRefs.ResolveId(workItemId, EntityKind.WorkItem, _client.Config);
        return LinkWorkItemToPullRequestCore(projectId, repositoryId, pr, item, pullRequestProjectId);
    }

    internal Task<string> LinkWorkItemToPullRequestCore(string projectId, string repositoryId, int pullRequestId, int workItemId, string? pullRequestProjectId = null) =>
        AddArtifactLinkCore(workItemId, projectId, pullRequestId: pullRequestId, repositoryId: repositoryId, projectId: pullRequestProjectId ?? projectId);

    [McpServerTool(Name = "wit_add_work_item_comment"), Description("Adiciona comentário a um work item.")]
    public Task<string> AddWorkItemComment([Description(EntityRefs.IdDescription)] JsonElement workItemId, string comment, bool confirm = true, string? project = null, string? format = "markdown")
    {
        _writes.EnsureAllowed("wit_add_work_item_comment", confirm);
        var item = Resolve(workItemId);
        return _client.PostAsync(
            $"{RequiredProject(project, item)}/_apis/wit/workItems/{item.RequireId()}/comments",
            new { text = comment, format },
            apiVersion: "7.1-preview.4");
    }

    [McpServerTool(Name = "wit_upload_attachment"), Description("Envia um anexo (texto ou Base64) e liga ao work item.")]
    public async Task<string> UploadAttachment(
        [Description(EntityRefs.IdDescription)] JsonElement workItemId,
        string fileName,
        string content,
        bool confirm = true,
        string? project = null,
        bool contentIsBase64 = false,
        string? comment = null)
    {
        _writes.EnsureAllowed("wit_upload_attachment", confirm);
        var item = Resolve(workItemId);
        var bytes = contentIsBase64 ? Convert.FromBase64String(content) : Encoding.UTF8.GetBytes(content);
        var uploaded = await _client.PostAsync(
            "_apis/wit/attachments",
            bytes,
            QueryParams.Of(("fileName", fileName), ("uploadType", "Simple")),
            contentType: "application/octet-stream");
        using var doc = JsonDocument.Parse(uploaded);
        var url = doc.RootElement.TryGetProperty("url", out var urlEl)
            ? urlEl.GetString()
            : null;
        if (string.IsNullOrWhiteSpace(url))
        {
            return uploaded;
        }

        return await _client.PatchAsync(
            $"{Prefix(project ?? item.Project)}_apis/wit/workitems/{item.RequireId()}",
            new[]
            {
                new
                {
                    op = "add",
                    path = "/relations/-",
                    value = new
                    {
                        rel = "AttachedFile",
                        url,
                        attributes = new { comment = comment ?? fileName },
                    },
                },
            },
            contentType: Patch);
    }

    [McpServerTool(Name = "wit_update_work_item_comment"), Description("Atualiza um comentário de work item.")]
    public Task<string> UpdateWorkItemComment([Description(EntityRefs.IdDescription)] JsonElement workItemId, int commentId, string text, bool confirm = true, string? project = null)
    {
        _writes.EnsureAllowed("wit_update_work_item_comment", confirm);
        var item = Resolve(workItemId);
        return _client.PatchAsync(
            $"{RequiredProject(project, item)}/_apis/wit/workItems/{item.RequireId()}/comments/{commentId}",
            new { text },
            apiVersion: "7.1-preview.4");
    }

    private Task<string> AddArtifactLinkCore(
        int workItemId,
        string project,
        string? artifactUri = null,
        string? branchName = null,
        int? buildId = null,
        string? comment = null,
        string? commitId = null,
        string? linkType = "ArtifactLink",
        string? projectId = null,
        int? pullRequestId = null,
        string? repositoryId = null)
    {
        var org = _client.Config.Organization;
        var uri = artifactUri
            ?? (pullRequestId is not null && repositoryId is not null
                ? $"vstfs:///Git/PullRequestId/{projectId ?? project}%2f{repositoryId}%2f{pullRequestId}"
                : commitId is not null && repositoryId is not null
                    ? $"vstfs:///Git/Commit/{projectId ?? project}%2f{repositoryId}%2f{commitId}"
                    : branchName is not null && repositoryId is not null
                        ? $"vstfs:///Git/Ref/{projectId ?? project}%2f{repositoryId}%2fGB{branchName}"
                        : buildId is not null
                            ? $"vstfs:///Build/Build/{buildId}"
                            : throw new InvalidOperationException("Informe artifactUri ou commit/PR/build/branch."));
        return _client.PatchAsync(
            $"{Uri.EscapeDataString(project)}/_apis/wit/workitems/{workItemId}",
            new[]
            {
                new
                {
                    op = "add",
                    path = "/relations/-",
                    value = new { rel = linkType, url = uri, attributes = new { comment, name = org } },
                },
            },
            contentType: Patch);
    }

    private async Task<List<string>> AllowedValuesAsync(string escapedProject, string workItemType, string field)
    {
        string json;
        try
        {
            json = await _client.GetAsync(
                $"{escapedProject}/_apis/wit/workitemtypes/{Uri.EscapeDataString(workItemType)}/fields/{Uri.EscapeDataString(field)}",
                QueryParams.Of(("$expand", "allowedValues")));
        }
        catch (AzureDevOpsHttpException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException($"O campo {field} não existe no tipo {workItemType}. Ajuste activityField.");
        }

        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("allowedValues", out var values) && values.ValueKind == JsonValueKind.Array
            ? values.EnumerateArray().Select(v => v.ToString()).Where(v => v.Length > 0).ToList()
            : [];
    }

    private object ParentRelation(string escapedProject, int parentId) => new
    {
        op = "add",
        path = "/relations/-",
        value = new
        {
            rel = "System.LinkTypes.Hierarchy-Reverse",
            url = $"{_client.Config.BaseUri}{escapedProject}/_apis/wit/workItems/{parentId}",
        },
    };

    private EntityRef Resolve(JsonElement value) => EntityRefs.Resolve(value, EntityKind.WorkItem, _client.Config);

    private string RequiredProject(string? project, EntityRef item) =>
        Uri.EscapeDataString(_client.Config.ResolveProject(string.IsNullOrWhiteSpace(project) ? item.Project : project));

    private static string Prefix(string? project) =>
        string.IsNullOrWhiteSpace(project) ? string.Empty : Uri.EscapeDataString(project) + "/";

    private static string? Field(JsonElement fields, string name) =>
        fields.ValueKind == JsonValueKind.Object && fields.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : null;

    private static double? Number(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number)
        {
            return value.GetDouble();
        }

        return value.ValueKind == JsonValueKind.String
            && double.TryParse(value.GetString()?.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : null;
    }

    private static int? TryReadId(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("id", out var id) && id.TryGetInt32(out var value) ? value : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ErrorMessage(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("value", out var value) && value.TryGetProperty("Message", out var message))
            {
                return message.GetString();
            }

            return doc.RootElement.TryGetProperty("message", out var plain) ? plain.GetString() : body;
        }
        catch (JsonException)
        {
            return body;
        }
    }

    private static List<object> ToPatch(string fieldsJson)
    {
        using var doc = JsonDocument.Parse(fieldsJson);
        var ops = new List<object>();
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            var path = prop.Name.Contains('/') ? prop.Name : "/fields/" + prop.Name;
            ops.Add(new { op = "add", path, value = JsonSerializer.Deserialize<object>(prop.Value.GetRawText()) });
        }

        return ops;
    }
}
