using System.ComponentModel;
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

    public WitTools(AzureDevOpsClient client, MutationGuard writes)
    {
        _client = client;
        _writes = writes;
    }

    [McpServerTool(Name = "wit_get_work_item"), Description("Obtém um work item pelo ID.")]
    public Task<string> GetWorkItem(int id, string project, string? asOf = null, string? expand = null, string? fields = null) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/wit/workitems/{id}", QueryParams.Of(
            ("asOf", asOf),
            ("$expand", expand),
            ("fields", fields)));

    [McpServerTool(Name = "wit_get_work_items_batch_by_ids"), Description("Obtém vários work items por IDs.")]
    public Task<string> GetWorkItemsBatchByIds(string project, string ids, string? fields = null)
    {
        var idList = ids.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(int.Parse);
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
    public Task<string> GetWorkItemAttachment(string id, string? fileName = null, bool download = false) =>
        _client.GetAsync($"_apis/wit/attachments/{Uri.EscapeDataString(id)}", QueryParams.Of(
            ("fileName", fileName),
            ("download", download)));

    [McpServerTool(Name = "wit_list_work_item_comments"), Description("Lista comentários de um work item.")]
    public Task<string> ListWorkItemComments(string project, int workItemId, int? top = null) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/wit/workItems/{workItemId}/comments", QueryParams.Of(("$top", top)), apiVersion: "7.1-preview.4");

    [McpServerTool(Name = "wit_list_work_item_revisions"), Description("Lista revisões de um work item.")]
    public Task<string> ListWorkItemRevisions(string project, int workItemId, string? expand = null, int? skip = null, int? top = null) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/wit/workItems/{workItemId}/revisions", QueryParams.Of(
            ("$expand", expand),
            ("$skip", skip),
            ("$top", top)));

    [McpServerTool(Name = "wit_my_work_items"), Description("Lista work items do usuário autenticado.")]
    public Task<string> MyWorkItems(string project, bool? includeCompleted = null, int? top = 50, string? type = "assignedtome") =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/work/predefinedQueries/{Uri.EscapeDataString(type ?? "assignedtome")}", QueryParams.Of(
            ("includeCompleted", includeCompleted),
            ("$top", top)));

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

    [McpServerTool(Name = "wit_query_by_wiql"), Description("Executa WIQL. Ex: SELECT [System.Id] FROM WorkItems WHERE [System.TeamProject] = @project.")]
    public Task<string> QueryByWiql(string wiql, string? project = null, int? top = 50, bool? timePrecision = null)
    {
        var prefix = string.IsNullOrWhiteSpace(project) ? string.Empty : Uri.EscapeDataString(project) + "/";
        return _client.PostAsync($"{prefix}_apis/wit/wiql", new { query = wiql }, QueryParams.Of(
            ("$top", top),
            ("timePrecision", timePrecision)));
    }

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
    public Task<string> UpdateWorkItem(int id, string updates, bool confirm = true, string? project = null)
    {
        _writes.EnsureAllowed("wit_update_work_item", confirm);
        var prefix = string.IsNullOrWhiteSpace(project) ? string.Empty : Uri.EscapeDataString(project) + "/";
        return _client.PatchAsync($"{prefix}_apis/wit/workitems/{id}", ToPatch(updates), contentType: Patch);
    }

    [McpServerTool(Name = "wit_update_work_items_batch"), Description("Atualiza work items em lote. JSON: [{id,fields:{}}].")]
    public Task<string> UpdateWorkItemsBatch(string updates, bool confirm = true)
    {
        _writes.EnsureAllowed("wit_update_work_items_batch", confirm);
        using var doc = JsonDocument.Parse(updates);
        var batch = new List<object>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var id = item.GetProperty("id").GetInt32();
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

    [McpServerTool(Name = "wit_add_child_work_items"), Description("Cria filhos sob um work item. items é JSON [{title,...}].")]
    public async Task<string> AddChildWorkItems(int parentId, string project, string workItemType, string items, bool confirm = true)
    {
        _writes.EnsureAllowed("wit_add_child_work_items", confirm);
        using var doc = JsonDocument.Parse(items);
        var results = new List<string>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var ops = ToPatch(item.GetRawText());
            ops.Add(new
            {
                op = "add",
                path = "/relations/-",
                value = new
                {
                    rel = "System.LinkTypes.Hierarchy-Reverse",
                    url = $"{_client.Config.BaseUri}{Uri.EscapeDataString(project)}/_apis/wit/workItems/{parentId}",
                },
            });
            results.Add(await _client.PostAsync(
                $"{Uri.EscapeDataString(project)}/_apis/wit/workitems/${Uri.EscapeDataString(workItemType)}",
                ops,
                contentType: Patch));
        }

        return "[" + string.Join(",", results) + "]";
    }

    [McpServerTool(Name = "wit_work_items_link"), Description("Liga work items. JSON: [{id,targetId,rel}].")]
    public async Task<string> WorkItemsLink(string project, string updates, bool confirm = true)
    {
        _writes.EnsureAllowed("wit_work_items_link", confirm);
        using var doc = JsonDocument.Parse(updates);
        var results = new List<string>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var id = item.GetProperty("id").GetInt32();
            var target = item.GetProperty("targetId").GetInt32();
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
    public async Task<string> WorkItemUnlink(string project, int id, bool confirm = true, string? type = null, string? url = null)
    {
        _writes.EnsureAllowed("wit_work_item_unlink", confirm);
        var current = await _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/wit/workitems/{id}", QueryParams.Of(("$expand", "relations")));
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

        return await _client.PatchAsync($"{Uri.EscapeDataString(project)}/_apis/wit/workitems/{id}", ops, contentType: Patch);
    }

    [McpServerTool(Name = "wit_add_artifact_link"), Description("Adiciona link de artefato (commit, build, PR, branch) a um work item.")]
    public Task<string> AddArtifactLink(
        int workItemId,
        string project,
        bool confirm = true,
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

    [McpServerTool(Name = "wit_link_work_item_to_pull_request"), Description("Liga um work item a um pull request.")]
    public Task<string> LinkWorkItemToPullRequest(string projectId, string repositoryId, int pullRequestId, int workItemId, bool confirm = true, string? pullRequestProjectId = null) =>
        AddArtifactLink(workItemId, projectId, confirm, pullRequestId: pullRequestId, repositoryId: repositoryId, projectId: pullRequestProjectId ?? projectId);

    [McpServerTool(Name = "wit_add_work_item_comment"), Description("Adiciona comentário a um work item.")]
    public Task<string> AddWorkItemComment(string project, int workItemId, string comment, bool confirm = true, string? format = "markdown")
    {
        _writes.EnsureAllowed("wit_add_work_item_comment", confirm);
        return _client.PostAsync(
            $"{Uri.EscapeDataString(project)}/_apis/wit/workItems/{workItemId}/comments",
            new { text = comment, format },
            apiVersion: "7.1-preview.4");
    }

    [McpServerTool(Name = "wit_upload_attachment"), Description("Envia um anexo (texto ou Base64) e liga ao work item.")]
    public async Task<string> UploadAttachment(
        string project,
        int workItemId,
        string fileName,
        string content,
        bool confirm = true,
        bool contentIsBase64 = false,
        string? comment = null)
    {
        _writes.EnsureAllowed("wit_upload_attachment", confirm);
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
            $"{Uri.EscapeDataString(project)}/_apis/wit/workitems/{workItemId}",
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
    public Task<string> UpdateWorkItemComment(string project, int workItemId, int commentId, string text, bool confirm = true)
    {
        _writes.EnsureAllowed("wit_update_work_item_comment", confirm);
        return _client.PatchAsync(
            $"{Uri.EscapeDataString(project)}/_apis/wit/workItems/{workItemId}/comments/{commentId}",
            new { text },
            apiVersion: "7.1-preview.4");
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
