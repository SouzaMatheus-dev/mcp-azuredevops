namespace McpAzureDevOps.Auth;

public sealed class WindowsTokenProvider : ITokenProvider
{
    public string Mode => "windows-integrated";

    public bool UseDefaultCredentials => true;

    public Task<AuthHeader?> GetAuthorizationAsync(CancellationToken cancellationToken) =>
        Task.FromResult<AuthHeader?>(null);
}
