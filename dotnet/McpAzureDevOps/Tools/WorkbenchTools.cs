using System.ComponentModel;
using System.Text.Json;
using McpAzureDevOps.Services;
using ModelContextProtocol.Server;

namespace McpAzureDevOps.Tools;

[McpServerToolType]
public sealed class WorkbenchTools
{
    private static readonly string[] WorkItemFields =
    [
        "System.Id", "System.WorkItemType", "System.Title", "System.State", "System.TeamProject",
        "System.IterationPath", "System.ChangedDate", "System.Tags", "Microsoft.VSTS.Common.Priority",
    ];

    private readonly AzureDevOpsClient _client;
    private readonly WitTools _wit;

    public WorkbenchTools(AzureDevOpsClient client, WitTools wit)
    {
        _client = client;
        _wit = wit;
    }

    [McpServerTool(Name = "get_developer_workbench"), Description(
        "Visão consolidada do dia da identidade autenticada, em uma chamada: work items ativos atribuídos, PRs abertos por ela, PRs aguardando seu voto " +
        "e builds com falha disparados por ela, com próximas ações sugeridas. Somente leitura. Seções que falham voltam em warnings (status=partial).")]
    public async Task<string> GetDeveloperWorkbench(
        [Description("Projeto para PRs e builds. Padrão: AZDO_PROJECT. Work items cobrem todos os projetos quando omitido e sem padrão.")] string? project = null,
        [Description("Estados ignorados nos work items, separados por vírgula.")] string excludeStates = "Closed,Done,Removed,Resolved,Completed",
        [Description("Janela em dias para builds com falha.")] int buildDays = 7,
        [Description("Máximo de itens por seção.")] int top = 50)
    {
        top = Math.Clamp(top, 1, 200);
        var resolvedProject = string.IsNullOrWhiteSpace(project) ? _client.Config.DefaultProject : project;
        var warnings = new List<string>();
        var identity = await CurrentIdentity.GetAsync(_client);

        var workItems = await Section("workItems", warnings, async () =>
        {
            var states = excludeStates.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(s => $"'{s.Replace("'", "''")}'")
                .ToList();
            var wiql = "SELECT [System.Id] FROM WorkItems WHERE [System.AssignedTo] = @Me"
                + (states.Count > 0 ? $" AND [System.State] NOT IN ({string.Join(", ", states)})" : string.Empty)
                + (resolvedProject is null ? string.Empty : " AND [System.TeamProject] = @project")
                + " ORDER BY [System.ChangedDate] DESC";
            var result = await _wit.QueryWithDetailsAsync(wiql, resolvedProject, top, WorkItemFields);
            warnings.AddRange(result.Warnings.Select(w => "workItems: " + w));
            return result.Items.Select(item =>
            {
                var fields = item.TryGetProperty("fields", out var f) ? f : default;
                return new
                {
                    id = Int(item, "id"),
                    type = Str(fields, "System.WorkItemType"),
                    title = Str(fields, "System.Title"),
                    state = Str(fields, "System.State"),
                    project = Str(fields, "System.TeamProject"),
                    iteration = Str(fields, "System.IterationPath"),
                    priority = fields.ValueKind == JsonValueKind.Object && fields.TryGetProperty("Microsoft.VSTS.Common.Priority", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : (int?)null,
                    tags = Str(fields, "System.Tags"),
                    changedDate = Str(fields, "System.ChangedDate"),
                };
            }).ToList();
        });

        var myPullRequests = resolvedProject is null
            ? Skip<PullRequestSummary>("myPullRequests", warnings)
            : await Section("myPullRequests", warnings, async () =>
                (await PullRequestsAsync(resolvedProject, ("searchCriteria.creatorId", identity.Id), top))
                    .Select(pr => Summarize(pr, identity.Id)).ToList());

        var reviewsPending = resolvedProject is null
            ? Skip<PullRequestSummary>("reviewsPending", warnings)
            : await Section("reviewsPending", warnings, async () =>
                (await PullRequestsAsync(resolvedProject, ("searchCriteria.reviewerId", identity.Id), top))
                    .Where(pr => !string.Equals(Str(pr.TryGetProperty("createdBy", out var c) ? c : default, "id"), identity.Id, StringComparison.OrdinalIgnoreCase))
                    .Where(pr => MyVote(pr, identity.Id) is 0 or null)
                    .Where(pr => !(pr.TryGetProperty("isDraft", out var d) && d.ValueKind == JsonValueKind.True))
                    .Select(pr => Summarize(pr, identity.Id)).ToList());

        var failedBuilds = resolvedProject is null
            ? Skip<object>("failedBuilds", warnings)
            : await Section("failedBuilds", warnings, async () =>
            {
                using var doc = JsonDocument.Parse(await _client.GetAsync($"{Uri.EscapeDataString(resolvedProject)}/_apis/build/builds", QueryParams.Of(
                    ("requestedFor", identity.Id),
                    ("resultFilter", "failed"),
                    ("statusFilter", "completed"),
                    ("minTime", DateTime.UtcNow.AddDays(-Math.Clamp(buildDays, 1, 90)).ToString("o")),
                    ("queryOrder", "finishTimeDescending"),
                    ("$top", top))));
                return Items(doc.RootElement)
                    .Where(b => b.TryGetProperty("requestedFor", out var r) && string.Equals(Str(r, "id"), identity.Id, StringComparison.OrdinalIgnoreCase))
                    .Select(b => (object)new
                    {
                        id = Int(b, "id"),
                        buildNumber = Str(b, "buildNumber"),
                        definition = b.TryGetProperty("definition", out var d) ? Str(d, "name") : null,
                        sourceBranch = Str(b, "sourceBranch"),
                        finishTime = Str(b, "finishTime"),
                        reason = Str(b, "reason"),
                    })
                    .ToList();
            });

        var nextActions = new List<string>();
        foreach (var pr in myPullRequests ?? [])
        {
            if (pr.BlockedBy.Count > 0)
            {
                nextActions.Add($"PR {pr.Id} ({pr.Title}): {string.Join("; ", pr.BlockedBy)}.");
            }
        }

        if (reviewsPending is { Count: > 0 })
        {
            nextActions.Add($"{reviewsPending.Count} PR(s) aguardando sua revisão; use repo_get_pull_request_diff para revisar.");
        }

        if (failedBuilds is { Count: > 0 })
        {
            nextActions.Add($"{failedBuilds.Count} build(s) com falha disparados por você; use pipelines_diagnose_failure para a causa.");
        }

        return JsonUtil.Serialize(new
        {
            status = workItems is null || myPullRequests is null || reviewsPending is null || failedBuilds is null ? "partial" : "success",
            scope = new { organization = _client.Config.Organization, project = resolvedProject },
            identity = new { identity.Id, identity.DisplayName, identity.Account },
            data = new { workItems, myPullRequests, reviewsPending, failedBuilds },
            nextActions,
            warnings,
        });
    }

    private async Task<List<JsonElement>> PullRequestsAsync(string project, (string Key, string Value) criteria, int top)
    {
        using var doc = JsonDocument.Parse(await _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/git/pullrequests", QueryParams.Of(
            (criteria.Key, criteria.Value),
            ("searchCriteria.status", "active"),
            ("$top", top))));
        return Items(doc.RootElement).Select(e => e.Clone()).ToList();
    }

