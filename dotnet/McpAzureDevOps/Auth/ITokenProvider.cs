namespace McpAzureDevOps.Auth;

public sealed record AuthHeader(string Scheme, string Parameter);

public interface ITokenProvider
{
    string Mode { get; }

    bool UseDefaultCredentials { get; }

    Task<AuthHeader?> GetAuthorizationAsync(CancellationToken cancellationToken);
}
