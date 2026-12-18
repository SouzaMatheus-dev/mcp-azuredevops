using System.ComponentModel;
using System.Text.Json;
using System.Text.RegularExpressions;
using McpAzureDevOps.Services;
using ModelContextProtocol.Server;

namespace McpAzureDevOps.Tools;

[McpServerToolType]
public sealed class FlowTools
{
    private readonly WitTools _wit;
    private readonly RepoTools _repo;
    private readonly MutationGuard _writes;

    public FlowTools(WitTools wit, RepoTools repo, MutationGuard writes)
    {
        _wit = wit;
        _repo = repo;
        _writes = writes;
    }

    [McpServerTool(Name = "start_work"), Description("Cria work item, branch e PR, e liga o work item ao PR. Atalho do fluxo diário.")]
    public async Task<string> StartWork(
        string project,
        string title,
        string repositoryId,
        bool confirm = true,
        string workItemType = "Task",
        string? description = null,
        string? sourceBranchName = "main",
        string? targetBranchName = "main")
    {
        _writes.EnsureAllowed("start_work", confirm);
        var fields = new Dictionary<string, string> { ["System.Title"] = title };
        if (!string.IsNullOrWhiteSpace(description))
        {
            fields["System.Description"] = description;
        }

        var workItemJson = await _wit.CreateWorkItem(project, workItemType, JsonSerializer.Serialize(fields), confirm);
        var workItemId = ReadInt(workItemJson, "id");
        var slug = Slug(title);
        var branchName = $"wi-{workItemId}-{slug}";
        var branchJson = await _repo.CreateBranch(repositoryId, branchName, confirm, project, sourceBranchName);
        var prJson = await _repo.CreatePullRequest(
            repositoryId,
            $"refs/heads/{branchName}",
            string.IsNullOrWhiteSpace(targetBranchName) ? "refs/heads/main" : targetBranchName,
            $"{workItemId} {title}",
            confirm,
            project,
            description,
            workItems: workItemId.ToString());
        var pullRequestId = ReadInt(prJson, "pullRequestId");
        var linkJson = await _wit.LinkWorkItemToPullRequest(project, repositoryId, pullRequestId, workItemId, confirm);

        return JsonUtil.Serialize(new
        {
            workItemId,
            branchName,
            pullRequestId,
            workItem = JsonSerializer.Deserialize<object>(workItemJson),
            branch = JsonSerializer.Deserialize<object>(branchJson),
            pullRequest = JsonSerializer.Deserialize<object>(prJson),
            link = JsonSerializer.Deserialize<object>(linkJson),
        });
    }

    private static int ReadInt(string json, string property)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty(property, out var el) && el.TryGetInt32(out var value))
        {
            return value;
        }

        throw new InvalidOperationException($"Resposta sem '{property}' numérico.");
    }

    private static string Slug(string title)
    {
        var slug = Regex.Replace(title.Trim().ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
        if (slug.Length > 40)
        {
            slug = slug[..40].Trim('-');
        }

        return string.IsNullOrWhiteSpace(slug) ? "work" : slug;
    }
}
