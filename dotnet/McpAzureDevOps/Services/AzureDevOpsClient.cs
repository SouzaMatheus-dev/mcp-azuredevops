using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using McpAzureDevOps.Auth;

namespace McpAzureDevOps.Services;

public sealed class AzureDevOpsClient
{
    private readonly McpConfig _config;
    private readonly ITokenProvider _tokens;
    private readonly HostAllowList _allowList;
    private readonly HttpClient _http;

    public AzureDevOpsClient(McpConfig config, ITokenProvider tokens, HostAllowList allowList, HttpMessageHandler? handler = null)
    {
        _config = config;
        _tokens = tokens;
        _allowList = allowList;

        if (handler is null)
        {
            handler = new HttpClientHandler
            {
                UseDefaultCredentials = tokens.UseDefaultCredentials,
                AllowAutoRedirect = false,
            };
        }

        _http = new HttpClient(handler, disposeHandler: handler is HttpClientHandler)
        {
            Timeout = TimeSpan.FromSeconds(config.TimeoutSeconds),
        };
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("McpAzureDevOps/0.1");
    }

    public McpConfig Config => _config;

    public Task<string> GetAsync(string path, IDictionary<string, string?>? query = null, string? apiVersion = null, string? hostKind = null, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Get, path, query, body: null, apiVersion, hostKind, cancellationToken);

    public Task<string> PostAsync(string path, object? body, IDictionary<string, string?>? query = null, string? apiVersion = null, string? hostKind = null, string? contentType = null, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, path, query, body, apiVersion, hostKind, cancellationToken, contentType);

    public Task<string> PatchAsync(string path, object? body, IDictionary<string, string?>? query = null, string? apiVersion = null, string? hostKind = null, string? contentType = null, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Patch, path, query, body, apiVersion, hostKind, cancellationToken, contentType);

    public Task<string> PutAsync(string path, object? body, IDictionary<string, string?>? query = null, string? apiVersion = null, string? hostKind = null, string? contentType = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Put, path, query, body, apiVersion, hostKind, cancellationToken, contentType, headers);

    public Task<string> DeleteAsync(string path, IDictionary<string, string?>? query = null, string? apiVersion = null, string? hostKind = null, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Delete, path, query, body: null, apiVersion, hostKind, cancellationToken);

    public async Task<byte[]> GetBytesAsync(string path, IDictionary<string, string?>? query = null, string? apiVersion = null, string? hostKind = null, CancellationToken cancellationToken = default)
    {
        using var response = await SendCoreAsync(HttpMethod.Get, path, query, body: null, apiVersion, hostKind, cancellationToken);
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    public async Task<string> SendAsync(
        HttpMethod method,
        string path,
        IDictionary<string, string?>? query,
        object? body,
        string? apiVersion,
        string? hostKind,
        CancellationToken cancellationToken,
        string? contentType = null,
        IDictionary<string, string>? headers = null)
    {
        using var response = await SendCoreAsync(method, path, query, body, apiVersion, hostKind, cancellationToken, contentType, headers);
        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        if (payload.Length > _config.MaxResponseBytes)
        {
            payload = payload[.._config.MaxResponseBytes] + "\n[truncated]";
        }

        return string.IsNullOrWhiteSpace(payload) ? "{\"ok\":true}" : SecretRedactor.Redact(payload);
    }

    private async Task<HttpResponseMessage> SendCoreAsync(
        HttpMethod method,
        string path,
        IDictionary<string, string?>? query,
        object? body,
        string? apiVersion,
        string? hostKind,
        CancellationToken cancellationToken,
        string? contentType = null,
        IDictionary<string, string>? headers = null)
    {
        var uri = BuildUri(path, query, apiVersion ?? _config.ApiVersion, hostKind);
        _allowList.EnsureAllowed(uri);

        HttpResponseMessage? response = null;
        for (var attempt = 0; attempt <= _config.MaxRetries; attempt++)
        {
            using var request = new HttpRequestMessage(method, uri);
            var auth = await _tokens.GetAuthorizationAsync(cancellationToken);
            if (auth is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue(auth.Scheme, auth.Parameter);
            }

            if (headers is not null)
            {
                foreach (var header in headers)
                {
                    request.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
            }

            if (body is not null)
            {
                if (body is byte[] bytes)
                {
                    request.Content = new ByteArrayContent(bytes);
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType ?? "application/octet-stream");
                }
                else if (body is string raw && string.Equals(contentType, "text/plain", StringComparison.OrdinalIgnoreCase))
                {
                    request.Content = new StringContent(raw, Encoding.UTF8, "text/plain");
                }
                else
                {
                    var json = body is string s ? s : JsonSerializer.Serialize(body, JsonUtil.Options);
                    request.Content = new StringContent(json, Encoding.UTF8, contentType ?? "application/json");
                }
            }

            response = await _http.SendAsync(request, cancellationToken);
            if (response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.MovedPermanently or HttpStatusCode.RedirectKeepVerb or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                var location = response.Headers.Location;
                response.Dispose();
                if (location is null)
                {
                    throw new InvalidOperationException("Redirecionamento sem Location.");
                }

                var target = location.IsAbsoluteUri ? location : new Uri(uri, location);
                _allowList.EnsureAllowed(target);
                throw new InvalidOperationException($"Redirecionamento recusado para {target.Host}.");
            }

            if ((int)response.StatusCode == 429 && attempt < _config.MaxRetries)
            {
                var delay = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(Math.Pow(2, attempt + 1));
                response.Dispose();
                await Task.Delay(delay, cancellationToken);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync(cancellationToken);
                var message = SecretRedactor.Redact($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}: {error}");
                response.Dispose();
                throw new InvalidOperationException(message);
            }

            return response;
        }

        throw new InvalidOperationException("Falha após retentativas no Azure DevOps.");
    }

    public Uri BuildUri(string path, IDictionary<string, string?>? query, string apiVersion, string? hostKind)
    {
        var root = hostKind switch
        {
            "search" => ReplaceSubdomain("almsearch"),
            "advsec" => ReplaceSubdomain("advsec"),
            "vssps" => ReplaceSubdomain("vssps"),
            "vsaex" => ReplaceSubdomain("vsaex"),
            _ => _config.BaseUri,
        };

        var builder = new UriBuilder(new Uri(root, path.TrimStart('/')))
        {
            Query = BuildQuery(query, apiVersion),
        };
        return builder.Uri;
    }

    private Uri ReplaceSubdomain(string subdomain)
    {
        if (_config.Edition == AzureDevOpsEdition.Server)
        {
            return _config.BaseUri;
        }

        return new Uri($"https://{subdomain}.dev.azure.com/{Uri.EscapeDataString(_config.Organization)}/");
    }

    private static string BuildQuery(IDictionary<string, string?>? query, string apiVersion)
    {
        var pairs = new List<string> { "api-version=" + Uri.EscapeDataString(apiVersion) };
        if (query is not null)
        {
            foreach (var (key, value) in query)
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    pairs.Add($"{Uri.EscapeDataString(key)}={Uri.EscapeDataString(value)}");
                }
            }
        }

        return string.Join("&", pairs);
    }
}
