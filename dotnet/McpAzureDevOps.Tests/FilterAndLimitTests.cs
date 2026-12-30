using System.Net;
using System.Text;
using McpAzureDevOps.Services;
using McpAzureDevOps.Tools;
using Xunit;

namespace McpAzureDevOps.Tests;

public sealed class FilterAndLimitTests
{
    [Fact]
    public async Task Repo_name_filter_keeps_only_matching_repositories()
    {
        var handler = new StubHandler
        {
            Response = """
                {"count":3,"value":[{"name":"api"},{"name":"api-worker"},{"name":"web"}]}
                """,
        };
        var tools = new RepoTools(CreateClient(handler), new MutationGuard(CreateClient(handler).Config));

        var json = await tools.ListReposByProject("App", repoNameFilter: "api", top: 5);

        Assert.Contains("\"name\":\"api\"", json.Replace(" ", ""), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"name\":\"web\"", json.Replace(" ", ""), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("api-worker", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pull_request_query_defaults_to_lastMergeCommit()
    {
        string? body = null;
        var handler = new StubHandler
        {
            Callback = request =>
            {
                body = request.Content?.ReadAsStringAsync().GetAwaiter().GetResult();
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"results":[]}""", Encoding.UTF8, "application/json"),
                };
            },
        };
        var tools = new RepoTools(CreateClient(handler), new MutationGuard(CreateClient(handler).Config));

        await tools.ListPullRequestsByCommits("App", "api", "abc123");

        Assert.Contains("lastMergeCommit", body, StringComparison.Ordinal);
        Assert.DoesNotContain("lastMergedCommit", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Attachment_without_download_omits_content()
    {
        var handler = new StubHandler { Response = "conteudo-secreto" };
        var tools = new WitTools(CreateClient(handler), new MutationGuard(CreateClient(handler).Config));

        var json = await tools.GetWorkItemAttachment("42", download: false);

        Assert.Contains("download", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("conteudo-secreto", json, StringComparison.Ordinal);
        Assert.True(handler.Calls >= 1);
    }

    [Fact]
    public async Task Connection_data_uses_preview_without_changing_global_api_version()
    {
        var handler = new StubHandler
        {
            Response = """{"authenticatedUser":{"id":"1","providerDisplayName":"Dev"}}""",
        };
        var client = CreateClient(handler);
        await CurrentIdentity.GetAsync(client);

        Assert.Contains("api-version=7.1-preview.1", handler.LastRequest!.RequestUri!.Query, StringComparison.Ordinal);
        Assert.Equal("7.1", client.Config.ApiVersion);
    }

    private static AzureDevOpsClient CreateClient(StubHandler handler)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["AZDO_ORG"] = "contoso",
        };
        var config = new McpConfig(name => map.TryGetValue(name, out var value) ? value : null);
        return new AzureDevOpsClient(config, new FakeTokenProvider(), new HostAllowList(config), handler);
    }
}
