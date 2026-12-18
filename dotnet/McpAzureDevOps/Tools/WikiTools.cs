using System.ComponentModel;
using McpAzureDevOps.Services;
using ModelContextProtocol.Server;

namespace McpAzureDevOps.Tools;

[McpServerToolType]
public sealed class WikiTools
{
    private readonly AzureDevOpsClient _client;
    private readonly MutationGuard _writes;

    public WikiTools(AzureDevOpsClient client, MutationGuard writes)
    {
        _client = client;
        _writes = writes;
    }

    [McpServerTool(Name = "wiki_list_wikis"), Description("Lista wikis da organização ou projeto.")]
    public Task<string> ListWikis(string? project = null)
    {
        var prefix = string.IsNullOrWhiteSpace(project) ? string.Empty : Uri.EscapeDataString(project) + "/";
        return _client.GetAsync($"{prefix}_apis/wiki/wikis");
    }

    [McpServerTool(Name = "wiki_get_wiki"), Description("Obtém uma wiki pelo identificador.")]
    public Task<string> GetWiki(string wikiIdentifier, string? project = null)
    {
        var prefix = string.IsNullOrWhiteSpace(project) ? string.Empty : Uri.EscapeDataString(project) + "/";
        return _client.GetAsync($"{prefix}_apis/wiki/wikis/{Uri.EscapeDataString(wikiIdentifier)}");
    }

    [McpServerTool(Name = "wiki_list_pages"), Description("Lista páginas de uma wiki.")]
    public Task<string> ListPages(string wikiIdentifier, string project, string? continuationToken = null, int? pageViewsForDays = null, int? top = null) =>
        _client.PostAsync(
            $"{Uri.EscapeDataString(project)}/_apis/wiki/wikis/{Uri.EscapeDataString(wikiIdentifier)}/pagesbatch",
            new { continuationToken, pageViewsForDays, top = top ?? 100 });

    [McpServerTool(Name = "wiki_get_page"), Description("Obtém metadados de uma página wiki (sem conteúdo).")]
    public Task<string> GetPage(string wikiIdentifier, string project, string path, string? recursionLevel = null) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/wiki/wikis/{Uri.EscapeDataString(wikiIdentifier)}/pages", QueryParams.Of(
            ("path", path),
            ("recursionLevel", recursionLevel),
            ("includeContent", false)));

    [McpServerTool(Name = "wiki_get_page_content"), Description("Obtém o conteúdo de uma página wiki.")]
    public Task<string> GetPageContent(string? wikiIdentifier = null, string? project = null, string? path = null, string? url = null)
    {
        if (!string.IsNullOrWhiteSpace(url))
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                throw new InvalidOperationException("url inválida.");
            }

            var relative = uri.PathAndQuery.TrimStart('/');
            var orgPrefix = _client.Config.Organization + "/";
            if (relative.StartsWith(orgPrefix, StringComparison.OrdinalIgnoreCase))
            {
                relative = relative[orgPrefix.Length..];
            }

            return _client.GetAsync(relative.Split('?')[0], QueryParams.Of(("includeContent", true)));
        }

        if (string.IsNullOrWhiteSpace(wikiIdentifier) || string.IsNullOrWhiteSpace(project))
        {
            throw new InvalidOperationException("Informe url ou wikiIdentifier+project.");
        }

        return _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/wiki/wikis/{Uri.EscapeDataString(wikiIdentifier)}/pages", QueryParams.Of(
            ("path", path ?? "/"),
            ("includeContent", true)));
    }

    [McpServerTool(Name = "wiki_create_or_update_page"), Description("Cria ou atualiza uma página wiki. Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> CreateOrUpdatePage(
        string wikiIdentifier,
        string path,
        string content,
        bool confirm = false,
        string? project = null,
        string? branch = null,
        string? etag = null)
    {
        _writes.EnsureAllowed("wiki_create_or_update_page", confirm);
        var prefix = string.IsNullOrWhiteSpace(project) ? string.Empty : Uri.EscapeDataString(project) + "/";
        var headers = string.IsNullOrWhiteSpace(etag) ? null : new Dictionary<string, string> { ["If-Match"] = etag };
        return _client.PutAsync(
            $"{prefix}_apis/wiki/wikis/{Uri.EscapeDataString(wikiIdentifier)}/pages",
            new { content },
            QueryParams.Of(("path", path), ("versionDescriptor.version", branch)),
            headers: headers);
    }
}
