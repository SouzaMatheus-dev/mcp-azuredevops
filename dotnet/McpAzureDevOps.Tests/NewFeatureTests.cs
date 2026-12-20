using System.Net;
using System.Text;
using System.Text.Json;
using McpAzureDevOps.Services;
using McpAzureDevOps.Tools;
using Microsoft.Extensions.AI;
using Xunit;

namespace McpAzureDevOps.Tests;

public sealed class NewFeatureTests
{
    private static readonly McpConfig Config = new(name => name switch
    {
        "AZDO_ORG" => "contoso",
        "AZDO_PROJECT" => "App",
        _ => null,
    });

    [Theory]
    [InlineData("https://dev.azure.com/contoso/My%20Project/_workitems/edit/337437", "WorkItem", 337437, "My Project", null)]
    [InlineData("https://dev.azure.com/contoso/My%20Project/_git/Api.Service/pullrequest/85154?_a=files", "PullRequest", 85154, "My Project", "Api.Service")]
    [InlineData("https://contoso.visualstudio.com/App/_build/results?buildId=991&view=logs", "Build", 991, "App", null)]
    [InlineData("https://dev.azure.com/contoso/App/_wiki/wikis/App.wiki/28862/Decis%C3%A3o-de-Arquitetura", "WikiPage", 28862, "App", null)]
    [InlineData("https://dev.azure.com/contoso/App/_boards/board/t/Time/Stories?workitem=42", "WorkItem", 42, "App", null)]
    [InlineData("https://dev.azure.com/contoso/App/_apis/wit/workItems/7", "WorkItem", 7, "App", null)]
    public void Parses_browser_and_rest_urls(string url, string kind, int id, string project, string? repository)
    {
        var entity = EntityRefs.Parse(url, Config);

        Assert.Equal(kind, entity.Kind.ToString());
        Assert.Equal(id, entity.Id);
        Assert.Equal(project, entity.Project);
        Assert.Equal(repository, entity.Repository);
    }

    [Fact]
    public void Wiki_url_keeps_wiki_identifier()
    {
        var entity = EntityRefs.Parse("https://dev.azure.com/contoso/App/_wiki/wikis/App.wiki/28862/Pagina", Config);
        Assert.Equal("App.wiki", entity.Wiki);
    }

    [Theory]
    [InlineData("123", 123)]
    [InlineData("#123", 123)]
    [InlineData(" 456 ", 456)]
    public void Accepts_plain_ids(string value, int expected) =>
        Assert.Equal(expected, EntityRefs.Resolve(value, EntityKind.WorkItem, Config).Id);

