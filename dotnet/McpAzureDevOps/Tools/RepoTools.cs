using System.ComponentModel;
using System.Text.Json;
using McpAzureDevOps.Services;
using ModelContextProtocol.Server;

namespace McpAzureDevOps.Tools;

[McpServerToolType]
public sealed class RepoTools
{
    private readonly AzureDevOpsClient _client;
    private readonly MutationGuard _writes;

    public RepoTools(AzureDevOpsClient client, MutationGuard writes)
    {
        _client = client;
        _writes = writes;
    }

    [McpServerTool(Name = "repo_list_repos_by_project"), Description("Lista repositórios Git de um projeto.")]
    public async Task<string> ListReposByProject(string project, string? repoNameFilter = null, int? skip = null, int? top = null)
    {
        var json = await _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/git/repositories", QueryParams.Of(
            ("includeHidden", false),
            ("$skip", skip),
            ("$top", string.IsNullOrWhiteSpace(repoNameFilter) ? top : null)));
        if (string.IsNullOrWhiteSpace(repoNameFilter))
        {
            return json;
        }

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return json;
        }

        var filtered = value.EnumerateArray()
            .Where(repo => repo.TryGetProperty("name", out var name) &&
                           (name.GetString() ?? "").Contains(repoNameFilter.Trim(), StringComparison.OrdinalIgnoreCase))
            .Take(top ?? 100)
            .Select(repo => JsonSerializer.Deserialize<object>(repo.GetRawText()))
            .ToList();
        return JsonUtil.Serialize(new { count = filtered.Count, value = filtered, filter = repoNameFilter.Trim() });
    }

    [McpServerTool(Name = "repo_get_repo_by_name_or_id"), Description("Obtém um repositório pelo nome ou ID.")]
    public Task<string> GetRepoByNameOrId(string project, string repositoryNameOrId) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/git/repositories/{Uri.EscapeDataString(repositoryNameOrId)}");

    [McpServerTool(Name = "repo_list_branches_by_repo"), Description("Lista branches de um repositório.")]
    public Task<string> ListBranchesByRepo(string repositoryId, string? project = null, string? filterContains = null, int? top = null) =>
        _client.GetAsync($"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/refs", QueryParams.Of(
            ("filter", "heads/"),
            ("filterContains", filterContains),
            ("$top", top)));

    [McpServerTool(Name = "repo_list_my_branches_by_repo"), Description("Lista branches do usuário autenticado em um repositório.")]
    public Task<string> ListMyBranchesByRepo(string repositoryId, string? project = null, string? filterContains = null, int? top = null) =>
        _client.GetAsync($"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/refs", QueryParams.Of(
            ("filter", "heads/"),
            ("myBranches", true),
            ("filterContains", filterContains),
            ("$top", top)));

    [McpServerTool(Name = "repo_get_branch_by_name"), Description("Obtém uma branch pelo nome.")]
    public Task<string> GetBranchByName(string repositoryId, string branchName, string? project = null)
    {
        var filter = branchName.StartsWith("refs/", StringComparison.OrdinalIgnoreCase)
            ? branchName["refs/".Length..]
            : "heads/" + branchName.TrimStart('/');
        return _client.GetAsync($"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/refs", QueryParams.Of(("filter", filter)));
    }

    [McpServerTool(Name = "repo_create_branch"), Description("Cria uma branch.")]
    public async Task<string> CreateBranch(
        string repositoryId,
        string branchName,
        bool confirm = true,
        string? project = null,
        string? sourceBranchName = null,
        string? sourceCommitId = null)
    {
        _writes.EnsureAllowed("repo_create_branch", confirm);
        var newName = branchName.StartsWith("refs/", StringComparison.OrdinalIgnoreCase) ? branchName : $"refs/heads/{branchName}";
        var source = sourceCommitId;
        if (string.IsNullOrWhiteSpace(source))
        {
            var from = string.IsNullOrWhiteSpace(sourceBranchName) ? "heads/main" : sourceBranchName.Replace("refs/", string.Empty);
            var refsJson = await _client.GetAsync($"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/refs", QueryParams.Of(("filter", from)));
            using var doc = System.Text.Json.JsonDocument.Parse(refsJson);
            source = doc.RootElement.GetProperty("value")[0].GetProperty("objectId").GetString();
        }

        return await _client.PostAsync(
            $"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/refs",
            new[] { new { name = newName, oldObjectId = new string('0', 40), newObjectId = source } });
    }

    [McpServerTool(Name = "repo_search_commits"), Description("Busca commits em um repositório.")]
    public Task<string> SearchCommits(
        string project,
        string repository,
        string? author = null,
        string? authorEmail = null,
        string? commitIds = null,
        string? committer = null,
        string? committerEmail = null,
        string? fromCommit = null,
        string? fromDate = null,
        string? searchText = null,
        int? skip = null,
        string? toCommit = null,
        string? toDate = null,
        int? top = null,
        string? version = null,
        string? versionType = null,
        bool? includeWorkItems = null) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/git/repositories/{Uri.EscapeDataString(repository)}/commits", QueryParams.Of(
            ("searchCriteria.author", author ?? authorEmail),
            ("searchCriteria.committer", committer ?? committerEmail),
            ("searchCriteria.fromCommitId", fromCommit),
            ("searchCriteria.fromDate", fromDate),
            ("searchCriteria.toCommitId", toCommit),
            ("searchCriteria.toDate", toDate),
            ("searchCriteria.ids", commitIds),
            ("searchCriteria.itemVersion.version", version),
            ("searchCriteria.itemVersion.versionType", versionType),
            ("searchCriteria.includeWorkItems", includeWorkItems),
            ("searchText", searchText),
            ("$skip", skip),
            ("$top", top)));

    [McpServerTool(Name = "repo_list_pull_requests_by_repo_or_project"), Description("Lista pull requests por repositório ou projeto.")]
    public Task<string> ListPullRequestsByRepoOrProject(
        string? project = null,
        string? repositoryId = null,
        string? status = null,
        string? sourceRefName = null,
        string? targetRefName = null,
        string? created_by_me = null,
        string? created_by_user = null,
        string? i_am_reviewer = null,
        string? user_is_reviewer = null,
        int? skip = null,
        int? top = null)
    {
        if (string.IsNullOrWhiteSpace(project) && string.IsNullOrWhiteSpace(repositoryId))
        {
            throw new InvalidOperationException("Informe repositoryId ou project.");
        }

        var path = !string.IsNullOrWhiteSpace(repositoryId)
            ? $"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/pullrequests"
            : $"{Uri.EscapeDataString(project!)}/_apis/git/pullrequests";
        return _client.GetAsync(path, QueryParams.Of(
            ("searchCriteria.status", status),
            ("searchCriteria.sourceRefName", sourceRefName),
            ("searchCriteria.targetRefName", targetRefName),
            ("searchCriteria.creatorId", created_by_user),
            ("searchCriteria.reviewerId", user_is_reviewer),
            ("$skip", skip),
            ("$top", top)));
    }

    [McpServerTool(Name = "repo_list_pull_requests_by_commits"), Description("Encontra pull requests que contém os commits informados.")]
    public Task<string> ListPullRequestsByCommits(string project, string repository, string commits, string? queryType = "lastMergeCommit")
    {
        var ids = commits.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var body = new { queries = new[] { new { items = ids, type = queryType } } };
        return _client.PostAsync($"{Uri.EscapeDataString(project)}/_apis/git/repositories/{Uri.EscapeDataString(repository)}/pullrequestquery", body);
    }

    [McpServerTool(Name = "repo_get_pull_request_by_id"), Description("Obtém um pull request pelo ID ou URL.")]
    public async Task<string> GetPullRequestById(
        [Description(EntityRefs.IdDescription)] JsonElement pullRequestId,
        string? repositoryId = null,
        string? project = null,
        bool? includeWorkItemRefs = null)
    {
        var pr = await ResolvePullRequestAsync(pullRequestId, repositoryId, project);
        return await _client.GetAsync(pr.Path, QueryParams.Of(("includeWorkItemRefs", includeWorkItemRefs)));
    }

    [McpServerTool(Name = "repo_get_pull_request_changes"), Description("Lista os arquivos alterados (sem conteúdo) de uma iteração de PR. Para o patch, use repo_get_pull_request_diff.")]
    public async Task<string> GetPullRequestChanges(
        [Description(EntityRefs.IdDescription)] JsonElement pullRequestId,
        string? repositoryId = null,
        string? project = null,
        int iterationId = 1)
    {
        var pr = await ResolvePullRequestAsync(pullRequestId, repositoryId, project);
        return await _client.GetAsync($"{pr.Path}/iterations/{iterationId}/changes");
    }

    [McpServerTool(Name = "repo_get_pull_request_diff"), Description("Retorna o diff unificado (estilo git diff) de um PR em uma única chamada: todos os arquivos da iteração, comparados com a base do PR.")]
    public async Task<string> GetPullRequestDiff(
        [Description(EntityRefs.IdDescription)] JsonElement pullRequestId,
        string? repositoryId = null,
        string? project = null,
        [Description("Iteração a comparar com a base. Padrão: a mais recente.")] int? iterationId = null,
        [Description("Máximo de arquivos com patch.")] int maxFiles = 50,
        [Description("Máximo total de linhas de diff; o restante é listado como omitido.")] int maxLines = 3000,
        int contextLines = 3,
        [Description("Filtra arquivos cujo path contém este texto (ex.: '.cs', 'src/app').")] string? pathFilter = null,
        [Description("Inclui no cabeçalho os work items vinculados (tipo, estado, título, descrição e critérios de aceite resumidos) para revisar o código contra o requisito.")] bool includeWorkItems = true)
    {
        var pr = await ResolvePullRequestAsync(pullRequestId, repositoryId, project);
        using var prDoc = JsonDocument.Parse(await _client.GetAsync(pr.Path));
        using var iterationsDoc = JsonDocument.Parse(await _client.GetAsync($"{pr.Path}/iterations"));
        var iterations = iterationsDoc.RootElement.TryGetProperty("value", out var list) ? list.EnumerateArray().ToList() : [];
        var iteration = iterationId is { } wanted
            ? iterations.FirstOrDefault(i => Int(i, "id") == wanted)
            : iterations.LastOrDefault();
        var selectedIteration = iteration.ValueKind == JsonValueKind.Object ? Int(iteration, "id") ?? iterationId ?? 1 : iterationId ?? 1;
        var sourceCommit = CommitId(iteration, "sourceRefCommit") ?? CommitId(prDoc.RootElement, "lastMergeSourceCommit");
        var baseCommit = CommitId(iteration, "commonRefCommit") ?? CommitId(iteration, "targetRefCommit") ?? CommitId(prDoc.RootElement, "lastMergeTargetCommit");

        using var changesDoc = JsonDocument.Parse(await _client.GetAsync($"{pr.Path}/iterations/{selectedIteration}/changes", QueryParams.Of(("$top", 2000))));
        var entries = changesDoc.RootElement.TryGetProperty("changeEntries", out var changeEntries) ? changeEntries.EnumerateArray().ToList() : [];
        var files = entries
            .Select(e => new
            {
                Path = e.TryGetProperty("item", out var item) ? Str(item, "path") : null,
                IsFolder = e.TryGetProperty("item", out var folderItem) && folderItem.TryGetProperty("isFolder", out var f) && f.ValueKind == JsonValueKind.True,
                OriginalPath = Str(e, "originalPath"),
                ChangeType = Str(e, "changeType") ?? "edit",
            })
            .Where(f => f.Path is not null && !f.IsFolder)
            .Where(f => string.IsNullOrWhiteSpace(pathFilter) || f.Path!.Contains(pathFilter, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var body = new System.Text.StringBuilder();
        var omitted = new List<string>();
        var totalLines = 0;
        var additions = 0;
        var deletions = 0;
        var shown = 0;
        foreach (var file in files)
        {
            if (shown >= maxFiles || totalLines >= maxLines)
            {
                omitted.Add($"{file.ChangeType} {file.Path}");
                continue;
            }

            var isAdd = file.ChangeType.Contains("add", StringComparison.OrdinalIgnoreCase);
            var isDelete = file.ChangeType.Contains("delete", StringComparison.OrdinalIgnoreCase);
            var oldPath = file.OriginalPath ?? file.Path!;
            var header = $"diff --git a{oldPath} b{file.Path}\n";
            if (!string.Equals(oldPath, file.Path, StringComparison.Ordinal))
            {
                header += $"rename from {oldPath}\nrename to {file.Path}\n";
            }

            try
            {
                var oldContent = isAdd ? new FileContent(string.Empty, false) : await ReadFileAtAsync(pr, oldPath, baseCommit);
                var newContent = isDelete ? new FileContent(string.Empty, false) : await ReadFileAtAsync(pr, file.Path!, sourceCommit);
                if (oldContent.IsBinary || newContent.IsBinary)
                {
                    body.Append(header).Append("Binary files differ\n\n");
                    shown++;
                    continue;
                }

                var diff = UnifiedDiff.Create(UnifiedDiff.SplitLines(oldContent.Text), UnifiedDiff.SplitLines(newContent.Text), contextLines);
                var text = diff.Text;
                var lines = text.Count(c => c == '\n');
                if (totalLines + lines > maxLines && shown > 0)
                {
                    omitted.Add($"{file.ChangeType} {file.Path} (+{diff.Additions} -{diff.Deletions})");
                    totalLines = maxLines;
                    continue;
                }

                if (lines > maxLines)
                {
                    text = string.Join('\n', text.Split('\n').Take(maxLines)) + "\n... [patch truncado]\n";
                    lines = maxLines;
                }

                body.Append(header)
                    .Append(isAdd ? "--- /dev/null\n" : $"--- a{oldPath}\n")
                    .Append(isDelete ? "+++ /dev/null\n" : $"+++ b{file.Path}\n")
                    .Append(text)
                    .Append('\n');
                totalLines += lines;
                additions += diff.Additions;
                deletions += diff.Deletions;
                shown++;
            }
            catch (InvalidOperationException ex)
            {
                body.Append(header).Append("[conteúdo indisponível: ").Append(ex.Message.Split('\n')[0]).Append("]\n\n");
                shown++;
            }
        }

        var root = prDoc.RootElement;
        var summary = new System.Text.StringBuilder()
            .Append($"PR {pr.Id}: {Str(root, "title")}\n")
            .Append($"{Str(root, "sourceRefName")} ({Short(sourceCommit)}) -> {Str(root, "targetRefName")} | base {Short(baseCommit)} | iteração {selectedIteration}\n")
            .Append($"Arquivos: {files.Count} | com patch: {shown} | +{additions} -{deletions}\n");
        if (includeWorkItems)
        {
            summary.Append(await LinkedWorkItemsSummaryAsync(pr));
        }

        if (omitted.Count > 0)
        {
            summary.Append($"Omitidos por limite (maxFiles={maxFiles}, maxLines={maxLines}):\n");
            foreach (var item in omitted)
            {
                summary.Append("  ").Append(item).Append('\n');
            }
        }

        return SecretRedactor.Redact(summary.Append('\n').Append(body).ToString());
    }

    [McpServerTool(Name = "repo_get_file_content"), Description("Obtém o conteúdo de um arquivo do repositório.")]
    public Task<string> GetFileContent(string repositoryId, string path, string? project = null, string? version = null, string? versionType = null) =>
        _client.GetAsync($"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/items", QueryParams.Of(
            ("path", path),
            ("includeContent", true),
            ("versionDescriptor.version", version),
            ("versionDescriptor.versionType", versionType)));

    [McpServerTool(Name = "repo_list_directory"), Description("Lista arquivos e pastas de um diretório no repositório.")]
    public Task<string> ListDirectory(
        string repositoryId,
        string? path = "/",
        string? project = null,
        string? version = null,
        string? versionType = null,
        bool? recursive = null,
        int? recursionDepth = null) =>
        _client.GetAsync($"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/items", QueryParams.Of(
            ("scopePath", path),
            ("recursionLevel", recursive == true ? "Full" : recursionDepth > 0 ? "OneLevel" : "OneLevel"),
            ("versionDescriptor.version", version),
            ("versionDescriptor.versionType", versionType)));

    [McpServerTool(Name = "repo_list_pull_request_threads"), Description("Lista threads de comentário de um pull request.")]
    public async Task<string> ListPullRequestThreads(
        [Description(EntityRefs.IdDescription)] JsonElement pullRequestId,
        string? repositoryId = null,
        string? project = null,
        int? iteration = null,
        int? skip = null,
        int? top = null)
    {
        var pr = await ResolvePullRequestAsync(pullRequestId, repositoryId, project);
        return await _client.GetAsync($"{pr.Path}/threads", QueryParams.Of(
            ("$iteration", iteration),
            ("$skip", skip),
            ("$top", top)));
    }

    [McpServerTool(Name = "repo_list_pull_request_thread_comments"), Description("Lista comentários de uma thread de pull request.")]
    public async Task<string> ListPullRequestThreadComments(
        [Description(EntityRefs.IdDescription)] JsonElement pullRequestId,
        int threadId,
        string? repositoryId = null,
        string? project = null)
    {
        var pr = await ResolvePullRequestAsync(pullRequestId, repositoryId, project);
        return await _client.GetAsync($"{pr.Path}/threads/{threadId}/comments");
    }

    [McpServerTool(Name = "repo_create_pull_request"), Description("Cria um pull request.")]
    public Task<string> CreatePullRequest(
        string repositoryId,
        string sourceRefName,
        string targetRefName,
        string title,
        bool confirm = true,
        string? project = null,
        string? description = null,
        bool? isDraft = null,
        string? labels = null,
        string? workItems = null)
    {
        _writes.EnsureAllowed("repo_create_pull_request", confirm);
        var body = new Dictionary<string, object?>
        {
            ["sourceRefName"] = NormalizeRef(sourceRefName),
            ["targetRefName"] = NormalizeRef(targetRefName),
            ["title"] = title,
            ["description"] = description,
            ["isDraft"] = isDraft,
            ["labels"] = string.IsNullOrWhiteSpace(labels) ? null : labels.Split(',', StringSplitOptions.TrimEntries).Select(n => new { name = n }),
            ["workItemRefs"] = string.IsNullOrWhiteSpace(workItems) ? null : workItems.Split(' ', StringSplitOptions.TrimEntries).Select(id => new { id }),
        };
        return _client.PostAsync($"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/pullrequests", body);
    }

    [McpServerTool(Name = "repo_update_pull_request"), Description("Atualiza um pull request.")]
    public async Task<string> UpdatePullRequest(
        [Description(EntityRefs.IdDescription)] JsonElement pullRequestId,
        bool confirm = true,
        string? repositoryId = null,
        string? project = null,
        string? title = null,
        string? description = null,
        string? status = null,
        bool? isDraft = null,
        string? targetRefName = null)
    {
        _writes.EnsureAllowed("repo_update_pull_request", confirm);
        var pr = await ResolvePullRequestAsync(pullRequestId, repositoryId, project);
        return await _client.PatchAsync(pr.Path, new { title, description, status, isDraft, targetRefName });
    }

    [McpServerTool(Name = "repo_update_pull_request_reviewers"), Description("Adiciona ou remove reviewers de um PR.")]
    public async Task<string> UpdatePullRequestReviewers(
        [Description(EntityRefs.IdDescription)] JsonElement pullRequestId,
        string reviewerIds,
        string action,
        bool confirm = true,
        string? repositoryId = null,
        string? project = null)
    {
        _writes.EnsureAllowed("repo_update_pull_request_reviewers", confirm);
        var pr = await ResolvePullRequestAsync(pullRequestId, repositoryId, project);
        var ids = reviewerIds.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (string.Equals(action, "remove", StringComparison.OrdinalIgnoreCase))
        {
            return await _client.DeleteAsync($"{pr.Path}/reviewers/{Uri.EscapeDataString(ids[0])}");
        }

        var body = ids.Select(id => new { id, isRequired = false });
        return await _client.PostAsync($"{pr.Path}/reviewers", body);
    }

    [McpServerTool(Name = "repo_vote_pull_request"), Description("Vota em um pull request (-10, -5, 0, 5, 10).")]
    public async Task<string> VotePullRequest(
        [Description(EntityRefs.IdDescription)] JsonElement pullRequestId,
        int vote,
        bool confirm = true,
        string? repositoryId = null,
        string? project = null,
        string? reviewerId = "me")
    {
        _writes.EnsureAllowed("repo_vote_pull_request", confirm);
        var pr = await ResolvePullRequestAsync(pullRequestId, repositoryId, project);
        return await _client.PutAsync($"{pr.Path}/reviewers/{Uri.EscapeDataString(reviewerId ?? "me")}", new { vote });
    }

    [McpServerTool(Name = "repo_create_pull_request_thread"), Description("Cria uma thread de comentário no PR.")]
    public async Task<string> CreatePullRequestThread(
        [Description(EntityRefs.IdDescription)] JsonElement pullRequestId,
        string content,
        bool confirm = true,
        string? repositoryId = null,
        string? project = null,
        string? filePath = null,
        int? rightFileStartLine = null,
        int? rightFileStartOffset = null,
        int? rightFileEndLine = null,
        int? rightFileEndOffset = null,
        string? status = "active")
    {
        _writes.EnsureAllowed("repo_create_pull_request_thread", confirm);
        var pr = await ResolvePullRequestAsync(pullRequestId, repositoryId, project);
        object? context = string.IsNullOrWhiteSpace(filePath)
            ? null
            : new
            {
                filePath,
                rightFileStart = new { line = rightFileStartLine ?? 1, offset = rightFileStartOffset ?? 1 },
                rightFileEnd = new { line = rightFileEndLine ?? rightFileStartLine ?? 1, offset = rightFileEndOffset ?? 1 },
            };
        return await _client.PostAsync(
            $"{pr.Path}/threads",
            new { comments = new[] { new { content, commentType = 1 } }, status, threadContext = context });
    }

    [McpServerTool(Name = "repo_update_pull_request_thread"), Description("Atualiza o status de uma thread de PR.")]
    public async Task<string> UpdatePullRequestThread(
        [Description(EntityRefs.IdDescription)] JsonElement pullRequestId,
        int threadId,
        bool confirm = true,
        string? repositoryId = null,
        string? project = null,
        string? status = null)
    {
        _writes.EnsureAllowed("repo_update_pull_request_thread", confirm);
        var pr = await ResolvePullRequestAsync(pullRequestId, repositoryId, project);
        return await _client.PatchAsync($"{pr.Path}/threads/{threadId}", new { status });
    }

    [McpServerTool(Name = "repo_commit_file"), Description("Cria ou atualiza um arquivo em uma branch e commita (Git Pushes API).")]
    public async Task<string> CommitFile(
        string repositoryId,
        string branchName,
        string path,
        string content,
        string commitMessage,
        bool confirm = true,
        string? project = null)
    {
        _writes.EnsureAllowed("repo_commit_file", confirm);
        var prefix = Project(project);
        var repo = Uri.EscapeDataString(repositoryId);
        var branch = NormalizeRef(branchName);
        var filter = branch.StartsWith("refs/", StringComparison.OrdinalIgnoreCase) ? branch["refs/".Length..] : branch;
        var refsJson = await _client.GetAsync($"{prefix}_apis/git/repositories/{repo}/refs", QueryParams.Of(("filter", filter)));
        using var refs = JsonDocument.Parse(refsJson);
        var oldObjectId = refs.RootElement.GetProperty("value")[0].GetProperty("objectId").GetString()
            ?? throw new InvalidOperationException("Branch sem objectId.");

        var itemPath = path.StartsWith('/') ? path : "/" + path;
        var changeType = "add";
        try
        {
            await _client.GetAsync($"{prefix}_apis/git/repositories/{repo}/items", QueryParams.Of(("path", itemPath), ("versionDescriptor.version", branchName)));
            changeType = "edit";
        }
        catch (InvalidOperationException)
        {
            changeType = "add";
        }

        return await _client.PostAsync($"{prefix}_apis/git/repositories/{repo}/pushes", new
        {
            refUpdates = new[] { new { name = branch, oldObjectId } },
            commits = new[]
            {
                new
                {
                    comment = commitMessage,
                    changes = new[]
                    {
                        new
                        {
                            changeType,
                            item = new { path = itemPath },
                            newContent = new { content, contentType = "rawtext" },
                        },
                    },
                },
            },
        });
    }

    [McpServerTool(Name = "repo_complete_pull_request"), Description("Completa (merge) um pull request se o source commit não mudou.")]
    public async Task<string> CompletePullRequest(
        [Description(EntityRefs.IdDescription)] JsonElement pullRequestId,
        bool confirm = true,
        string? repositoryId = null,
        string? project = null,
        bool deleteSourceBranch = false,
        string mergeStrategy = "noFastForward")
    {
        _writes.EnsureAllowed("repo_complete_pull_request", confirm);
        var pr = await ResolvePullRequestAsync(pullRequestId, repositoryId, project);
        var current = await _client.GetAsync(pr.Path);
        using var doc = JsonDocument.Parse(current);
        var commitId = CommitId(doc.RootElement, "lastMergeSourceCommit");
        return await _client.PatchAsync(
            pr.Path,
            new
            {
                status = "completed",
                lastMergeSourceCommit = commitId is null ? null : new { commitId },
                completionOptions = new { deleteSourceBranch, mergeStrategy },
            });
    }

    [McpServerTool(Name = "repo_list_my_pull_requests"), Description("Lista pull requests do usuário autenticado na organização.")]
    public async Task<string> ListMyPullRequests(string? status = "active", int? top = 25)
    {
        var connection = await _client.GetAsync("_apis/connectionData", apiVersion: "7.1-preview.1");
        using var doc = JsonDocument.Parse(connection);
        var creatorId = doc.RootElement.GetProperty("authenticatedUser").GetProperty("id").GetString();
        return await _client.GetAsync("_apis/git/pullrequests", QueryParams.Of(
            ("searchCriteria.creatorId", creatorId),
            ("searchCriteria.status", status),
            ("$top", top ?? 25)));
    }

    [McpServerTool(Name = "repo_list_pull_request_policies"), Description("Lista avaliações de branch policy de um pull request.")]
    public async Task<string> ListPullRequestPolicies([Description(EntityRefs.IdDescription)] JsonElement pullRequestId, string? project = null)
    {
        var entity = EntityRefs.Resolve(pullRequestId, EntityKind.PullRequest, _client.Config);
        var id = entity.RequireId();
        var projectName = _client.Config.ResolveProject(project ?? entity.Project);
        var projectJson = await _client.GetAsync($"_apis/projects/{Uri.EscapeDataString(projectName)}");
        using var doc = JsonDocument.Parse(projectJson);
        var projectId = doc.RootElement.TryGetProperty("id", out var idEl)
            ? idEl.ValueKind == JsonValueKind.String ? idEl.GetString() ?? projectName : idEl.ToString()
            : projectName;
        var artifactId = $"vstfs:///CodeReview/CodeReviewId/{projectId}/{id}";
        return await _client.GetAsync(
            $"{Uri.EscapeDataString(projectName)}/_apis/policy/evaluations",
            QueryParams.Of(("artifactId", artifactId)),
            apiVersion: "7.1-preview.1");
    }

    [McpServerTool(Name = "repo_reply_to_comment"), Description("Responde a um comentário de PR.")]
    public async Task<string> ReplyToComment(
        [Description(EntityRefs.IdDescription)] JsonElement pullRequestId,
        int threadId,
        string content,
        bool confirm = true,
        string? repositoryId = null,
        string? project = null)
    {
        _writes.EnsureAllowed("repo_reply_to_comment", confirm);
        var pr = await ResolvePullRequestAsync(pullRequestId, repositoryId, project);
        return await _client.PostAsync(
            $"{pr.Path}/threads/{threadId}/comments",
            new { content, parentCommentId = 1, commentType = 1 });
    }

    [McpServerTool(Name = "analisar_pull_request"), Description("Uma chamada: dados do PR, policies, votos, threads e se está pronto para merge. Use antes de abrir diff, threads e policies em separado.")]
    public async Task<string> AnalyzePullRequest(
        [Description(EntityRefs.IdDescription)] JsonElement pullRequestId,
        string? repositoryId = null,
        string? project = null)
    {
        var readiness = await ValidateMergeReadiness(pullRequestId, repositoryId, project);
        using var doc = JsonDocument.Parse(readiness);
        var ready = doc.RootElement.TryGetProperty("ready", out var flag) && flag.ValueKind == JsonValueKind.True;
        return JsonUtil.Serialize(new
        {
            tool = "analisar_pull_request",
            verdict = ready ? "READY" : "BLOCKED",
            next = ready ? "repo_get_pull_request_diff só se a revisão de código ainda for necessária" : "resolver blockers antes de completar",
            readiness = JsonSerializer.Deserialize<object>(readiness),
        });
    }

    [McpServerTool(Name = "repo_validate_merge_readiness"), Description(
        "Verifica se um PR pode ser completado: avaliações oficiais de branch policy (fonte de verdade), votos e revisores obrigatórios, " +
        "threads de revisão não resolvidas, conflitos de merge, draft e status. Retorna blockers, warnings e o commit analisado. Somente leitura; não substitui aprovações obrigatórias.")]
    public async Task<string> ValidateMergeReadiness(
        [Description(EntityRefs.IdDescription)] JsonElement pullRequestId,
        string? repositoryId = null,
        string? project = null)
    {
        var pr = await ResolvePullRequestAsync(pullRequestId, repositoryId, project);
        using var prDoc = JsonDocument.Parse(await _client.GetAsync(pr.Path));
        var root = prDoc.RootElement;
        var blockers = new List<string>();
        var warnings = new List<string>();

        var status = Str(root, "status");
        if (status is not null && status != "active")
        {
            blockers.Add($"PR está '{status}', não 'active'.");
        }

        if (root.TryGetProperty("isDraft", out var draft) && draft.ValueKind == JsonValueKind.True)
        {
            blockers.Add("PR está em draft.");
        }

        switch (Str(root, "mergeStatus"))
        {
            case "conflicts":
                blockers.Add("Há conflitos de merge com a branch de destino.");
                break;
            case "rejectedByPolicy":
                blockers.Add("Merge rejeitado por policy.");
                break;
            case "failure":
                blockers.Add("A tentativa de merge falhou.");
                break;
            case "queued" or "notSet" or null:
                warnings.Add("Merge ainda não avaliado pelo servidor (mergeStatus queued/notSet).");
                break;
        }

        var reviewers = new List<object>();
        {
            foreach (var reviewer in Items(root, "reviewers"))
            {
                var name = Str(reviewer, "displayName") ?? Str(reviewer, "uniqueName") ?? "?";
                var vote = Int(reviewer, "vote") ?? 0;
                var required = reviewer.TryGetProperty("isRequired", out var req) && req.ValueKind == JsonValueKind.True;
                reviewers.Add(new { name, vote, voteLabel = VoteLabel(vote), required });
                if (vote == -10)
                {
                    blockers.Add($"{name} rejeitou o PR.");
                }
                else if (vote == -5)
                {
                    blockers.Add($"{name} está aguardando o autor.");
                }
                else if (required && vote < 5)
                {
                    blockers.Add($"Revisor obrigatório {name} ainda não aprovou.");
                }
            }
        }

        var policies = new List<object>();
        var policiesChecked = false;
        var repoProject = root.TryGetProperty("repository", out var repo) && repo.ValueKind == JsonValueKind.Object && repo.TryGetProperty("project", out var p) ? p : default;
        var projectId = Str(repoProject, "id");
        var projectName = Str(repoProject, "name") ?? (string.IsNullOrWhiteSpace(project) ? _client.Config.DefaultProject : project);
        if (projectId is null || projectName is null)
        {
            warnings.Add("Não foi possível identificar o projeto do PR para consultar as policies.");
        }
        else
        {
            try
            {
                using var evaluations = JsonDocument.Parse(await _client.GetAsync(
                    $"{Uri.EscapeDataString(projectName)}/_apis/policy/evaluations",
                    QueryParams.Of(("artifactId", $"vstfs:///CodeReview/CodeReviewId/{projectId}/{pr.Id}")),
                    apiVersion: "7.1-preview.1"));
                policiesChecked = true;
                foreach (var evaluation in Items(evaluations.RootElement))
                {
                    var configuration = evaluation.TryGetProperty("configuration", out var cfg) ? cfg : default;
                    var policyName = configuration.ValueKind == JsonValueKind.Object && configuration.TryGetProperty("type", out var type) ? Str(type, "displayName") : null;
                    var blocking = configuration.ValueKind == JsonValueKind.Object && configuration.TryGetProperty("isBlocking", out var b) && b.ValueKind == JsonValueKind.True;
                    var enabled = configuration.ValueKind != JsonValueKind.Object || !configuration.TryGetProperty("isEnabled", out var e) || e.ValueKind != JsonValueKind.False;
                    var policyStatus = Str(evaluation, "status");
                    policies.Add(new { name = policyName, status = policyStatus, blocking, enabled });
                    if (!enabled || policyStatus is "approved" or "notApplicable")
                    {
                        continue;
                    }

                    var message = $"Policy '{policyName ?? "?"}' está '{policyStatus}'.";
                    if (blocking)
                    {
                        blockers.Add(message);
                    }
                    else
                    {
                        warnings.Add(message + " (não bloqueante)");
                    }
                }
            }
            catch (AzureDevOpsHttpException ex)
            {
                warnings.Add("Policies não consultadas: " + ex.Message.Split('\n')[0]);
            }
        }

        var unresolved = new List<object>();
        using (var threads = JsonDocument.Parse(await _client.GetAsync($"{pr.Path}/threads")))
        {
            foreach (var thread in Items(threads.RootElement))
            {
                var threadStatus = Str(thread, "status");
                var deleted = thread.TryGetProperty("isDeleted", out var d) && d.ValueKind == JsonValueKind.True;
                if (deleted || threadStatus is not ("active" or "pending"))
                {
                    continue;
                }

                var first = thread.TryGetProperty("comments", out var comments) && comments.ValueKind == JsonValueKind.Array && comments.GetArrayLength() > 0
                    ? comments[0]
                    : default;
                if (first.ValueKind == JsonValueKind.Object && Str(first, "commentType") == "system")
                {
                    continue;
                }

                var context = thread.TryGetProperty("threadContext", out var ctx) && ctx.ValueKind == JsonValueKind.Object ? ctx : default;
                var line = context.ValueKind == JsonValueKind.Object && context.TryGetProperty("rightFileStart", out var start) ? Int(start, "line") : null;
                var content = first.ValueKind == JsonValueKind.Object ? Str(first, "content") : null;
                unresolved.Add(new
                {
                    threadId = Int(thread, "id"),
                    status = threadStatus,
                    filePath = context.ValueKind == JsonValueKind.Object ? Str(context, "filePath") : null,
                    line,
                    author = first.ValueKind == JsonValueKind.Object && first.TryGetProperty("author", out var author) ? Str(author, "displayName") : null,
                    comment = content is { Length: > 300 } ? content[..300] + "…" : content,
                });
            }
        }

        if (unresolved.Count > 0)
        {
            warnings.Add($"{unresolved.Count} thread(s) de revisão não resolvida(s). Se houver policy de resolução de comentários, ela aparece em blockers.");
        }

        if (!policiesChecked)
        {
            blockers.Add("Policies não verificadas; não é possível confirmar que o PR está pronto.");
        }

        return JsonUtil.Serialize(new
        {
            status = policiesChecked ? "success" : "partial",
            ready = blockers.Count == 0,
            pullRequestId = pr.Id,
            title = Str(root, "title"),
            sourceRefName = Str(root, "sourceRefName"),
            targetRefName = Str(root, "targetRefName"),
            analyzedSourceCommit = CommitId(root, "lastMergeSourceCommit"),
            blockers,
            warnings,
            policies,
            reviewers,
            unresolvedThreads = unresolved,
            note = "Revalide antes de completar: se analyzedSourceCommit mudar, rode novamente. repo_complete_pull_request respeita as mesmas policies.",
        });
    }

    private async Task<string> LinkedWorkItemsSummaryAsync(PullRequestTarget pr)
    {
        try
        {
            using var refs = JsonDocument.Parse(await _client.GetAsync($"{pr.Path}/workitems"));
            var ids = Items(refs.RootElement)
                .Select(r => Str(r, "id") is { } text && int.TryParse(text, out var id) ? id : Int(r, "id"))
                .OfType<int>()
                .Distinct()
                .Take(20)
                .ToArray();
            if (ids.Length == 0)
            {
                return "Work items vinculados: nenhum\n";
            }

            using var batch = JsonDocument.Parse(await _client.PostAsync("_apis/wit/workitemsbatch", new
            {
                ids,
                fields = new[] { "System.WorkItemType", "System.State", "System.Title", "System.Description", "Microsoft.VSTS.Common.AcceptanceCriteria" },
                errorPolicy = "omit",
            }));
            var text = new System.Text.StringBuilder("Work items vinculados:\n");
            foreach (var item in Items(batch.RootElement).Where(i => i.ValueKind == JsonValueKind.Object))
            {
                var fields = item.TryGetProperty("fields", out var f) ? f : default;
                text.Append($"  #{Int(item, "id")} [{Str(fields, "System.WorkItemType")} | {Str(fields, "System.State")}] {Str(fields, "System.Title")}\n");
                AppendField(text, "Descrição", Str(fields, "System.Description"));
                AppendField(text, "Critérios de aceite", Str(fields, "Microsoft.VSTS.Common.AcceptanceCriteria"));
            }

            return text.ToString();
        }
        catch (InvalidOperationException ex)
        {
            return $"Work items vinculados: indisponível ({ex.Message.Split('\n')[0]})\n";
        }

        static void AppendField(System.Text.StringBuilder text, string label, string? html)
        {
            var plain = PlainText(html);
            if (plain.Length > 0)
            {
                text.Append($"    {label}: {(plain.Length > 600 ? plain[..600] + "…" : plain)}\n");
            }
        }
    }

    private static string PlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var text = System.Text.RegularExpressions.Regex.Replace(html, @"<(br|/p|/div|/li)\s*/?>", " ", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", string.Empty);
        text = System.Net.WebUtility.HtmlDecode(text);
        return System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
    }

    private static string VoteLabel(int vote) => vote switch
    {
        10 => "aprovado",
        5 => "aprovado com sugestões",
        -5 => "aguardando autor",
        -10 => "rejeitado",
        _ => "sem voto",
    };

    private async Task<PullRequestTarget> ResolvePullRequestAsync(JsonElement pullRequestId, string? repositoryId, string? project)
    {
        var entity = EntityRefs.Resolve(pullRequestId, EntityKind.PullRequest, _client.Config);
        var id = entity.RequireId();
        var projectName = string.IsNullOrWhiteSpace(project) ? entity.Project : project;
        var repository = string.IsNullOrWhiteSpace(repositoryId) ? entity.Repository : repositoryId;
        if (string.IsNullOrWhiteSpace(repository))
        {
            using var doc = JsonDocument.Parse(await _client.GetAsync($"{Project(projectName)}_apis/git/pullrequests/{id}"));
            if (!doc.RootElement.TryGetProperty("repository", out var repo) || Str(repo, "id") is not { } repoId)
            {
                throw new InvalidOperationException($"Não foi possível descobrir o repositório do PR {id}; informe repositoryId.");
            }

            repository = repoId;
            if (string.IsNullOrWhiteSpace(projectName) && repo.TryGetProperty("project", out var repoProject))
            {
                projectName = Str(repoProject, "name");
            }
        }

        return new PullRequestTarget(Project(projectName), repository, id);
    }

    private async Task<FileContent> ReadFileAtAsync(PullRequestTarget pr, string path, string? commitId)
    {
        var bytes = await _client.GetBytesAsync($"{pr.RepositoryPath}/items", QueryParams.Of(
            ("path", path),
            ("includeContent", true),
            ("includeContentMetadata", true),
            ("versionDescriptor.version", commitId),
            ("versionDescriptor.versionType", commitId is null ? null : "commit")));
        using var doc = JsonDocument.Parse(bytes);
        var root = doc.RootElement;
        var isBinary = root.TryGetProperty("contentMetadata", out var meta)
            && meta.TryGetProperty("isBinary", out var binary)
            && binary.ValueKind == JsonValueKind.True;
        return new FileContent(Str(root, "content") ?? string.Empty, isBinary);
    }

    private static string? Str(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int? Int(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : null;

    private static IEnumerable<JsonElement> Items(JsonElement element, string property = "value") =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray()
            : [];

    private static string? CommitId(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var commit) ? Str(commit, "commitId") : null;

    private static string Short(string? commitId) => commitId is { Length: > 8 } ? commitId[..8] : commitId ?? "?";

    private sealed record PullRequestTarget(string Prefix, string Repository, int Id)
    {
        public string RepositoryPath => $"{Prefix}_apis/git/repositories/{Uri.EscapeDataString(Repository)}";

        public string Path => $"{RepositoryPath}/pullRequests/{Id}";
    }

    private sealed record FileContent(string Text, bool IsBinary);

    private string Project(string? project)
    {
        if (string.IsNullOrWhiteSpace(project))
        {
            return _client.Config.DefaultProject is { Length: > 0 } p
                ? Uri.EscapeDataString(p) + "/"
                : string.Empty;
        }

        return Uri.EscapeDataString(project) + "/";
    }

    private static string NormalizeRef(string value) =>
        value.StartsWith("refs/", StringComparison.OrdinalIgnoreCase) ? value : $"refs/heads/{value}";
}
