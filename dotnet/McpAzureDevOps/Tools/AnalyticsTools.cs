using System.ComponentModel;
using System.Text.Json;
using System.Text.RegularExpressions;
using McpAzureDevOps.Services;
using ModelContextProtocol.Server;

namespace McpAzureDevOps.Tools;

[McpServerToolType]
public sealed partial class AnalyticsTools
{
    private static readonly HashSet<string> AllowedOptions = new(StringComparer.OrdinalIgnoreCase)
    {
        "$select", "$filter", "$apply", "$orderby", "$top", "$skip", "$expand", "$count", "$compute", "$skiptoken",
    };

    private readonly AzureDevOpsClient _client;

    public AnalyticsTools(AzureDevOpsClient client) => _client = client;

    [McpServerTool(Name = "analytics_query_odata"), Description(
        "Consulta somente leitura ao Analytics (OData) para análises históricas: cycle/lead time, aging, tendência de sprint, histórico de estados, execuções de pipeline e testes. " +
        "Ex.: entitySet=WorkItems, query=\"$select=WorkItemId,Title,State,CycleTimeDays&$filter=WorkItemType eq 'User Story' and CompletedDate ge 2026-01-01Z&$top=200\". " +
        "Entity sets comuns: WorkItems, WorkItemSnapshot, WorkItemRevisions, WorkItemBoardSnapshot, Iterations, Areas, Teams, PipelineRuns, TestResultsDaily. " +
        "Requer Analytics habilitado (padrão no Services; extensão no Server). Use nextLink da resposta para paginar.")]
    public async Task<string> QueryOData(
        [Description("Entity set OData, ex.: WorkItems.")] string entitySet,
        [Description("Opções OData ($select, $filter, $apply, $orderby, $top, $skip, $expand, $count, $compute) no formato de query string.")] string? query = null,
        [Description("Projeto. Recomendado: filtra os dados ao projeto e evita erros de permissão entre projetos.")] string? project = null,
        [Description("Versão do endpoint OData.")] string version = "v4.0-preview",
        [Description("Valor de nextLink de uma resposta anterior; quando informado, os demais parâmetros são ignorados.")] string? nextLink = null)
    {
        string payload;
        string source;
        if (!string.IsNullOrWhiteSpace(nextLink))
        {
            var next = ValidateNextLink(nextLink);
            payload = await _client.GetAbsoluteAsync(next);
            source = next.GetLeftPart(UriPartial.Path);
        }
        else
        {
            if (!EntitySet().IsMatch(entitySet))
            {
                throw new InvalidOperationException("entitySet inválido: use apenas letras (ex.: WorkItems).");
            }

            if (!VersionFormat().IsMatch(version))
            {
                throw new InvalidOperationException("version inválida (ex.: v4.0-preview, v3.0-preview, v1.0).");
            }

            var prefix = string.IsNullOrWhiteSpace(project) ? string.Empty : Uri.EscapeDataString(project) + "/";
            var path = $"{prefix}_odata/{version}/{entitySet}";
            payload = await _client.GetAsync(path, ParseOptions(query), apiVersion: string.Empty, hostKind: "analytics");
            source = path;
        }

        try
        {
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;
            var values = root.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Array ? value.Clone() : (JsonElement?)null;
            var link = root.TryGetProperty("@odata.nextLink", out var nl) ? nl.GetString() : null;
            return JsonUtil.Serialize(new
            {
                status = link is null ? "success" : "partial",
                source,
                returned = values?.GetArrayLength(),
                count = root.TryGetProperty("@odata.count", out var c) && c.TryGetInt64(out var total) ? total : (long?)null,
                isComplete = link is null,
                nextLink = link,
                value = values,
                warnings = link is null ? null : new[] { "Há mais páginas: chame novamente com nextLink." },
            });
        }
        catch (JsonException)
        {
            return JsonUtil.Serialize(new
            {
                status = "partial",
                source,
                isComplete = false,
                warnings = new[] { "Resposta maior que AZDO_MAX_RESPONSE_BYTES e foi truncada; use $select, $top ou $apply=aggregate para reduzir." },
                raw = payload,
            });
        }
    }

    internal static Dictionary<string, string?> ParseOptions(string? query)
    {
        var options = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(query))
        {
            return options;
        }

        foreach (var part in SplitOutsideQuotes(query.Trim().TrimStart('?')))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0)
            {
                throw new InvalidOperationException($"Opção OData inválida: '{part}'.");
            }

            var key = Uri.UnescapeDataString(part[..separator].Trim());
            if (!AllowedOptions.Contains(key))
            {
                throw new InvalidOperationException($"Opção OData não permitida: {key}. Permitidas: {string.Join(", ", AllowedOptions)}.");
            }

            options[key] = Uri.UnescapeDataString(part[(separator + 1)..].Trim());
        }

        return options;
    }

    private Uri ValidateNextLink(string nextLink)
    {
        if (!Uri.TryCreate(nextLink, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("nextLink inválido.");
        }

        var expected = _client.BuildUri("_odata", query: null, apiVersion: string.Empty, hostKind: "analytics");
        var root = expected.AbsolutePath[..expected.AbsolutePath.LastIndexOf("_odata", StringComparison.Ordinal)];
        if (!string.Equals(uri.Host, expected.Host, StringComparison.OrdinalIgnoreCase)
            || !uri.AbsolutePath.StartsWith(root, StringComparison.OrdinalIgnoreCase)
            || !uri.AbsolutePath.Contains("/_odata/", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("nextLink não pertence ao Analytics da organização configurada.");
        }

        return uri;
    }

    private static IEnumerable<string> SplitOutsideQuotes(string query)
    {
        var start = 0;
        var inQuotes = false;
        for (var i = 0; i < query.Length; i++)
        {
            if (query[i] == '\'')
            {
                inQuotes = !inQuotes;
            }
            else if (query[i] == '&' && !inQuotes)
            {
                if (i > start)
                {
                    yield return query[start..i];
                }

                start = i + 1;
            }
        }

        if (start < query.Length)
        {
            yield return query[start..];
        }
    }

    [GeneratedRegex("^[A-Za-z]{2,64}$")]
    private static partial Regex EntitySet();

    [GeneratedRegex(@"^v\d+\.\d+(-preview)?$")]
    private static partial Regex VersionFormat();
}
