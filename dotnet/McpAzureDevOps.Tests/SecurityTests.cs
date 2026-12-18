using McpAzureDevOps.Services;
using Xunit;

namespace McpAzureDevOps.Tests;

public sealed class SecurityTests
{
    [Fact]
    public void Host_allow_list_accepts_dev_azure_and_rejects_ssrf()
    {
        var list = new HostAllowList(new Uri("https://dev.azure.com/contoso/"));
        list.EnsureAllowed(new Uri("https://dev.azure.com/contoso/_apis/projects"));
        list.EnsureAllowed(new Uri("https://almsearch.dev.azure.com/contoso/_apis/search"));
        Assert.Throws<InvalidOperationException>(() => list.EnsureAllowed(new Uri("https://evil.example/steal")));
        Assert.Throws<InvalidOperationException>(() => list.EnsureAllowed(new Uri("http://dev.azure.com/contoso")));
    }

    [Fact]
    public void Server_base_url_is_allowed()
    {
        var list = new HostAllowList(new Uri("https://tfs.empresa.local/DefaultCollection/"));
        list.EnsureAllowed(new Uri("https://tfs.empresa.local/DefaultCollection/_apis/projects"));
        Assert.Throws<InvalidOperationException>(() => list.EnsureAllowed(new Uri("https://169.254.169.254/latest/meta-data")));
    }

    [Fact]
    public void Mutation_guard_blocks_writes_by_default()
    {
        var config = NewConfig();
        var guard = new MutationGuard(config);
        Assert.Throws<InvalidOperationException>(() => guard.EnsureAllowed("repo_create_branch", confirm: true));
    }

    [Fact]
    public void Mutation_guard_requires_explicit_confirm()
    {
        var config = NewConfig(("AZDO_ENABLE_WRITES", "true"));
        var guard = new MutationGuard(config);
        Assert.Throws<InvalidOperationException>(() => guard.EnsureAllowed("repo_create_branch", confirm: false));
        guard.EnsureAllowed("repo_create_branch", confirm: true);
    }

    [Fact]
    public void Redactor_removes_tokens()
    {
        var raw = "Authorization: Bearer abc.def.ghi token=supersecret";
        var redacted = SecretRedactor.Redact(raw);
        Assert.DoesNotContain("abc.def.ghi", redacted);
        Assert.DoesNotContain("supersecret", redacted);
        Assert.Contains("[REDACTED]", redacted);
    }

    [Fact]
    public void Auto_auth_uses_entra_on_services_and_windows_on_server()
    {
        var cloud = NewConfig();
        Assert.Equal(AzureDevOpsAuthMode.Entra, cloud.ResolveAuthMode());

        var server = NewConfig(
            ("AZDO_BASE_URL", "https://tfs.empresa.local/DefaultCollection"));
        Assert.Equal(AzureDevOpsEdition.Server, server.Edition);
        Assert.Equal(AzureDevOpsAuthMode.Windows, server.ResolveAuthMode());
    }

    private static McpConfig NewConfig(params (string Key, string Value)[] values)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["AZDO_ORG"] = "contoso",
        };
        foreach (var (key, value) in values)
        {
            map[key] = value;
        }

        return new McpConfig(name => map.TryGetValue(name, out var value) ? value : null);
    }
}
