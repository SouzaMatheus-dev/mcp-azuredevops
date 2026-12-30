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

    public Task<string> PatchAsync(string path, object? body, IDictionary<string, string?>? query = null, string? apiVersion = null, string? hostKind = null, string? contentType = null, IDictionary<string, string>? headers = null, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Patch, path, query, body, apiVersion, hostKind, cancellationToken, contentType, headers);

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
        return await ReadPayloadAsync(response, cancellationToken);
    }

    public async Task<ApiResponse> SendWithHeadersAsync(
        HttpMethod method,
        string path,
        IDictionary<string, string?>? query = null,
        object? body = null,
        IDictionary<string, string>? headers = null,
        string? apiVersion = null,
        string? contentType = null,
        CancellationToken cancellationToken = default)
    {
        using var response = await SendCoreAsync(method, path, query, body, apiVersion, hostKind: null, cancellationToken, contentType, headers);
        var etag = response.Headers.TryGetValues("ETag", out var values) ? values.FirstOrDefault() : null;
        return new ApiResponse(await ReadPayloadAsync(response, cancellationToken), etag);
    }

    private async Task<string> ReadPayloadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var payload = await response.Content.ReadAsStringAsync(cancellationToken);
        if (payload.Length > _config.MaxResponseBytes)
        {
            payload = payload[.._config.MaxResponseBytes] +
                      $"\n[truncated] Exibidos {_config.MaxResponseBytes} bytes. Refine a consulta ou reduza o payload.";
        }

        return string.IsNullOrWhiteSpace(payload) ? "{\"ok\":true}" : SecretRedactor.Redact(payload);
    }

    public async Task<string> GetAbsoluteAsync(Uri uri, CancellationToken cancellationToken = default)
    {
        using var response = await SendCoreAsync(HttpMethod.Get, uri, body: null, cancellationToken);
        return await ReadPayloadAsync(response, cancellationToken);
    }

    private Task<HttpResponseMessage> SendCoreAsync(
        HttpMethod method,
        string path,
        IDictionary<string, string?>? query,
        object? body,
        string? apiVersion,
        string? hostKind,
        CancellationToken cancellationToken,
        string? contentType = null,
        IDictionary<string, string>? headers = null) =>
        SendCoreAsync(method, BuildUri(path, query, apiVersion ?? _config.ApiVersion, hostKind), body, cancellationToken, contentType, headers);

    private async Task<HttpResponseMessage> SendCoreAsync(
        HttpMethod method,
        Uri uri,
        object? body,
        CancellationToken cancellationToken,
        string? contentType = null,
        IDictionary<string, string>? headers = null)
    {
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

            var idempotent = method == HttpMethod.Get || method == HttpMethod.Head;
            try
            {
                response = await _http.SendAsync(request, cancellationToken);
            }
            catch (Exception ex) when (idempotent && attempt < _config.MaxRetries && !cancellationToken.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException)
            {
                await Task.Delay(Backoff(attempt, retryAfter: null), cancellationToken);
                continue;
            }
            catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new AzureDevOpsHttpException(HttpStatusCode.RequestTimeout, $"Timeout após {_config.TimeoutSeconds}s em {method} {uri.AbsolutePath}. Ajuste AZDO_TIMEOUT_SECONDS se a consulta for pesada.");
            }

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

            var transient = (int)response.StatusCode == 429
                || (idempotent && response.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout);
            if (transient && attempt < _config.MaxRetries)
            {
                var delay = Backoff(attempt, response.Headers.RetryAfter?.Delta);
                response.Dispose();
                await Task.Delay(delay, cancellationToken);
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync(cancellationToken);
                var status = response.StatusCode;
                var activity = response.Headers.TryGetValues("ActivityId", out var ids) ? $" (ActivityId: {ids.FirstOrDefault()})" : string.Empty;
                var message = SecretRedactor.Redact($"HTTP {(int)status} {response.ReasonPhrase}{Hint(status)}: {error}{activity}");
                response.Dispose();
                throw new AzureDevOpsHttpException(status, message);
            }

            return response;
        }

        throw new InvalidOperationException("Falha após retentativas no Azure DevOps.");
    }

    internal TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan MaxRetryAfter = TimeSpan.FromSeconds(60);

    private TimeSpan Backoff(int attempt, TimeSpan? retryAfter)
    {
        if (retryAfter is { } serverDelay)
        {
            return serverDelay > MaxRetryAfter ? MaxRetryAfter : serverDelay;
        }

        var exponential = RetryBaseDelay.TotalMilliseconds * Math.Pow(2, attempt);
        return TimeSpan.FromMilliseconds(exponential * (0.5 + Random.Shared.NextDouble() * 0.5));
    }

    private static string Hint(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized => " [não autenticado: refaça o login SSO ou apague %LOCALAPPDATA%\\McpAzureDevOps]",
        HttpStatusCode.Forbidden => " [sem permissão: a identidade autenticada não tem acesso a este recurso]",
        HttpStatusCode.NotFound => " [não encontrado ou sem permissão de leitura]",
        HttpStatusCode.Conflict or HttpStatusCode.PreconditionFailed => " [conflito de versão: o recurso mudou desde a leitura]",
        _ => string.Empty,
    };

    public Uri BuildUri(string path, IDictionary<string, string?>? query, string apiVersion, string? hostKind)
    {
        var root = hostKind switch
        {
            "search" => ReplaceSubdomain("almsearch"),
            "advsec" => ReplaceSubdomain("advsec"),
            "vssps" => ReplaceSubdomain("vssps"),
            "vsaex" => ReplaceSubdomain("vsaex"),
            "analytics" => ReplaceSubdomain("analytics"),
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
        var pairs = new List<string>();
        if (!string.IsNullOrWhiteSpace(apiVersion))
        {
            pairs.Add("api-version=" + Uri.EscapeDataString(apiVersion));
        }

        if (query is not null)
        {
            foreach (var (key, value) in query)
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    pairs.Add($"{Uri.EscapeDataString(key).Replace("%24", "$")}={Uri.EscapeDataString(value)}");
                }
            }
        }

        return string.Join("&", pairs);
    }
}

public sealed record ApiResponse(string Body, string? ETag);

public sealed class AzureDevOpsHttpException : InvalidOperationException
{
    public AzureDevOpsHttpException(HttpStatusCode statusCode, string message)
        : base(message)
    {
        StatusCode = statusCode;
    }

    public HttpStatusCode StatusCode { get; }
}
