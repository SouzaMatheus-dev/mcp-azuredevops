using System.Net;
using System.Text;
using System.Text.Json;
using McpAzureDevOps.Services;
using McpAzureDevOps.Tools;
using Xunit;

namespace McpAzureDevOps.Tests;

public sealed class SprintReportTests
{
    private static readonly McpConfig Config = new(name => name switch
    {
        "AZDO_ORG" => "contoso",
        "AZDO_PROJECT" => "App",
        _ => null,
    });

    private const string Ana = "aaaaaaaa-0000-0000-0000-000000000001";
    private const string Bia = "bbbbbbbb-0000-0000-0000-000000000002";

    [Fact]
    public async Task Report_combines_capacity_scope_burndown_and_attention_items()
    {
        var handler = SprintHandler(analyticsAvailable: true);
        using var doc = JsonDocument.Parse(await Tools(handler).SprintReport(team: "Time A"));
        var root = doc.RootElement;

        Assert.Equal("success", root.GetProperty("status").GetString());
        Assert.Contains(handler.Requests, r => r.Url.Contains("$timeframe=current"));

        var calendar = root.GetProperty("sprint").GetProperty("calendar");
        Assert.Equal(10, calendar.GetProperty("workingDays").GetInt32());
        Assert.Equal(5, calendar.GetProperty("remainingDays").GetInt32());

        var summary = root.GetProperty("summary");
        var requirements = summary.GetProperty("requirements");
        Assert.Equal(3, requirements.GetProperty("total").GetInt32());
        Assert.Equal(1, requirements.GetProperty("done").GetInt32());
        Assert.Equal(33.3, requirements.GetProperty("completionPercent").GetDouble());
        Assert.Equal(3, requirements.GetProperty("planned").GetInt32());
        Assert.Equal(1, requirements.GetProperty("plannedDone").GetInt32());
        Assert.Equal(33.3, requirements.GetProperty("plannedCompletionPercent").GetDouble());
        Assert.Equal(1, requirements.GetProperty("addedAfterStart").GetInt32());
        Assert.Equal(8, requirements.GetProperty("effortTotal").GetDouble());
        Assert.Equal(3, summary.GetProperty("tasks").GetProperty("total").GetInt32());
        Assert.Equal(36, summary.GetProperty("remainingWorkHours").GetDouble());
        Assert.Equal(44, summary.GetProperty("remainingCapacityHours").GetDouble());
        Assert.False(summary.GetProperty("overcommitted").GetBoolean());

        var ana = root.GetProperty("people").EnumerateArray().Single(p => p.GetProperty("name").GetString() == "Ana");
        Assert.Equal(24, ana.GetProperty("remainingCapacityHours").GetDouble());
        Assert.Equal(1, ana.GetProperty("daysOff").GetInt32());
        Assert.True(ana.GetProperty("overloaded").GetBoolean());

        var testing = root.GetProperty("activities").EnumerateArray().Single(a => a.GetProperty("activity").GetString() == "Testing");
        Assert.Equal(6, testing.GetProperty("remainingWorkHours").GetDouble());
        Assert.Equal(20, testing.GetProperty("remainingCapacityHours").GetDouble());

        var scope = root.GetProperty("scopeChange");
        Assert.Equal(21, scope.GetProperty("added")[0].GetProperty("id").GetInt32());
        Assert.Equal(99, scope.GetProperty("removed")[0].GetProperty("id").GetInt32());
        Assert.Equal("App\\Sprint 13", scope.GetProperty("removed")[0].GetProperty("movedTo").GetString());

        var burndown = root.GetProperty("burndown");
        Assert.Equal(2, burndown.GetArrayLength());
        Assert.Equal("2026-12-07", burndown[0].GetProperty("date").GetString());
        Assert.Equal(40, burndown[0].GetProperty("remainingWorkHours").GetDouble());

        var attention = root.GetProperty("attention");
        Assert.Equal([12], Ids(attention.GetProperty("blocked")));
        Assert.Equal([12], Ids(attention.GetProperty("stale")));
        Assert.Equal([21], Ids(attention.GetProperty("unassigned")));
        Assert.Equal([21], Ids(attention.GetProperty("notStartedRequirements")));

        var cycle = root.GetProperty("cycleTime");
        Assert.Equal(3, cycle.GetProperty("averageDays").GetDouble());
    }

