using McpAzureDevOps.Auth;

namespace McpAzureDevOps.Tests;

internal sealed class FakeTokenProvider : ITokenProvider
{
    public string Mode => "test";

    public bool UseDefaultCredentials => false;

    public Task<AuthHeader?> GetAuthorizationAsync(CancellationToken cancellationToken) =>
        Task.FromResult<AuthHeader?>(new AuthHeader("Bearer", "test-token"));
}
