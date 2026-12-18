namespace McpAzureDevOps.Services;

public sealed class HostAllowList
{
    private readonly HashSet<string> _exact;
    private readonly List<string> _suffixes;

    public HostAllowList(McpConfig config)
        : this(config.BaseUri, config.ExtraAllowedHosts)
    {
    }

    public HostAllowList(Uri baseUri, IEnumerable<string>? extraHosts = null)
    {
        _exact = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _suffixes =
        [
            ".dev.azure.com",
            ".visualstudio.com",
            ".vsassets.io",
        ];

        AddHost(baseUri.Host);
        if (extraHosts is not null)
        {
            foreach (var host in extraHosts)
            {
                AddHost(host);
            }
        }
    }

    public void EnsureAllowed(Uri uri)
    {
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"URL recusada: apenas HTTPS é permitido ({uri.Scheme}).");
        }

        if (IsAllowed(uri.Host))
        {
            return;
        }

        throw new InvalidOperationException($"Host não autorizado: {uri.Host}.");
    }

    public bool IsAllowed(string host)
    {
        if (_exact.Contains(host))
        {
            return true;
        }

        return _suffixes.Any(suffix => host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
    }

    private void AddHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return;
        }

        var trimmed = host.Trim().TrimStart('*');
        if (trimmed.StartsWith('.'))
        {
            _suffixes.Add(trimmed);
            return;
        }

        _exact.Add(trimmed);
        if (trimmed.Contains('.', StringComparison.Ordinal))
        {
            var suffix = trimmed[trimmed.IndexOf('.')..];
            if (!_suffixes.Contains(suffix, StringComparer.OrdinalIgnoreCase))
            {
                _suffixes.Add(suffix);
            }
        }
    }
}