    [Fact]
    public void Rejects_url_from_another_organization()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            EntityRefs.Resolve("https://dev.azure.com/fabrikam/App/_workitems/edit/1", EntityKind.WorkItem, Config));
        Assert.Contains("fabrikam", ex.Message);
    }

    [Fact]
    public void Rejects_url_of_the_wrong_kind()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            EntityRefs.Resolve("https://dev.azure.com/contoso/App/_git/Repo/pullrequest/5", EntityKind.WorkItem, Config));
        Assert.Contains("pull request", ex.Message);
    }

    [Fact]
    public async Task Tool_binding_accepts_number_and_url_for_the_same_id_parameter()
    {
        var handler = new StubHandler { Response = """{"id":1}""" };
        var tools = new WitTools(Client(handler), new MutationGuard(Config));
        var function = AIFunctionFactory.Create(typeof(WitTools).GetMethod(nameof(WitTools.GetWorkItem))!, tools);

        await function.InvokeAsync(new AIFunctionArguments { ["id"] = JsonDocument.Parse("337437").RootElement });
        await function.InvokeAsync(new AIFunctionArguments { ["id"] = JsonDocument.Parse("\"https://dev.azure.com/contoso/Other/_workitems/edit/12\"").RootElement });

        Assert.EndsWith("_apis/wit/workitems/337437", handler.Requests[0].Url.Split('?')[0]);
        Assert.EndsWith("/Other/_apis/wit/workitems/12", handler.Requests[1].Url.Split('?')[0]);
    }

    [Fact]
    public async Task Wiki_update_reads_etag_and_sends_if_match()
    {
        var requests = new List<HttpRequestMessage>();
        var handler = new StubHandler
        {
            Callback = request =>
            {
                requests.Add(request);
                var response = Json("""{"id":10,"path":"/Pagina"}""");
                if (request.Method == HttpMethod.Get)
                {
                    response.Headers.TryAddWithoutValidation("ETag", "\"abc123\"");
                }

                return response;
            },
        };
        var tools = new WikiTools(Client(handler), new MutationGuard(Config));

        await tools.CreateOrUpdatePage("App.wiki", "/Pagina", "conteudo", comment: "revisao");

        Assert.Equal(HttpMethod.Get, requests[0].Method);
        Assert.Equal(HttpMethod.Put, requests[1].Method);
        Assert.Equal("\"abc123\"", requests[1].Headers.GetValues("If-Match").Single());
        Assert.Contains("comment=revisao", requests[1].RequestUri!.Query);
    }

    [Fact]
    public async Task Wiki_create_skips_if_match_when_page_does_not_exist()
    {
        var requests = new List<HttpRequestMessage>();
        var handler = new StubHandler
        {
            Callback = request =>
            {
                requests.Add(request);
                return request.Method == HttpMethod.Get
                    ? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"message":"not found"}""") }
                    : Json("""{"id":11}""");
            },
        };
        var tools = new WikiTools(Client(handler), new MutationGuard(Config));

        await tools.CreateOrUpdatePage("App.wiki", "/Nova", "conteudo");

        Assert.Equal(HttpMethod.Put, requests[1].Method);
        Assert.False(requests[1].Headers.Contains("If-Match"));
    }

    [Fact]
    public async Task Wiki_update_by_id_patches_page_with_etag_from_url()
    {
        var requests = new List<HttpRequestMessage>();
        var handler = new StubHandler
        {
            Callback = request =>
            {
                requests.Add(request);
                var response = Json("""{"id":28862}""");
                response.Headers.TryAddWithoutValidation("ETag", "\"v7\"");
                return response;
            },
        };
        var tools = new WikiTools(Client(handler), new MutationGuard(Config));
        var url = JsonSerializer.SerializeToElement("https://dev.azure.com/contoso/App/_wiki/wikis/App.wiki/28862/Pagina");

        await tools.UpdatePageById(url, "novo conteudo", comment: "ajuste");

        Assert.Equal(HttpMethod.Patch, requests[1].Method);
        Assert.Contains("/App/_apis/wiki/wikis/App.wiki/pages/28862", requests[1].RequestUri!.AbsolutePath);
        Assert.Equal("\"v7\"", requests[1].Headers.GetValues("If-Match").Single());
    }

    [Fact]
    public void Unified_diff_matches_git_format()
    {
        var oldLines = new[] { "a", "b", "c", "d", "e", "f", "g", "h" };
        var newLines = new[] { "a", "b", "c", "D", "e", "f", "g", "h", "i" };

        var diff = UnifiedDiff.Create(oldLines, newLines, contextLines: 1);

        Assert.Equal("@@ -3,3 +3,3 @@\n c\n-d\n+D\n e\n@@ -8,1 +8,2 @@\n h\n+i\n", diff.Text);
        Assert.Equal(2, diff.Additions);
        Assert.Equal(1, diff.Deletions);
    }

    [Fact]
    public void Unified_diff_handles_new_file()
    {
        var diff = UnifiedDiff.Create([], ["x", "y"]);
        Assert.Equal("@@ -0,0 +1,2 @@\n+x\n+y\n", diff.Text);
    }

    [Fact]
    public async Task Pull_request_diff_resolves_repository_and_returns_patch()
    {
        var handler = new StubHandler
        {
            Callback = request =>
            {
                var url = Uri.UnescapeDataString(request.RequestUri!.ToString());
                if (url.Contains("/_apis/git/pullrequests/85154"))
                {
                    return Json("""{"repository":{"id":"repo-guid","project":{"name":"App"}}}""");
                }

                if (url.Contains("/iterations/2/changes"))
                {
                    return Json("""{"changeEntries":[{"changeType":"edit","item":{"path":"/src/Service.cs"}},{"changeType":"add","item":{"path":"/src/New.cs"}}]}""");
                }

                if (url.Contains("/iterations"))
                {
                    return Json("""{"count":2,"value":[{"id":1},{"id":2,"sourceRefCommit":{"commitId":"source000000"},"commonRefCommit":{"commitId":"base00000000"}}]}""");
                }

                if (url.Contains("/items"))
                {
                    var content = url.Contains("path=/src/Service.cs") && url.Contains("base00000000") ? "linha1\nvelha\nlinha3\n" : "linha1\nnova\nlinha3\n";
                    return Json(JsonSerializer.Serialize(new { content }));
                }

                return Json("""{"title":"Ajusta servico","sourceRefName":"refs/heads/feature","targetRefName":"refs/heads/main"}""");
            },
        };
        var tools = new RepoTools(Client(handler), new MutationGuard(Config));

        var text = await tools.GetPullRequestDiff(JsonSerializer.SerializeToElement(85154));

        Assert.Contains("PR 85154: Ajusta servico", text);
        Assert.Contains("diff --git a/src/Service.cs b/src/Service.cs", text);
        Assert.Contains("-velha\n+nova", text);
        Assert.Contains("--- /dev/null\n+++ b/src/New.cs", text);
        Assert.Contains("iteração 2", text);
        Assert.Contains(handler.Requests, r => r.Url.Contains("repositories/repo-guid/pullRequests/85154/iterations"));
    }

    [Fact]
    public async Task Diagnose_failure_returns_failed_task_and_error_lines()
    {
        var handler = new StubHandler
        {
            Callback = request =>
            {
                var url = request.RequestUri!.AbsolutePath;
                if (url.EndsWith("/timeline"))
                {
                    return Json("""
                        {"records":[
                          {"id":"s","name":"Build","type":"Stage","result":"failed"},
                          {"id":"j","parentId":"s","name":"Compilar","type":"Job","result":"failed"},
                          {"id":"t","parentId":"j","name":"dotnet build","type":"Task","result":"failed","order":3,"log":{"id":9},
                           "issues":[{"type":"error","message":"Process completed with exit code 1."},{"type":"warning","message":"aviso"}]},
                          {"id":"ok","parentId":"j","name":"checkout","type":"Task","result":"succeeded","log":{"id":2}}
                        ]}
                        """);
                }

                if (url.EndsWith("/logs/9"))
                {
                    return Json("""{"count":4,"value":["2026-01-01T10:00:00.0000000Z Restaurando pacotes","2026-01-01T10:00:01.0000000Z Service.cs(10,5): error CS1061: 'Foo' não contém 'Bar'","2026-01-01T10:00:02.0000000Z Build FAILED.","    0 Warning(s)"]}""");
                }

                return Json("""{"id":991,"buildNumber":"20260101.1","status":"completed","result":"failed","definition":{"name":"ci"},"sourceBranch":"refs/pull/5/merge"}""");
            },
        };
        var tools = new PipelinesTools(Client(handler), new MutationGuard(Config));

        var json = await tools.DiagnoseFailure(JsonSerializer.SerializeToElement("https://dev.azure.com/contoso/App/_build/results?buildId=991"));

        using var doc = JsonDocument.Parse(json);
        var step = doc.RootElement.GetProperty("failedSteps").EnumerateArray().Single();
        Assert.Equal("dotnet build", step.GetProperty("name").GetString());
        Assert.Equal("Build > Compilar", step.GetProperty("location").GetString());
        Assert.Single(step.GetProperty("issues").EnumerateArray());
        var errors = step.GetProperty("errorLines").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Contains(errors, e => e!.StartsWith("Service.cs(10,5): error CS1061"));
        Assert.DoesNotContain(errors, e => e!.Contains("Restaurando"));
        Assert.DoesNotContain(handler.Requests, r => r.Url.Contains("/logs/2"));
    }

    [Fact]
    public async Task Child_tasks_batch_inherits_paths_and_links_parent()
    {
        string? batchBody = null;
        var handler = new StubHandler
        {
            Callback = request =>
            {
                var url = request.RequestUri!.AbsolutePath;
                if (url.EndsWith("/_apis/wit/$batch"))
                {
                    batchBody = request.Content!.ReadAsStringAsync().Result;
                    return Json("""{"count":2,"value":[{"code":200,"body":"{\"id\":501}"},{"code":400,"body":"{\"value\":{\"Message\":\"campo invalido\"}}"}]}""");
                }

                if (url.Contains("/fields/"))
                {
                    return Json("""{"allowedValues":["Development","Testing","Documentation"]}""");
                }

                return Json("""{"id":100,"fields":{"System.AreaPath":"App\\Time A","System.IterationPath":"App\\Sprint 9","System.TeamProject":"App"}}""");
            },
        };
        var tools = new WitTools(Client(handler), new MutationGuard(Config));

        var json = await tools.CreateChildTasksBatch(
            JsonSerializer.SerializeToElement("https://dev.azure.com/contoso/App/_workitems/edit/100"),
            """[{"title":"Codar","activity":"development","remainingWork":6},{"title":"Testar","activity":"Testing"}]""");

        Assert.NotNull(batchBody);
        Assert.Contains("App\\\\Time A", batchBody);
        Assert.Contains("App\\\\Sprint 9", batchBody);
        Assert.Contains("\"Development\"", batchBody);
        Assert.Contains("System.LinkTypes.Hierarchy-Reverse", batchBody);
        Assert.Contains("\"value\":\"-1\"", batchBody);
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(501, doc.RootElement.GetProperty("created")[0].GetProperty("id").GetInt32());
        Assert.Equal("campo invalido", doc.RootElement.GetProperty("failed")[0].GetProperty("message").GetString());
    }

    [Fact]
    public async Task Child_tasks_batch_rejects_unknown_activity_before_creating()
    {
        var handler = new StubHandler
        {
            Callback = request => request.RequestUri!.AbsolutePath.Contains("/fields/")
                ? Json("""{"allowedValues":["Development","Testing"]}""")
                : Json("""{"id":100,"fields":{"System.TeamProject":"App"}}"""),
        };
        var tools = new WitTools(Client(handler), new MutationGuard(Config));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            tools.CreateChildTasksBatch(JsonSerializer.SerializeToElement(100), """[{"title":"X","activity":"Inventada"}]"""));

        Assert.Contains("Development, Testing", ex.Message);
        Assert.DoesNotContain(handler.Requests, r => r.Url.Contains("$batch"));
    }

    [Fact]
    public void Log_error_extraction_ignores_success_summaries()
    {
        var lines = new[]
        {
            "Build succeeded.",
            "    0 Error(s)",
            "  Failed MyTests.CalculaTotal [12 ms]",
            "  Error Message:",
            "   Assert.Equal() Failure: Expected 10, Actual 9",
            "Passed!  - Failed:     0, Passed:    10",
        };

        var errors = BuildLogErrors.Extract(lines, maxLines: 10, contextLines: 2);

        Assert.Equal(["  Failed MyTests.CalculaTotal [12 ms]", "  Error Message:", "   Assert.Equal() Failure: Expected 10, Actual 9"], errors);
    }

    private static AzureDevOpsClient Client(StubHandler handler) =>
        new(Config, new FakeTokenProvider(), new HostAllowList(Config), handler);

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json"),
    };
}
