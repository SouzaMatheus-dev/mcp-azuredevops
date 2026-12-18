using System.ComponentModel;
using McpAzureDevOps.Services;
using ModelContextProtocol.Server;

namespace McpAzureDevOps.Tools;

[McpServerToolType]
public sealed class CoreTools
{
    private readonly AzureDevOpsClient _client;

    public CoreTools(AzureDevOpsClient client) => _client = client;

    [McpServerTool(Name = "core_list_projects"), Description("Lista projetos da organização ou collection Azure DevOps.")]
    public Task<string> ListProjects(
        string? continuationToken = null,
        string? projectNameFilter = null,
        int? skip = null,
        string? stateFilter = null,
        int? top = null) =>
        _client.GetAsync("_apis/projects", QueryParams.Of(
            ("continuationToken", continuationToken),
            ("$skip", skip),
            ("$top", top),
            ("stateFilter", stateFilter),
            ("name", projectNameFilter)));

    [McpServerTool(Name = "core_list_project_teams"), Description("Lista times de um projeto Azure DevOps.")]
    public Task<string> ListProjectTeams(
        string project,
        bool? mine = null,
        int? skip = null,
        int? top = null) =>
        _client.GetAsync($"_apis/projects/{Uri.EscapeDataString(project)}/teams", QueryParams.Of(
            ("$mine", mine),
            ("$skip", skip),
            ("$top", top)));

    [McpServerTool(Name = "core_get_identity_ids"), Description("Busca identidades Azure DevOps pelo filtro de texto.")]
    public Task<string> GetIdentityIds(string searchFilter) =>
        _client.GetAsync("_apis/identities", QueryParams.Of(
            ("searchFilter", "General"),
            ("filterValue", searchFilter),
            ("queryMembership", "None")), apiVersion: "7.1", hostKind: "vssps");
}