    private sealed record PullRequestSummary(
        int? Id,
        string? Title,
        string? Repository,
        string? SourceRefName,
        string? TargetRefName,
        bool IsDraft,
        string? MergeStatus,
        int? MyVote,
        string? CreationDate,
        List<string> BlockedBy);

    private static PullRequestSummary Summarize(JsonElement pr, string me)
    {
        var blockedBy = new List<string>();
        if (Str(pr, "mergeStatus") == "conflicts")
        {
            blockedBy.Add("conflitos de merge");
        }

        foreach (var reviewer in Items(pr, "reviewers"))
        {
            var vote = Int(reviewer, "vote");
            var name = Str(reviewer, "displayName") ?? "?";
            if (vote == -10)
            {
                blockedBy.Add($"rejeitado por {name}");
            }
            else if (vote == -5)
            {
                blockedBy.Add($"{name} aguarda o autor");
            }
        }

        return new PullRequestSummary(
            Int(pr, "pullRequestId"),
            Str(pr, "title"),
            pr.TryGetProperty("repository", out var repo) ? Str(repo, "name") : null,
            Str(pr, "sourceRefName"),
            Str(pr, "targetRefName"),
            pr.TryGetProperty("isDraft", out var d) && d.ValueKind == JsonValueKind.True,
            Str(pr, "mergeStatus"),
            MyVote(pr, me),
            Str(pr, "creationDate"),
            blockedBy);
    }

    private static int? MyVote(JsonElement pr, string me) =>
        Items(pr, "reviewers").Where(r => string.Equals(Str(r, "id"), me, StringComparison.OrdinalIgnoreCase)).Select(r => Int(r, "vote")).FirstOrDefault();

    private static async Task<List<T>?> Section<T>(string name, List<string> warnings, Func<Task<List<T>>> load)
    {
        try
        {
            return await load();
        }
        catch (InvalidOperationException ex)
        {
            warnings.Add($"{name}: falhou ({ex.Message.Split('\n')[0]})");
            return null;
        }
    }

    private static List<T>? Skip<T>(string name, List<string> warnings)
    {
        warnings.Add($"{name}: não consultado; informe project (ou AZDO_PROJECT).");
        return null;
    }

    private static IEnumerable<JsonElement> Items(JsonElement element, string property = "value") =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray()
            : [];

    private static string? Str(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int? Int(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number
            : null;
}
