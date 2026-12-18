namespace McpAzureDevOps.Services;

public enum AzureDevOpsEdition
{
    Services,
    Server,
}

public enum AzureDevOpsAuthMode
{
    Auto,
    Entra,
    DeviceCode,
    Windows,
    Pat,
}

public sealed class McpConfig
{
    public const string AzureDevOpsResourceId = "499b84ac-1321-427f-aa17-267ca6975798";
    public const string AzureDevOpsScope = "499b84ac-1321-427f-aa17-267ca6975798/.default";
    public const string AzureCliPublicClientId = "04b07795-8ddb-461a-bbee-02f9e1bf7b46";

    public string Organization { get; }
    public string? Collection { get; }
    public string? DefaultProject { get; }
    public Uri BaseUri { get; }
    public AzureDevOpsEdition Edition { get; }
    public AzureDevOpsAuthMode AuthMode { get; }
    public string TenantId { get; }
    public string ClientId { get; }
    public string? PersonalAccessToken { get; }
    public string ApiVersion { get; }
    public bool EnableWrites { get; }
    public int TimeoutSeconds { get; }
    public int MaxResponseBytes { get; }
    public int MaxRetries { get; }
    public IReadOnlyList<string> ExtraAllowedHosts { get; }

    public McpConfig()
        : this(Environment.GetEnvironmentVariable)
    {
    }

    public McpConfig(Func<string, string?> env)
    {
        Organization = Required(env, "AZDO_ORG", "AZURE_DEVOPS_ORG");
        Collection = First(env, "AZDO_COLLECTION");
        DefaultProject = First(env, "AZDO_PROJECT");
        ApiVersion = First(env, "AZDO_API_VERSION") ?? "7.1";
        EnableWrites = GetBool(env, "AZDO_ENABLE_WRITES", defaultValue: false);
        TimeoutSeconds = GetInt(env, "AZDO_TIMEOUT_SECONDS", 30);
        MaxResponseBytes = GetInt(env, "AZDO_MAX_RESPONSE_BYTES", 4 * 1024 * 1024);
        MaxRetries = GetInt(env, "AZDO_MAX_RETRIES", 3);
        TenantId = First(env, "AZDO_TENANT_ID", "AZURE_TENANT_ID") ?? "organizations";
        ClientId = First(env, "AZDO_CLIENT_ID", "AZURE_CLIENT_ID") ?? AzureCliPublicClientId;
        PersonalAccessToken = First(env, "AZDO_PAT", "AZURE_DEVOPS_EXT_PAT", "SYSTEM_ACCESSTOKEN");

        AuthMode = ParseAuthMode(First(env, "AZDO_AUTH_MODE") ?? "auto");
        ExtraAllowedHosts = SplitHosts(First(env, "AZDO_ALLOW_HOSTS"));

        var baseUrl = First(env, "AZDO_BASE_URL", "AZURE_DEVOPS_BASE_URL");
        if (!string.IsNullOrWhiteSpace(baseUrl))
        {
            BaseUri = NormalizeBaseUri(baseUrl);
            Edition = AzureDevOpsEdition.Server;
        }
        else
        {
            BaseUri = new Uri($"https://dev.azure.com/{Uri.EscapeDataString(Organization)}/");
            Edition = AzureDevOpsEdition.Services;
        }
    }

    public Uri OrgUri => BaseUri;

    public string ResolveProject(string? project)
    {
        var value = string.IsNullOrWhiteSpace(project) ? DefaultProject : project;
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException("Informe project ou defina AZDO_PROJECT.");
        }

        return value;
    }

    private static AzureDevOpsAuthMode ParseAuthMode(string value) =>
        value.Trim().ToLowerInvariant() switch
        {
            "entra" or "interactive" or "sso" or "browser" => AzureDevOpsAuthMode.Entra,
            "device" or "devicecode" => AzureDevOpsAuthMode.DeviceCode,
            "windows" or "wia" or "negotiate" => AzureDevOpsAuthMode.Windows,
            "pat" => AzureDevOpsAuthMode.Pat,
            _ => AzureDevOpsAuthMode.Auto,
        };

    internal AzureDevOpsAuthMode ResolveAuthMode()
    {
        if (AuthMode != AzureDevOpsAuthMode.Auto)
        {
            return AuthMode;
        }

        if (Edition == AzureDevOpsEdition.Server)
        {
            return string.IsNullOrWhiteSpace(PersonalAccessToken)
                ? AzureDevOpsAuthMode.Windows
                : AzureDevOpsAuthMode.Pat;
        }

        return AzureDevOpsAuthMode.Entra;
    }

    private static Uri NormalizeBaseUri(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("AZDO_BASE_URL deve ser uma URL HTTPS absoluta.");
        }

        var builder = new UriBuilder(uri) { Query = string.Empty, Fragment = string.Empty };
        if (!builder.Path.EndsWith('/'))
        {
            builder.Path += "/";
        }

        return builder.Uri;
    }

    private static string Required(Func<string, string?> env, params string[] names)
    {
        var value = First(env, names);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Defina {names[0]} com a organização ou collection do Azure DevOps.");
        }

        return value.Trim();
    }

    private static string? First(Func<string, string?> env, params string[] names)
    {
        foreach (var name in names)
        {
            var value = env(name);
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return null;
    }

    private static bool GetBool(Func<string, string?> env, string name, bool defaultValue)
    {
        var value = env(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            return defaultValue;
        }

        return value.Equals("true", StringComparison.OrdinalIgnoreCase) || value == "1";
    }

    private static int GetInt(Func<string, string?> env, string name, int defaultValue)
    {
        var value = env(name);
        return int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : defaultValue;
    }

    private static IReadOnlyList<string> SplitHosts(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        return value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
