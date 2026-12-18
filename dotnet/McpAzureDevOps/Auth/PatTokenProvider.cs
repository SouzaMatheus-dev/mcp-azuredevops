using System.Text;
using McpAzureDevOps.Services;

namespace McpAzureDevOps.Auth;

public sealed class PatTokenProvider : ITokenProvider
{
    private readonly string _pat;

    public PatTokenProvider(McpConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.PersonalAccessToken))
        {
            throw new InvalidOperationException(
                "AZDO_AUTH_MODE=pat exige AZDO_PAT. Prefira SSO Entra ou Windows Integrated Authentication.");
        }

        _pat = config.PersonalAccessToken;
    }

    public string Mode => "pat";

    public bool UseDefaultCredentials => false;

    public Task<AuthHeader?> GetAuthorizationAsync(CancellationToken cancellationToken)
    {
        var encoded = Convert.ToBase64String(Encoding.ASCII.GetBytes($":{_pat}"));
        return Task.FromResult<AuthHeader?>(new AuthHeader("Basic", encoded));
    }
}