    [Fact]
    public async Task Report_is_partial_without_analytics_but_keeps_other_sections()
    {
        var handler = SprintHandler(analyticsAvailable: false);
        using var doc = JsonDocument.Parse(await Tools(handler).SprintReport(team: "Time A", iteration: "Sprint 12"));
        var root = doc.RootElement;

        Assert.Equal("partial", root.GetProperty("status").GetString());
        Assert.False(root.TryGetProperty("burndown", out _));
        Assert.False(root.GetProperty("summary").GetProperty("requirements").TryGetProperty("planned", out _));
        Assert.Equal(36, root.GetProperty("summary").GetProperty("remainingWorkHours").GetDouble());
        Assert.Contains(root.GetProperty("warnings").EnumerateArray(), w => w.GetString()!.StartsWith("analytics:"));
        Assert.DoesNotContain(handler.Requests, r => r.Url.Contains("$timeframe"));
    }

    [Fact]
    public async Task Unknown_sprint_lists_available_ones()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Tools(SprintHandler(true)).SprintReport(team: "Time A", iteration: "Sprint 99"));
        Assert.Contains("Sprint 12", ex.Message);
    }

    private static SprintReportTools Tools(StubHandler handler)
    {
        var client = new AzureDevOpsClient(Config, new FakeTokenProvider(), new HostAllowList(Config), handler);
        return new SprintReportTools(client, new WitTools(client, new MutationGuard(Config)))
        {
            Today = () => new DateTime(2026, 12, 14),
        };
    }

    private static int[] Ids(JsonElement list) => list.EnumerateArray().Select(i => i.GetProperty("id").GetInt32()).ToArray();

    private static StubHandler SprintHandler(bool analyticsAvailable) => new()
    {
        Callback = request =>
        {
            var uri = request.RequestUri!;
            var path = Uri.UnescapeDataString(uri.AbsolutePath);
            var query = Uri.UnescapeDataString(uri.Query);
            if (uri.Host.StartsWith("analytics."))
            {
                if (!analyticsAvailable)
                {
                    return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"message":"Analytics desabilitado"}""") };
                }

                return query.Contains("groupby((WorkItemId)")
                    ? Json("""
                        {"value":[
                          {"WorkItemId":10,"FirstDay":"2026-12-07T00:00:00-03:00","LastDay":"2026-12-14T00:00:00-03:00"},
                          {"WorkItemId":11,"FirstDay":"2026-12-07T00:00:00-03:00","LastDay":"2026-12-14T00:00:00-03:00"},
                          {"WorkItemId":12,"FirstDay":"2026-12-07T00:00:00-03:00","LastDay":"2026-12-14T00:00:00-03:00"},
                          {"WorkItemId":13,"FirstDay":"2026-12-07T00:00:00-03:00","LastDay":"2026-12-14T00:00:00-03:00"},
                          {"WorkItemId":20,"FirstDay":"2026-12-07T00:00:00-03:00","LastDay":"2026-12-14T00:00:00-03:00"},
                          {"WorkItemId":21,"FirstDay":"2026-12-10T00:00:00-03:00","LastDay":"2026-12-14T00:00:00-03:00"},
                          {"WorkItemId":99,"FirstDay":"2026-12-07T00:00:00-03:00","LastDay":"2026-12-09T00:00:00-03:00"}]}
                        """)
                    : Json("""
                        {"value":[
                          {"DateValue":"2026-12-07T00:00:00-03:00","StateCategory":"Proposed","Count":6,"RemainingWork":40,"StoryPoints":8},
                          {"DateValue":"2026-12-14T00:00:00-03:00","StateCategory":"InProgress","Count":4,"RemainingWork":36,"StoryPoints":5},
                          {"DateValue":"2026-12-14T00:00:00-03:00","StateCategory":"Completed","Count":2,"RemainingWork":0,"StoryPoints":3}]}
                        """);
            }

            if (path.EndsWith("/teamsettings/iterations"))
            {
                return Json("""{"value":[{"id":"it-12","name":"Sprint 12","path":"App\\Sprint 12","attributes":{"startDate":"2026-12-07T00:00:00Z","finishDate":"2026-12-18T00:00:00Z","timeFrame":"current"}}]}""");
            }

            if (path.EndsWith("/teamsettings"))
            {
                return Json("""{"workingDays":["monday","tuesday","wednesday","thursday","friday"]}""");
            }

            if (path.EndsWith("/teamdaysoff"))
            {
                return Json("""{"daysOff":[]}""");
            }

            if (path.EndsWith("/capacities"))
            {
                return Json($$$"""
                    {"teamMembers":[
                      {"teamMember":{"id":"{{{Ana}}}","displayName":"Ana"},"activities":[{"name":"Development","capacityPerDay":6}],"daysOff":[{"start":"2026-12-17T00:00:00Z","end":"2026-12-17T00:00:00Z"}]},
                      {"teamMember":{"id":"{{{Bia}}}","displayName":"Bia"},"activities":[{"name":"Testing","capacityPerDay":4}],"daysOff":[]}]}
                    """);
            }

            if (path.EndsWith("/backlogconfiguration"))
            {
                return Json("""{"requirementBacklog":{"workItemTypes":[{"name":"User Story"},{"name":"Bug"}]},"taskBacklog":{"workItemTypes":[{"name":"Task"}]}}""");
            }

            if (path.EndsWith("/states"))
            {
                return Json("""{"value":[{"name":"New","category":"Proposed"},{"name":"Active","category":"InProgress"},{"name":"Closed","category":"Completed"},{"name":"Removed","category":"Removed"}]}""");
            }

            if (path.EndsWith("/iterations/it-12/workitems"))
            {
                return Json("""
                    {"workItemRelations":[
                      {"rel":null,"source":null,"target":{"id":10}},
                      {"rel":"System.LinkTypes.Hierarchy-Forward","source":{"id":10},"target":{"id":11}},
                      {"rel":"System.LinkTypes.Hierarchy-Forward","source":{"id":10},"target":{"id":12}},
                      {"rel":"System.LinkTypes.Hierarchy-Forward","source":{"id":10},"target":{"id":13}},
                      {"rel":null,"source":null,"target":{"id":20}},
                      {"rel":null,"source":null,"target":{"id":21}}]}
                    """);
            }

            if (path.EndsWith("/workitemsbatch"))
            {
                var body = request.Content!.ReadAsStringAsync().Result;
                if (body.Contains("99"))
                {
                    return Json("""{"value":[{"id":99,"fields":{"System.Title":"Movido","System.WorkItemType":"User Story","System.State":"New","System.IterationPath":"App\\Sprint 13"}}]}""");
                }

                return Json($$$"""
                    {"value":[
                      {"id":10,"fields":{"System.WorkItemType":"User Story","System.Title":"Login","System.State":"Active","System.AssignedTo":{"id":"{{{Ana}}}","displayName":"Ana"},"Microsoft.VSTS.Scheduling.StoryPoints":5,"Microsoft.VSTS.Common.StateChangeDate":"2026-12-13T12:00:00Z"}},
                      {"id":11,"fields":{"System.WorkItemType":"Task","System.Title":"API","System.State":"Closed","System.AssignedTo":{"id":"{{{Ana}}}","displayName":"Ana"},"Microsoft.VSTS.Common.Activity":"Development","Microsoft.VSTS.Scheduling.RemainingWork":0,"Microsoft.VSTS.Scheduling.CompletedWork":8}},
                      {"id":12,"fields":{"System.WorkItemType":"Task","System.Title":"Testes","System.State":"Active","System.AssignedTo":{"id":"{{{Bia}}}","displayName":"Bia"},"Microsoft.VSTS.Common.Activity":"Testing","Microsoft.VSTS.Scheduling.RemainingWork":6,"System.Tags":"Blocked; UI","Microsoft.VSTS.Common.StateChangeDate":"2026-12-09T10:00:00Z"}},
                      {"id":13,"fields":{"System.WorkItemType":"Task","System.Title":"Doc","System.State":"New","System.AssignedTo":{"id":"{{{Ana}}}","displayName":"Ana"},"Microsoft.VSTS.Common.Activity":"Development","Microsoft.VSTS.Scheduling.RemainingWork":30}},
                      {"id":20,"fields":{"System.WorkItemType":"User Story","System.Title":"Relatório","System.State":"Closed","System.AssignedTo":{"id":"{{{Ana}}}","displayName":"Ana"},"Microsoft.VSTS.Scheduling.StoryPoints":3,"Microsoft.VSTS.Common.ActivatedDate":"2026-12-08T12:00:00Z","Microsoft.VSTS.Common.ClosedDate":"2026-12-11T12:00:00Z"}},
                      {"id":21,"fields":{"System.WorkItemType":"Bug","System.Title":"Erro X","System.State":"New"}}]}
                    """);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent($$"""{"message":"rota não simulada: {{path}}"}""") };
        },
    };

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json"),
    };
}
