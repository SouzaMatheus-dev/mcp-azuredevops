using System.Globalization;
using System.Text.Json;

namespace McpAzureDevOps.Services;

public enum EntityKind
{
    WorkItem,
    PullRequest,
    Build,
    WikiPage,
    Commit,
    Repository,
}

public sealed record EntityRef(
    EntityKind Kind,
    int? Id = null,
    string? Project = null,
    string? Repository = null,
    string? Wiki = null,
    string? WikiPath = null,
    string? CommitId = null)
{
    public int RequireId() => Id ?? throw new InvalidOperationException($"A referência de {EntityRefs.Label(Kind)} não tem ID numérico.");
}

public static class EntityRefs
{
    public const string IdDescription = "ID numérico ou URL do Azure DevOps (navegador ou REST).";

    public static EntityRef Resolve(JsonElement value, EntityKind expected, McpConfig config) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt32(out var id) => new EntityRef(expected, id),
        JsonValueKind.String => Resolve(value.GetString(), expected, config),
        _ => throw new InvalidOperationException($"Informe o {Label(expected)} como ID numérico ou URL."),
    };

    public static EntityRef Resolve(string? value, EntityKind expected, McpConfig config)
    {
        var text = value?.Trim() ?? string.Empty;
        if (int.TryParse(text.TrimStart('#'), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return new EntityRef(expected, id);
        }

        var parsed = Parse(text, config);
        if (parsed.Kind != expected)
        {
            throw new InvalidOperationException($"A URL aponta para {Label(parsed.Kind)}, mas este parâmetro espera {Label(expected)}.");
        }

        return parsed;
    }

    public static int ResolveId(JsonElement value, EntityKind expected, McpConfig config) =>
        Resolve(value, expected, config).RequireId();

    public static EntityRef Parse(string url, McpConfig config)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new InvalidOperationException($"'{url}' não é ID numérico nem URL do Azure DevOps.");
        }

        var segments = RelativeSegments(uri, config);
        var query = ParseQuery(uri.Query);

        var apis = IndexOf(segments, "_apis");
        if (apis >= 0)
        {
            return ParseRest(segments, apis);
        }

        var workItems = IndexOf(segments, "_workitems");
        if (workItems >= 0 && Int(segments, workItems + 2) is { } workItemId)
        {
            return new EntityRef(EntityKind.WorkItem, workItemId, ProjectBefore(segments, workItems));
        }

        var git = IndexOf(segments, "_git");
        if (git >= 0 && git + 1 < segments.Count)
        {
            var repository = segments[git + 1];
            var project = ProjectBefore(segments, git) ?? repository;
            var action = At(segments, git + 2);
            if (Is(action, "pullrequest") && Int(segments, git + 3) is { } pullRequestId)
            {
                return new EntityRef(EntityKind.PullRequest, pullRequestId, project, repository);
            }

            if (Is(action, "commit") && At(segments, git + 3) is { } commitId)
            {
                return new EntityRef(EntityKind.Commit, Project: project, Repository: repository, CommitId: commitId);
            }

            return new EntityRef(EntityKind.Repository, Project: project, Repository: repository);
        }

        var build = IndexOf(segments, "_build");
        if (build >= 0 && IntValue(query, "buildId") is { } buildId)
        {
            return new EntityRef(EntityKind.Build, buildId, ProjectBefore(segments, build));
        }

        var wiki = IndexOf(segments, "_wiki");
        if (wiki >= 0 && Is(At(segments, wiki + 1), "wikis") && At(segments, wiki + 2) is { } wikiName)
        {
            var pageId = Int(segments, wiki + 3) ?? IntValue(query, "pageId");
            query.TryGetValue("pagePath", out var pagePath);
            return new EntityRef(EntityKind.WikiPage, pageId, ProjectBefore(segments, wiki), Wiki: wikiName, WikiPath: pagePath);
        }

        if (IntValue(query, "workitem") is { } boardItem)
        {
            var marker = segments.FindIndex(s => s.StartsWith('_'));
            return new EntityRef(EntityKind.WorkItem, boardItem, marker > 0 ? segments[marker - 1] : null);
        }

        throw new InvalidOperationException($"URL do Azure DevOps não reconhecida: {url}");
    }

    public static string Label(EntityKind kind) => kind switch
    {
        EntityKind.WorkItem => "work item",
        EntityKind.PullRequest => "pull request",
        EntityKind.Build => "build",
        EntityKind.WikiPage => "página wiki",
        EntityKind.Commit => "commit",
        _ => "repositório",
    };

    private static EntityRef ParseRest(List<string> segments, int apis)
    {
        var project = ProjectBefore(segments, apis);
        var area = At(segments, apis + 1);
        if (Is(area, "wit") && Is(At(segments, apis + 2), "workitems") && Int(segments, apis + 3) is { } workItemId)
        {
            return new EntityRef(EntityKind.WorkItem, workItemId, project);
        }

        if (Is(area, "git") && Is(At(segments, apis + 2), "repositories") && At(segments, apis + 3) is { } repository)
        {
            if (Is(At(segments, apis + 4), "pullrequests") && Int(segments, apis + 5) is { } pullRequestId)
            {
                return new EntityRef(EntityKind.PullRequest, pullRequestId, project, repository);
            }

            if (Is(At(segments, apis + 4), "commits") && At(segments, apis + 5) is { } commitId)
            {
                return new EntityRef(EntityKind.Commit, Project: project, Repository: repository, CommitId: commitId);
            }

            return new EntityRef(EntityKind.Repository, Project: project, Repository: repository);
        }

        if (Is(area, "build") && Is(At(segments, apis + 2), "builds") && Int(segments, apis + 3) is { } buildId)
        {
            return new EntityRef(EntityKind.Build, buildId, project);
        }

        if (Is(area, "wiki") && Is(At(segments, apis + 2), "wikis") && At(segments, apis + 3) is { } wiki
            && Is(At(segments, apis + 4), "pages") && Int(segments, apis + 5) is { } pageId)
        {
            return new EntityRef(EntityKind.WikiPage, pageId, project, Wiki: wiki);
        }

        throw new InvalidOperationException("URL REST do Azure DevOps não reconhecida.");
    }

    private static List<string> RelativeSegments(Uri uri, McpConfig config)
    {
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToList();
        if (config.Edition == AzureDevOpsEdition.Server)
        {
            var baseSegments = config.BaseUri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToList();
            var sameCollection = string.Equals(uri.Host, config.BaseUri.Host, StringComparison.OrdinalIgnoreCase)
                && segments.Count >= baseSegments.Count
                && segments.Take(baseSegments.Count).SequenceEqual(baseSegments, StringComparer.OrdinalIgnoreCase);
            if (!sameCollection)
            {
                throw new InvalidOperationException($"A URL não pertence à collection configurada ({config.BaseUri}).");
            }

            return segments.Skip(baseSegments.Count).ToList();
        }

        string organization;
        if (string.Equals(uri.Host, "dev.azure.com", StringComparison.OrdinalIgnoreCase) && segments.Count > 0)
        {
            organization = segments[0];
            segments = segments.Skip(1).ToList();
        }
        else if (uri.Host.EndsWith(".visualstudio.com", StringComparison.OrdinalIgnoreCase))
        {
            organization = uri.Host.Split('.')[0];
        }
        else
        {
            throw new InvalidOperationException($"Host '{uri.Host}' não é do Azure DevOps Services.");
        }

        if (!string.Equals(organization, config.Organization, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"A URL é da organização '{organization}', mas o servidor está configurado para '{config.Organization}'.");
        }

        return segments;
    }

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            result[Uri.UnescapeDataString(parts[0])] = parts.Length > 1 ? Uri.UnescapeDataString(parts[1].Replace('+', ' ')) : string.Empty;
        }

        return result;
    }

    private static int IndexOf(List<string> segments, string marker) =>
        segments.FindIndex(s => string.Equals(s, marker, StringComparison.OrdinalIgnoreCase));

    private static string? ProjectBefore(List<string> segments, int index) => index > 0 ? segments[index - 1] : null;

    private static string? At(List<string> segments, int index) => index >= 0 && index < segments.Count ? segments[index] : null;

    private static bool Is(string? segment, string expected) => string.Equals(segment, expected, StringComparison.OrdinalIgnoreCase);

    private static int? Int(List<string> segments, int index) =>
        int.TryParse(At(segments, index), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static int? IntValue(Dictionary<string, string> query, string key) =>
        query.TryGetValue(key, out var raw) && int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;
}
