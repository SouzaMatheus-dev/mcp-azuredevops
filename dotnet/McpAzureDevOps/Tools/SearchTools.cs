using System.ComponentModel;
using McpAzureDevOps.Services;
using ModelContextProtocol.Server;

namespace McpAzureDevOps.Tools;

[McpServerToolType]
public sealed class SearchTools
{
    private readonly AzureDevOpsClient _client;

    public SearchTools(AzureDevOpsClient client) => _client = client;

    [McpServerTool(Name = "search_code"), Description("Busca código nos repositórios Azure DevOps.")]
    public Task<string> SearchCode(
        string searchText,
        string? project = null,
        string? repository = null,
        string? path = null,
        string? branch = null,
        bool? includeFacets = null,
        int? skip = null,
        int? top = 25)
    {
        var filters = new Dictionary<string, object?>();
        if (!string.IsNullOrWhiteSpace(project)) filters["Project"] = new[] { project };
        if (!string.IsNullOrWhiteSpace(repository)) filters["Repository"] = new[] { repository };
        if (!string.IsNullOrWhiteSpace(path)) filters["Path"] = new[] { path };
        if (!string.IsNullOrWhiteSpace(branch)) filters["Branch"] = new[] { branch };
        var body = SearchBody(searchText, skip, top, includeFacets, filters);
        var prefix = string.IsNullOrWhiteSpace(project) ? string.Empty : Uri.EscapeDataString(project) + "/";
        return _client.PostAsync($"{prefix}_apis/search/codesearchresults", body, apiVersion: "7.1", hostKind: "search");
    }

    [McpServerTool(Name = "search_wiki"), Description("Busca páginas de wiki no Azure DevOps.")]
    public Task<string> SearchWiki(
        string searchText,
        string? project = null,
        string? wiki = null,
        bool? includeFacets = null,
        int? skip = null,
        int? top = 25)
    {
        var filters = new Dictionary<string, object?>();
        if (!string.IsNullOrWhiteSpace(project)) filters["Project"] = new[] { project };
        if (!string.IsNullOrWhiteSpace(wiki)) filters["Wiki"] = new[] { wiki };
        var body = SearchBody(searchText, skip, top, includeFacets, filters);
        var prefix = string.IsNullOrWhiteSpace(project) ? string.Empty : Uri.EscapeDataString(project) + "/";
        return _client.PostAsync($"{prefix}_apis/search/wikisearchresults", body, apiVersion: "7.1", hostKind: "search");
    }

    [McpServerTool(Name = "search_workitem"), Description("Busca work items por texto e filtros.")]
    public Task<string> SearchWorkitem(
        string searchText,
        string? project = null,
        string? areaPath = null,
        string? assignedTo = null,
        string? state = null,
        string? workItemType = null,
        bool? includeFacets = null,
        int? skip = null,
        int? top = 25)
    {
        var filters = new Dictionary<string, object?>();
        if (!string.IsNullOrWhiteSpace(project)) filters["System.TeamProject"] = new[] { project };
        if (!string.IsNullOrWhiteSpace(areaPath)) filters["System.AreaPath"] = new[] { areaPath };
        if (!string.IsNullOrWhiteSpace(assignedTo)) filters["System.AssignedTo"] = new[] { assignedTo };
        if (!string.IsNullOrWhiteSpace(state)) filters["System.State"] = new[] { state };
        if (!string.IsNullOrWhiteSpace(workItemType)) filters["System.WorkItemType"] = new[] { workItemType };
        var body = SearchBody(searchText, skip, top, includeFacets, filters);
        var prefix = string.IsNullOrWhiteSpace(project) ? string.Empty : Uri.EscapeDataString(project) + "/";
        return _client.PostAsync($"{prefix}_apis/search/workitemsearchresults", body, apiVersion: "7.1", hostKind: "search");
    }

    private static Dictionary<string, object?> SearchBody(string searchText, int? skip, int? top, bool? includeFacets, Dictionary<string, object?> filters) =>
        new()
        {
            ["searchText"] = searchText,
            ["$skip"] = skip ?? 0,
            ["$top"] = top ?? 25,
            ["includeFacets"] = includeFacets ?? false,
            ["filters"] = filters,
        };
}
