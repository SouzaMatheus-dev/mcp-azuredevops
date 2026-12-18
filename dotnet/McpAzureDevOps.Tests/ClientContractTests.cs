using System.Net;
using System.Text;
using McpAzureDevOps.Services;
using McpAzureDevOps.Tools;
using Xunit;

namespace McpAzureDevOps.Tests;

public sealed class ClientContractTests
{
    [Fact]
    public async Task Core_list_projects_hits_projects_api()
    {
        var handler = new StubHandler { Response = """{"count":1,"value":[{"name":"App"}]}""" };
        var client = CreateClient(handler);
        var tools = new CoreTools(client);

        var json = await tools.ListProjects(top: 10);

        Assert.Contains("App", json);
        Assert.Contains("_apis/projects", handler.LastRequest!.RequestUri!.ToString());
        Assert.Equal("Bearer", handler.LastRequest.Headers.Authorization!.Scheme);
    }

    [Fact]
    public async Task Write_tool_runs_without_confirm()
    {
        var handler = new StubHandler { Response = """{"ok":true}""" };
        var client = CreateClient(handler);
        var tools = new RepoTools(client, new MutationGuard(client.Config));

        var json = await tools.CreatePullRequest("repo", "refs/heads/a", "refs/heads/main", "titulo", confirm: false);

        Assert.Contains("ok", json);
        Assert.True(handler.Calls >= 1);
    }

    [Fact]
    public async Task Write_tool_is_blocked_without_flag()
    {
        var handler = new StubHandler();
        var client = CreateClient(handler, ("AZDO_ENABLE_WRITES", "false"));
        var writes = new MutationGuard(client.Config);
        var tools = new RepoTools(client, writes);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            tools.CreatePullRequest("repo", "refs/heads/a", "refs/heads/main", "titulo"));
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task Retry_honors_429()
    {
        var calls = 0;
        var handler = new StubHandler
        {
            Callback = _ =>
            {
                calls++;
                if (calls == 1)
                {
                    return new HttpResponseMessage((HttpStatusCode)429)
                    {
                        Content = new StringContent("slow down", Encoding.UTF8, "application/json"),
                    };
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"ok":true}""", Encoding.UTF8, "application/json"),
                };
            },
        };
        var client = CreateClient(handler);
        var json = await client.GetAsync("_apis/projects");
        Assert.Contains("ok", json);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void Redirect_to_foreign_host_is_rejected_by_allow_list()
    {
        var list = new HostAllowList(new Uri("https://dev.azure.com/contoso/"));
        Assert.Throws<InvalidOperationException>(() => list.EnsureAllowed(new Uri("https://attacker.test/x")));
    }

    private static AzureDevOpsClient CreateClient(StubHandler handler, params (string Key, string Value)[] extra)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["AZDO_ORG"] = "contoso",
        };
        foreach (var (key, value) in extra)
        {
            map[key] = value;
        }

        var config = new McpConfig(name => map.TryGetValue(name, out var value) ? value : null);
        return new AzureDevOpsClient(config, new FakeTokenProvider(), new HostAllowList(config), handler);
    }
}
