using System.Net;
using System.Text;
using System.Text.Json;
using McpAzureDevOps.Services;
using McpAzureDevOps.Tools;
using Xunit;

namespace McpAzureDevOps.Tests;

public sealed class EvolutionTests
{
    private static readonly McpConfig Config = Configure(writes: true);

    private const string Me = "11111111-1111-1111-1111-111111111111";

    private const string ConnectionData = """
        {"authenticatedUser":{"id":"11111111-1111-1111-1111-111111111111","providerDisplayName":"Dev Teste","subjectDescriptor":"aad.abc",
           "properties":{"Account":{"$type":"System.String","$value":"dev@example.com"}}},
         "authorizedUser":{"id":"11111111-1111-1111-1111-111111111111"}}
        """;

    [Fact]
    public async Task Get_retries_transient_503_and_post_does_not()
    {
        var calls = 0;
        var handler = new StubHandler
        {
            Callback = _ => ++calls == 1 ? Status(HttpStatusCode.ServiceUnavailable) : Json("""{"ok":true}"""),
        };
        var client = Client(handler);

        await client.GetAsync("_apis/projects");
        Assert.Equal(2, calls);

        calls = 0;
        var ex = await Assert.ThrowsAsync<AzureDevOpsHttpException>(() => client.PostAsync("_apis/wit/wiql", new { query = "x" }));
        Assert.Equal(1, calls);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, ex.StatusCode);
    }

    [Fact]
    public async Task Error_message_carries_hint_and_activity_id()
    {
        var handler = new StubHandler
        {
            Callback = _ =>
            {
                var response = Status(HttpStatusCode.Forbidden);
                response.Headers.TryAddWithoutValidation("ActivityId", "act-42");
                return response;
            },
        };

        var ex = await Assert.ThrowsAsync<AzureDevOpsHttpException>(() => Client(handler).GetAsync("_apis/projects"));
        Assert.Contains("sem permissão", ex.Message);
        Assert.Contains("ActivityId: act-42", ex.Message);
    }

    [Fact]
    public async Task Current_identity_reads_connection_data()
    {
        var handler = new StubHandler { Response = ConnectionData };

        using var doc = JsonDocument.Parse(await new CoreTools(Client(handler)).GetCurrentIdentity());

        Assert.Equal(Me, doc.RootElement.GetProperty("id").GetString());
        Assert.Equal("dev@example.com", doc.RootElement.GetProperty("account").GetString());
        Assert.False(doc.RootElement.GetProperty("impersonated").GetBoolean());
        Assert.EndsWith("/contoso/_apis/connectionData", handler.Requests[0].Url.Split('?')[0]);
    }

    [Fact]
    public async Task Wiql_with_fields_hydrates_in_batch_and_flags_truncation()
    {
        string? batchBody = null;
        var handler = new StubHandler
        {
            Callback = request =>
            {
                if (request.RequestUri!.AbsolutePath.EndsWith("/wiql"))
                {
                    return Json("""{"queryType":"flat","workItems":[{"id":1},{"id":2},{"id":3}]}""");
                }

                batchBody = request.Content!.ReadAsStringAsync().Result;
                return Json("""{"value":[{"id":1,"fields":{"System.Title":"A"}},{"id":2,"fields":{"System.Title":"B"}}]}""");
            },
        };
        var tools = new WitTools(Client(handler), new MutationGuard(Config));

        using var doc = JsonDocument.Parse(await tools.QueryByWiql("SELECT [System.Id] FROM WorkItems", top: 3, fields: "System.Title, System.State"));

        Assert.Contains("/_apis/wit/workitemsbatch", handler.Requests[1].Url);
        Assert.Contains("\"System.State\"", batchBody);
        Assert.Equal("partial", doc.RootElement.GetProperty("status").GetString());
        Assert.False(doc.RootElement.GetProperty("isComplete").GetBoolean());
        Assert.Equal(2, doc.RootElement.GetProperty("returned").GetInt32());
        Assert.Equal(2, doc.RootElement.GetProperty("warnings").GetArrayLength());
    }

    [Fact]
    public async Task Analytics_uses_analytics_host_without_api_version()
    {
        var handler = new StubHandler { Response = """{"value":[{"WorkItemId":1}],"@odata.nextLink":"https://analytics.dev.azure.com/contoso/App/_odata/v4.0-preview/WorkItems?$skiptoken=10"}""" };
        var tools = new AnalyticsTools(Client(handler));

        using var doc = JsonDocument.Parse(await tools.QueryOData("WorkItems", "$select=WorkItemId,Title&$filter=State eq 'Active' and Title eq 'a&b'&$top=10", "App"));

        var uri = new Uri(handler.Requests[0].Url);
        Assert.Equal("analytics.dev.azure.com", uri.Host);
        Assert.Equal("/contoso/App/_odata/v4.0-preview/WorkItems", uri.AbsolutePath);
        Assert.DoesNotContain("api-version", uri.Query);
        Assert.Contains("$select=WorkItemId%2CTitle", uri.Query);
        Assert.Contains("a%26b", uri.Query);
        Assert.Equal("partial", doc.RootElement.GetProperty("status").GetString());

        await tools.QueryOData("ignored", nextLink: doc.RootElement.GetProperty("nextLink").GetString());
        Assert.Contains("$skiptoken=10", handler.Requests[1].Url);
    }

    [Theory]
    [InlineData("WorkItems", "$delete=1")]
    [InlineData("WorkItems?x", null)]
    [InlineData("../_apis/wit", null)]
    public async Task Analytics_rejects_unsafe_input(string entitySet, string? query)
    {
        var handler = new StubHandler();
        await Assert.ThrowsAsync<InvalidOperationException>(() => new AnalyticsTools(Client(handler)).QueryOData(entitySet, query));
        Assert.Equal(0, handler.Calls);
    }

    [Theory]
    [InlineData("https://evil.example.com/contoso/_odata/v4.0-preview/WorkItems")]
    [InlineData("https://analytics.dev.azure.com/fabrikam/_odata/v4.0-preview/WorkItems")]
    [InlineData("https://analytics.dev.azure.com/contoso/_apis/wit/workitems")]
    public async Task Analytics_rejects_foreign_next_link(string nextLink)
    {
        var handler = new StubHandler();
        await Assert.ThrowsAsync<InvalidOperationException>(() => new AnalyticsTools(Client(handler)).QueryOData("WorkItems", nextLink: nextLink));
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task Merge_readiness_reports_policy_reviewer_and_thread_blockers()
    {
        var handler = PullRequestHandler(
            reviewers: """[{"id":"r1","displayName":"Ana","vote":0,"isRequired":true},{"id":"r2","displayName":"Bia","vote":10}]""",
            policies: """[{"status":"rejected","configuration":{"isBlocking":true,"isEnabled":true,"type":{"displayName":"Build"}}},{"status":"approved","configuration":{"isBlocking":true,"isEnabled":true,"type":{"displayName":"Minimum reviewers"}}}]""",
            threads: """[{"id":7,"status":"active","threadContext":{"filePath":"/src/a.cs","rightFileStart":{"line":12}},"comments":[{"content":"Tratar null","commentType":"text","author":{"displayName":"Bia"}}]},{"id":8,"status":"active","comments":[{"content":"Policy","commentType":"system"}]},{"id":9,"status":"fixed","comments":[{"content":"ok"}]}]""");

        using var doc = JsonDocument.Parse(await new RepoTools(Client(handler), new MutationGuard(Config)).ValidateMergeReadiness(Element("5"), "Api"));
        var root = doc.RootElement;

        Assert.False(root.GetProperty("ready").GetBoolean());
        var blockers = root.GetProperty("blockers").EnumerateArray().Select(b => b.GetString()).ToList();
        Assert.Contains(blockers, b => b!.Contains("Ana"));
        Assert.Contains(blockers, b => b!.Contains("Build"));
        Assert.Single(root.GetProperty("unresolvedThreads").EnumerateArray());
        Assert.Equal(12, root.GetProperty("unresolvedThreads")[0].GetProperty("line").GetInt32());
        Assert.Equal("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", root.GetProperty("analyzedSourceCommit").GetString());
        Assert.Contains(handler.Requests, r => r.Url.Contains("artifactId=vstfs%3A%2F%2F%2FCodeReview%2FCodeReviewId%2Fp-1%2F5"));
    }

    [Fact]
    public async Task Merge_readiness_is_ready_when_everything_is_approved()
    {
        var handler = PullRequestHandler(
            reviewers: """[{"id":"r1","displayName":"Ana","vote":10,"isRequired":true}]""",
            policies: """[{"status":"approved","configuration":{"isBlocking":true,"isEnabled":true,"type":{"displayName":"Build"}}}]""",
            threads: """[]""");

        using var doc = JsonDocument.Parse(await new RepoTools(Client(handler), new MutationGuard(Config)).ValidateMergeReadiness(Element("5"), "Api"));

        Assert.True(doc.RootElement.GetProperty("ready").GetBoolean());
        Assert.Equal(0, doc.RootElement.GetProperty("blockers").GetArrayLength());
    }

    [Fact]
    public async Task Workbench_returns_partial_result_when_a_section_fails()
    {
        var handler = new StubHandler
        {
            Callback = request =>
            {
                var path = request.RequestUri!.AbsolutePath;
                var query = Uri.UnescapeDataString(request.RequestUri.Query);
                if (path.EndsWith("/connectionData"))
                {
                    return Json(ConnectionData);
                }

                if (path.EndsWith("/wiql"))
                {
                    return Json("""{"queryType":"flat","workItems":[{"id":42}]}""");
                }

                if (path.EndsWith("/workitemsbatch"))
                {
                    return Json("""{"value":[{"id":42,"fields":{"System.Title":"Tarefa","System.State":"Active","System.WorkItemType":"Task"}}]}""");
                }

                if (path.EndsWith("/_apis/build/builds"))
                {
                    return Status(HttpStatusCode.InternalServerError);
                }

                return query.Contains("creatorId")
                    ? Json("""{"value":[{"pullRequestId":1,"title":"Meu PR","mergeStatus":"conflicts","createdBy":{"id":"11111111-1111-1111-1111-111111111111"},"reviewers":[]}]}""")
                    : Json("""{"value":[{"pullRequestId":2,"title":"Revisar","createdBy":{"id":"outro"},"reviewers":[{"id":"11111111-1111-1111-1111-111111111111","vote":0}]},{"pullRequestId":3,"title":"Já votei","createdBy":{"id":"outro"},"reviewers":[{"id":"11111111-1111-1111-1111-111111111111","vote":10}]}]}""");
            },
        };
        var client = Client(handler);
        var tools = new WorkbenchTools(client, new WitTools(client, new MutationGuard(Config)));

        using var doc = JsonDocument.Parse(await tools.GetDeveloperWorkbench());
        var root = doc.RootElement;
        var data = root.GetProperty("data");

        Assert.Equal("partial", root.GetProperty("status").GetString());
        Assert.Equal(42, data.GetProperty("workItems")[0].GetProperty("id").GetInt32());
        Assert.False(data.TryGetProperty("failedBuilds", out _));
        Assert.Single(data.GetProperty("reviewsPending").EnumerateArray());
        Assert.Contains(root.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.StartsWith("failedBuilds: falhou"));
        Assert.Contains(root.GetProperty("nextActions").EnumerateArray(), a => a.GetString()!.Contains("conflitos"));
        var wiql = handler.Requests.First(r => r.Url.Contains("/wiql")).Url;
        Assert.Contains("/contoso/App/_apis/wit/wiql", wiql);
    }

    [Fact]
    public async Task Wiki_dry_run_previews_diff_without_writing_even_when_writes_are_disabled()
    {
        var handler = new StubHandler
        {
            Callback = _ =>
            {
                var response = Json("""{"id":10,"content":"linha 1\nlinha 2\n"}""");
                response.Headers.TryAddWithoutValidation("ETag", "\"v7\"");
                return response;
            },
        };
        var tools = new WikiTools(Client(handler, Configure(writes: false)), new MutationGuard(Configure(writes: false)));

        using var doc = JsonDocument.Parse(await tools.CreateOrUpdatePage("App.wiki", "/Pagina", "linha 1\nlinha 2 alterada\n", dryRun: true));

        Assert.All(handler.Requests, r => Assert.Equal("GET", r.Method));
        Assert.Equal("update", doc.RootElement.GetProperty("action").GetString());
        Assert.Equal("\"v7\"", doc.RootElement.GetProperty("etag").GetString());
        Assert.Contains("+linha 2 alterada", doc.RootElement.GetProperty("diff").GetString());
    }

    [Fact]
    public async Task Wiki_conflict_explains_how_to_reconcile()
    {
        var handler = new StubHandler
        {
            Callback = request => request.Method == HttpMethod.Get ? Json("""{"id":10}""") : Status(HttpStatusCode.PreconditionFailed),
        };
        var tools = new WikiTools(Client(handler), new MutationGuard(Config));

        var ex = await Assert.ThrowsAsync<AzureDevOpsHttpException>(() => tools.UpdatePageById(Element("10"), "novo", wikiIdentifier: "App.wiki", etag: "\"old\""));

        Assert.Equal(HttpStatusCode.PreconditionFailed, ex.StatusCode);
        Assert.Contains("nada foi sobrescrito", ex.Message);
    }

    [Theory]
    [InlineData("""{"next":"https://x/_odata/v4.0/WorkItems?$skiptoken=10"}""", """{"next":"https://x/_odata/v4.0/WorkItems?$skiptoken=10"}""")]
    [InlineData("""{"u":"https://x/?continuationToken=abc"}""", """{"u":"https://x/?continuationToken=abc"}""")]
    [InlineData("""{"log":"token=s3cr3t"}""", """{"log":"token=[REDACTED]"}""")]
    [InlineData("""{"log":"access_token=s3cr3t&x=1"}""", """{"log":"access_token=[REDACTED]&x=1"}""")]
    [InlineData("password: hunter2 fim", "password: [REDACTED] fim")]
    public void Redactor_masks_secrets_without_breaking_json_or_pagination(string input, string expected) =>
        Assert.Equal(expected, SecretRedactor.Redact(input));

    private static StubHandler PullRequestHandler(string reviewers, string policies, string threads) => new()
    {
        Callback = request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/policy/evaluations"))
            {
                return Json($$$"""{"value":{{{policies}}}}""");
            }

            if (path.EndsWith("/threads"))
            {
                return Json($$$"""{"value":{{{threads}}}}""");
            }

            return Json($$$"""
                {"pullRequestId":5,"status":"active","isDraft":false,"mergeStatus":"succeeded","title":"Feature",
                 "sourceRefName":"refs/heads/feature","targetRefName":"refs/heads/main",
                 "lastMergeSourceCommit":{"commitId":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"},
                 "repository":{"id":"repo-1","name":"Api","project":{"id":"p-1","name":"App"}},
                 "reviewers":{{{reviewers}}}}
                """);
        },
    };

    private static McpConfig Configure(bool writes) => new(name => name switch
    {
        "AZDO_ORG" => "contoso",
        "AZDO_PROJECT" => "App",
        "AZDO_ENABLE_WRITES" => writes ? "true" : "false",
        _ => null,
    });

    private static AzureDevOpsClient Client(StubHandler handler, McpConfig? config = null)
    {
        config ??= Config;
        return new AzureDevOpsClient(config, new FakeTokenProvider(), new HostAllowList(config), handler) { RetryBaseDelay = TimeSpan.FromMilliseconds(1) };
    }

    private static JsonElement Element(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json"),
    };

    private static HttpResponseMessage Status(HttpStatusCode status) => new(status)
    {
        Content = new StringContent("""{"message":"erro"}""", Encoding.UTF8, "application/json"),
    };
}
