using Azure.Core;
using Azure.Identity;
using McpAzureDevOps.Services;

namespace McpAzureDevOps.Auth;

public sealed class EntraTokenProvider : ITokenProvider
{
    private readonly TokenCredential _credential;
    private readonly string _mode;

    public EntraTokenProvider(McpConfig config, bool deviceCode)
    {
        _mode = deviceCode ? "device-code" : "entra-interactive";
        var cache = new TokenCachePersistenceOptions
        {
            Name = "McpAzureDevOps",
        };

        var recordPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "McpAzureDevOps",
            "auth-record.json");

        AuthenticationRecord? record = null;
        if (File.Exists(recordPath))
        {
            using var stream = File.OpenRead(recordPath);
            record = AuthenticationRecord.Deserialize(stream);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(recordPath)!);

        if (deviceCode)
        {
            _credential = new DeviceCodeCredential(new DeviceCodeCredentialOptions
            {
                TenantId = config.TenantId,
                ClientId = config.ClientId,
                TokenCachePersistenceOptions = cache,
                AuthenticationRecord = record,
                DeviceCodeCallback = (info, _) =>
                {
                    Console.Error.WriteLine();
                    Console.Error.WriteLine("SSO Azure DevOps — autenticação por código de dispositivo");
                    Console.Error.WriteLine(info.Message);
                    Console.Error.WriteLine();
                    return Task.CompletedTask;
                },
            });
        }
        else
        {
            _credential = new InteractiveBrowserCredential(new InteractiveBrowserCredentialOptions
            {
                TenantId = config.TenantId,
                ClientId = config.ClientId,
                TokenCachePersistenceOptions = cache,
                AuthenticationRecord = record,
                RedirectUri = new Uri("http://localhost"),
            });
        }
    }

    public string Mode => _mode;

    public bool UseDefaultCredentials => false;

    public async Task<AuthHeader?> GetAuthorizationAsync(CancellationToken cancellationToken)
    {
        var token = await _credential.GetTokenAsync(
            new TokenRequestContext([McpConfig.AzureDevOpsScope]),
            cancellationToken);
        return new AuthHeader("Bearer", token.Token);
    }
}
