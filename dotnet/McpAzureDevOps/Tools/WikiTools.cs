using System.ComponentModel;
using System.Net;
using System.Text.Json;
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
        GetWikiPageWithFallback(project, wikiIdentifier, path, includeContent: false, recursionLevel);

    [McpServerTool(Name = "wiki_get_page_content"), Description("Obtém o conteúdo de uma página wiki por path, por ID (pageId) ou por URL (navegador ou REST).")]
    public Task<string> GetPageContent(
        string? wikiIdentifier = null,
        string? project = null,
        string? path = null,
        string? url = null,
        [Description("ID numérico da página ou URL do navegador (.../_wiki/wikis/{wiki}/{id}/...).")] JsonElement? pageId = null)
    {
        if (pageId is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } || IsBrowserWikiUrl(url))
        {
            var page = pageId is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } id
                ? EntityRefs.Resolve(id, EntityKind.WikiPage, _client.Config)
                : EntityRefs.Resolve(url, EntityKind.WikiPage, _client.Config);
            var wiki = wikiIdentifier ?? page.Wiki ?? throw new InvalidOperationException("Informe wikiIdentifier ou uma URL que contenha a wiki.");
            var pagesPath = PagesPath(project ?? page.Project, wiki);
            return page.Id is { } numericId
                ? _client.GetAsync($"{pagesPath}/{numericId}", QueryParams.Of(("includeContent", true)))
                : _client.GetAsync(pagesPath, QueryParams.Of(("path", page.WikiPath ?? "/"), ("includeContent", true)));
        }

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
            throw new InvalidOperationException("Informe pageId, url ou wikiIdentifier+project.");
        }

        return GetWikiPageWithFallback(project, wikiIdentifier, path, includeContent: true);
    }

    [McpServerTool(Name = "wiki_create_or_update_page"), Description("Cria ou atualiza uma página wiki pelo path. O ETag (If-Match) é resolvido automaticamente: se a página existe, é atualizada; senão, é criada.")]
    public async Task<string> CreateOrUpdatePage(
        string wikiIdentifier,
        string path,
        string content,
        bool confirm = true,
        string? project = null,
        string? branch = null,
        [Description("Opcional. Se omitido, o MCP lê a versão atual da página.")] string? etag = null,
        [Description("Comentário da revisão (mensagem do commit na wiki).")] string? comment = null,
        [Description("true: não grava nada; retorna o diff entre a versão atual e o novo conteúdo e o ETag lido.")] bool dryRun = false)
    {
        if (!dryRun)
        {
            _writes.EnsureAllowed("wiki_create_or_update_page", confirm);
        }

        var pagesPath = PagesPath(project, wikiIdentifier);
        ApiResponse? current = null;
        if (dryRun || string.IsNullOrWhiteSpace(etag))
        {
            try
            {
                current = await _client.SendWithHeadersAsync(HttpMethod.Get, pagesPath, QueryParams.Of(
                    ("path", path),
                    ("versionDescriptor.version", branch),
                    ("includeContent", dryRun)));
            }
            catch (AzureDevOpsHttpException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                current = null;
            }
        }

        if (dryRun)
        {
            return Preview(path, current, content);
        }

        return await WriteAsync(path, () => _client.PutAsync(
            pagesPath,
            new { content },
            QueryParams.Of(("path", path), ("comment", comment), ("versionDescriptor.version", branch)),
            headers: IfMatch(string.IsNullOrWhiteSpace(etag) ? current?.ETag : etag)));
    }

    [McpServerTool(Name = "wiki_update_page_by_id"), Description("Atualiza o conteúdo de uma página wiki pelo ID numérico (ou URL do navegador), sem depender do path. O ETag é resolvido automaticamente.")]
    public async Task<string> UpdatePageById(
        [Description("ID numérico da página ou URL do navegador (.../_wiki/wikis/{wiki}/{id}/...).")] JsonElement pageId,
        string content,
        bool confirm = true,
        [Description("Nome ou ID da wiki. Opcional se pageId for URL.")] string? wikiIdentifier = null,
        string? project = null,
        [Description("Comentário da revisão (mensagem do commit na wiki).")] string? comment = null,
        [Description("Opcional. Se omitido, o MCP lê a versão atual da página.")] string? etag = null,
        [Description("true: não grava nada; retorna o diff entre a versão atual e o novo conteúdo e o ETag lido.")] bool dryRun = false)
    {
        if (!dryRun)
        {
            _writes.EnsureAllowed("wiki_update_page_by_id", confirm);
        }

        var page = EntityRefs.Resolve(pageId, EntityKind.WikiPage, _client.Config);
        var id = page.RequireId();
        var wiki = wikiIdentifier ?? page.Wiki ?? throw new InvalidOperationException("Informe wikiIdentifier ou uma URL que contenha a wiki.");
        var pagePath = $"{PagesPath(project ?? page.Project, wiki)}/{id}";
        var version = etag;
        if (dryRun || string.IsNullOrWhiteSpace(version))
        {
            var current = await _client.SendWithHeadersAsync(HttpMethod.Get, pagePath, QueryParams.Of(("includeContent", dryRun)));
            if (dryRun)
            {
                return Preview($"page {id}", current, content);
            }

            version = current.ETag ?? throw new InvalidOperationException($"A página {id} não retornou ETag; informe etag manualmente.");
        }

        return await WriteAsync($"page {id}", () => _client.PatchAsync(
            pagePath,
            new { content },
            QueryParams.Of(("comment", comment)),
            headers: IfMatch(version)));
    }

    private static async Task<string> WriteAsync(string target, Func<Task<string>> write)
    {
        try
        {
            return await write();
        }
        catch (AzureDevOpsHttpException ex) when (ex.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.PreconditionFailed)
        {
            throw new AzureDevOpsHttpException(ex.StatusCode,
                $"A página ({target}) foi alterada por outra pessoa desde a leitura; nada foi sobrescrito. " +
                "Leia a versão atual (wiki_get_page_content), reaplique sua alteração sobre ela e tente novamente sem etag. " +
                "Detalhe: " + ex.Message);
        }
    }

    private static string Preview(string target, ApiResponse? current, string content)
    {
        var existing = string.Empty;
        if (current is not null)
        {
            using var doc = JsonDocument.Parse(current.Body);
            existing = doc.RootElement.TryGetProperty("content", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
        }

        var diff = UnifiedDiff.Create(UnifiedDiff.SplitLines(existing), UnifiedDiff.SplitLines(content), 3);
        return SecretRedactor.Redact(JsonUtil.Serialize(new
        {
            dryRun = true,
            target,
            action = current is null ? "create" : diff.Additions + diff.Deletions == 0 ? "noChange" : "update",
            etag = current?.ETag,
            additions = diff.Additions,
            deletions = diff.Deletions,
            diff = diff.Text,
            note = "Nada foi gravado. Para aplicar, chame novamente sem dryRun (opcionalmente com este etag para garantir que a página não mudou).",
        }));
    }

    private async Task<string> GetWikiPageWithFallback(
        string project,
        string wikiIdentifier,
        string? path,
        bool includeContent,
        string? recursionLevel = null)
    {
        var normalized = NormalizeWikiPath(path);
        try
        {
            return await _client.GetAsync(
                $"{Uri.EscapeDataString(project)}/_apis/wiki/wikis/{Uri.EscapeDataString(wikiIdentifier)}/pages",
                QueryParams.Of(
                    ("path", normalized),
                    ("recursionLevel", recursionLevel),
                    ("includeContent", includeContent)));
        }
        catch (AzureDevOpsHttpException ex) when ((int)ex.StatusCode == 404 && !normalized.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            return await _client.GetAsync(
                $"{Uri.EscapeDataString(project)}/_apis/wiki/wikis/{Uri.EscapeDataString(wikiIdentifier)}/pages",
                QueryParams.Of(
                    ("path", normalized.TrimEnd('/') + ".md"),
                    ("recursionLevel", recursionLevel),
                    ("includeContent", includeContent)));
        }
    }

    private static string NormalizeWikiPath(string? path)
    {
        var value = string.IsNullOrWhiteSpace(path) ? "/" : path.Trim();
        return value.StartsWith('/') ? value : "/" + value;
    }

    private string PagesPath(string? project, string wikiIdentifier)
    {
        var resolved = string.IsNullOrWhiteSpace(project) ? _client.Config.DefaultProject : project;
        var prefix = string.IsNullOrWhiteSpace(resolved) ? string.Empty : Uri.EscapeDataString(resolved) + "/";
        return $"{prefix}_apis/wiki/wikis/{Uri.EscapeDataString(wikiIdentifier)}/pages";
    }

    private static Dictionary<string, string>? IfMatch(string? version) =>
        string.IsNullOrWhiteSpace(version) ? null : new Dictionary<string, string> { ["If-Match"] = version };

    private static bool IsBrowserWikiUrl(string? url) =>
        !string.IsNullOrWhiteSpace(url) && url.Contains("/_wiki/", StringComparison.OrdinalIgnoreCase);
}
