using McpAzureDevOps.Services;

namespace McpAzureDevOps.Auth;

public static class TokenProviderFactory
{
    public static ITokenProvider Create(McpConfig config)
    {
        var mode = config.ResolveAuthMode();
        return mode switch
        {
            AzureDevOpsAuthMode.Windows => new WindowsTokenProvider(),
            AzureDevOpsAuthMode.Pat => new PatTokenProvider(config),
            AzureDevOpsAuthMode.DeviceCode => new EntraTokenProvider(config, deviceCode: true),
            _ => new EntraTokenProvider(config, deviceCode: false),
        };
    }
}
