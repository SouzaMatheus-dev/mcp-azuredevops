using System.ComponentModel;
using System.Text.Json;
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

    [McpServerTool(Name = "core_get_current_identity"), Description(
        "Retorna a identidade autenticada no MCP (ID estável, conta/e-mail, descriptor) e a organização. " +
        "É a identidade que @Me representa nas queries; pode ser diferente da pessoa que pediu a análise.")]
    public async Task<string> GetCurrentIdentity()
    {
        var identity = await CurrentIdentity.GetAsync(_client);
        var config = _client.Config;
        return JsonUtil.Serialize(new
        {
            id = identity.Id,
            displayName = identity.DisplayName,
            account = identity.Account,
            descriptor = identity.Descriptor,
            impersonated = identity.IsImpersonated,
            authorizedUserId = identity.IsImpersonated ? identity.AuthorizedUserId : null,
            organization = config.Organization,
            edition = config.Edition.ToString(),
            authMode = config.ResolveAuthMode().ToString(),
            defaultProject = config.DefaultProject,
            writesEnabled = config.EnableWrites,
        });
    }

    [McpServerTool(Name = "core_resolve_entity"), Description(
        "Interpreta uma URL do Azure DevOps copiada do navegador (work item, pull request, build, página wiki, commit, repositório) " +
        "e retorna tipo, projeto, repositório e ID. Com fetch=true (padrão) também retorna o recurso. " +
        "As demais ferramentas já aceitam URL nos parâmetros de ID; use esta quando não souber o tipo do link.")]
    public async Task<string> ResolveEntity(string url, bool fetch = true)
    {
        var entity = EntityRefs.Parse(url.Trim(), _client.Config);
        var request = fetch ? FetchAsync(entity) : null;
        var resource = request is null ? null : await request;
        return JsonUtil.Serialize(new
        {
            kind = entity.Kind.ToString(),
            id = entity.Id,
            project = entity.Project,
            repository = entity.Repository,
            wiki = entity.Wiki,
            wikiPath = entity.WikiPath,
            commitId = entity.CommitId,
            resource = resource is null ? null : AsJson(resource),
        });
    }

    private static object AsJson(string payload)
    {
        try
        {
            return JsonSerializer.Deserialize<JsonElement>(payload);
        }
        catch (JsonException)
        {
            return payload;
        }
    }

    private Task<string>? FetchAsync(EntityRef entity)
    {
        var prefix = string.IsNullOrWhiteSpace(entity.Project) ? string.Empty : Uri.EscapeDataString(entity.Project) + "/";
        var repository = entity.Repository is null ? null : Uri.EscapeDataString(entity.Repository);
        return entity.Kind switch
        {
            EntityKind.WorkItem => _client.GetAsync($"{prefix}_apis/wit/workitems/{entity.Id}"),
            EntityKind.PullRequest => _client.GetAsync($"{prefix}_apis/git/repositories/{repository}/pullrequests/{entity.Id}"),
            EntityKind.Build => _client.GetAsync($"{prefix}_apis/build/builds/{entity.Id}"),
            EntityKind.WikiPage when entity.Id is { } pageId && entity.Wiki is { } wiki =>
                _client.GetAsync($"{prefix}_apis/wiki/wikis/{Uri.EscapeDataString(wiki)}/pages/{pageId}"),
            EntityKind.WikiPage when entity.Wiki is { } wiki =>
                _client.GetAsync($"{prefix}_apis/wiki/wikis/{Uri.EscapeDataString(wiki)}/pages", QueryParams.Of(("path", entity.WikiPath ?? "/"))),
            EntityKind.Commit => _client.GetAsync($"{prefix}_apis/git/repositories/{repository}/commits/{Uri.EscapeDataString(entity.CommitId!)}"),
            EntityKind.Repository => _client.GetAsync($"{prefix}_apis/git/repositories/{repository}"),
            _ => null,
        };
    }
}
