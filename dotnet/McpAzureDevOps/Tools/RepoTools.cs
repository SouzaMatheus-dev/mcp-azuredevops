using System.ComponentModel;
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
    public Task<string> ListReposByProject(string project, string? repoNameFilter = null, int? skip = null, int? top = null) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/git/repositories", QueryParams.Of(
            ("includeHidden", false),
            ("$skip", skip),
            ("$top", top),
            ("name", repoNameFilter)));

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

    [McpServerTool(Name = "repo_create_branch"), Description("Cria uma branch. Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public async Task<string> CreateBranch(
        string repositoryId,
        string branchName,
        bool confirm = false,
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
    public Task<string> ListPullRequestsByCommits(string project, string repository, string commits, string? queryType = "lastMergedCommit")
    {
        var ids = commits.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var body = new { queries = new[] { new { items = ids, type = queryType } } };
        return _client.PostAsync($"{Uri.EscapeDataString(project)}/_apis/git/repositories/{Uri.EscapeDataString(repository)}/pullrequestquery", body);
    }

    [McpServerTool(Name = "repo_get_pull_request_by_id"), Description("Obtém um pull request pelo ID.")]
    public Task<string> GetPullRequestById(string repositoryId, int pullRequestId, string? project = null, bool? includeWorkItemRefs = null) =>
        _client.GetAsync($"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/pullrequests/{pullRequestId}", QueryParams.Of(
            ("includeWorkItemRefs", includeWorkItemRefs)));

    [McpServerTool(Name = "repo_get_pull_request_changes"), Description("Lista changes de um pull request.")]
    public Task<string> GetPullRequestChanges(string repositoryId, int pullRequestId, string? project = null, int iterationId = 1) =>
        _client.GetAsync($"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/pullRequests/{pullRequestId}/iterations/{iterationId}/changes");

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
    public Task<string> ListPullRequestThreads(string repositoryId, int pullRequestId, string? project = null, int? iteration = null, int? skip = null, int? top = null) =>
        _client.GetAsync($"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/pullRequests/{pullRequestId}/threads", QueryParams.Of(
            ("$iteration", iteration),
            ("$skip", skip),
            ("$top", top)));

    [McpServerTool(Name = "repo_list_pull_request_thread_comments"), Description("Lista comentários de uma thread de pull request.")]
    public Task<string> ListPullRequestThreadComments(string repositoryId, int pullRequestId, int threadId, string? project = null) =>
        _client.GetAsync($"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/pullRequests/{pullRequestId}/threads/{threadId}/comments");

    [McpServerTool(Name = "repo_create_pull_request"), Description("Cria um pull request. Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> CreatePullRequest(
        string repositoryId,
        string sourceRefName,
        string targetRefName,
        string title,
        bool confirm = false,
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

    [McpServerTool(Name = "repo_update_pull_request"), Description("Atualiza um pull request. Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> UpdatePullRequest(
        string repositoryId,
        int pullRequestId,
        bool confirm = false,
        string? project = null,
        string? title = null,
        string? description = null,
        string? status = null,
        bool? isDraft = null,
        string? targetRefName = null)
    {
        _writes.EnsureAllowed("repo_update_pull_request", confirm);
        return _client.PatchAsync(
            $"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/pullrequests/{pullRequestId}",
            new { title, description, status, isDraft, targetRefName });
    }

    [McpServerTool(Name = "repo_update_pull_request_reviewers"), Description("Adiciona ou remove reviewers de um PR. Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> UpdatePullRequestReviewers(
        string repositoryId,
        int pullRequestId,
        string reviewerIds,
        string action,
        bool confirm = false,
        string? project = null)
    {
        _writes.EnsureAllowed("repo_update_pull_request_reviewers", confirm);
        var ids = reviewerIds.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (string.Equals(action, "remove", StringComparison.OrdinalIgnoreCase))
        {
            return _client.DeleteAsync($"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/pullRequests/{pullRequestId}/reviewers/{Uri.EscapeDataString(ids[0])}");
        }

        var body = ids.Select(id => new { id, isRequired = false });
        return _client.PostAsync($"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/pullRequests/{pullRequestId}/reviewers", body);
    }

    [McpServerTool(Name = "repo_vote_pull_request"), Description("Vota em um pull request (-10, -5, 0, 5, 10). Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> VotePullRequest(string repositoryId, int pullRequestId, int vote, bool confirm = false, string? project = null, string? reviewerId = "me")
    {
        _writes.EnsureAllowed("repo_vote_pull_request", confirm);
        return _client.PutAsync(
            $"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/pullRequests/{pullRequestId}/reviewers/{Uri.EscapeDataString(reviewerId ?? "me")}",
            new { vote });
    }

    [McpServerTool(Name = "repo_create_pull_request_thread"), Description("Cria uma thread de comentário no PR. Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> CreatePullRequestThread(
        string repositoryId,
        int pullRequestId,
        string content,
        bool confirm = false,
        string? project = null,
        string? filePath = null,
        int? rightFileStartLine = null,
        int? rightFileStartOffset = null,
        int? rightFileEndLine = null,
        int? rightFileEndOffset = null,
        string? status = "active")
    {
        _writes.EnsureAllowed("repo_create_pull_request_thread", confirm);
        object? context = string.IsNullOrWhiteSpace(filePath)
            ? null
            : new
            {
                filePath,
                rightFileStart = new { line = rightFileStartLine ?? 1, offset = rightFileStartOffset ?? 1 },
                rightFileEnd = new { line = rightFileEndLine ?? rightFileStartLine ?? 1, offset = rightFileEndOffset ?? 1 },
            };
        return _client.PostAsync(
            $"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/pullRequests/{pullRequestId}/threads",
            new { comments = new[] { new { content, commentType = 1 } }, status, threadContext = context });
    }

    [McpServerTool(Name = "repo_update_pull_request_thread"), Description("Atualiza o status de uma thread de PR. Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> UpdatePullRequestThread(string repositoryId, int pullRequestId, int threadId, bool confirm = false, string? project = null, string? status = null)
    {
        _writes.EnsureAllowed("repo_update_pull_request_thread", confirm);
        return _client.PatchAsync(
            $"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/pullRequests/{pullRequestId}/threads/{threadId}",
            new { status });
    }

    [McpServerTool(Name = "repo_reply_to_comment"), Description("Responde a um comentário de PR. Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> ReplyToComment(string repositoryId, int pullRequestId, int threadId, string content, bool confirm = false, string? project = null)
    {
        _writes.EnsureAllowed("repo_reply_to_comment", confirm);
        return _client.PostAsync(
            $"{Project(project)}_apis/git/repositories/{Uri.EscapeDataString(repositoryId)}/pullRequests/{pullRequestId}/threads/{threadId}/comments",
            new { content, parentCommentId = 1, commentType = 1 });
    }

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
