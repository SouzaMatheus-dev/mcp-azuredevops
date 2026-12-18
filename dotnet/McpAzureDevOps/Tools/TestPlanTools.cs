using System.ComponentModel;
using McpAzureDevOps.Services;
using ModelContextProtocol.Server;

namespace McpAzureDevOps.Tools;

[McpServerToolType]
public sealed class TestPlanTools
{
    private readonly AzureDevOpsClient _client;
    private readonly MutationGuard _writes;

    public TestPlanTools(AzureDevOpsClient client, MutationGuard writes)
    {
        _client = client;
        _writes = writes;
    }

    [McpServerTool(Name = "testplan_list_test_plans"), Description("Lista test plans de um projeto.")]
    public Task<string> ListTestPlans(string project, string? continuationToken = null, bool? filterActivePlans = null, bool? includePlanDetails = null) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/testplan/plans", QueryParams.Of(
            ("continuationToken", continuationToken),
            ("filterActivePlans", filterActivePlans),
            ("includePlanDetails", includePlanDetails)), apiVersion: "7.1");

    [McpServerTool(Name = "testplan_list_test_suites"), Description("Lista test suites de um test plan.")]
    public Task<string> ListTestSuites(string project, int planId, string? continuationToken = null) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/testplan/Plans/{planId}/suites", QueryParams.Of(("continuationToken", continuationToken)), apiVersion: "7.1");

    [McpServerTool(Name = "testplan_list_test_cases"), Description("Lista test cases de uma suite.")]
    public Task<string> ListTestCases(string project, int planid, int suiteid) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/testplan/Plans/{planid}/Suites/{suiteid}/TestCase", apiVersion: "7.1");

    [McpServerTool(Name = "testplan_show_test_results_from_build_id"), Description("Lista resultados de teste de um build.")]
    public Task<string> ShowTestResultsFromBuildId(string project, int buildid) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/test/runs", QueryParams.Of(("buildId", buildid)));

    [McpServerTool(Name = "testplan_create_test_plan"), Description("Cria um test plan. Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> CreateTestPlan(
        string project,
        string name,
        string iteration,
        bool confirm = false,
        string? areaPath = null,
        string? description = null,
        string? startDate = null,
        string? endDate = null)
    {
        _writes.EnsureAllowed("testplan_create_test_plan", confirm);
        return _client.PostAsync($"{Uri.EscapeDataString(project)}/_apis/testplan/plans", new
        {
            name,
            iteration,
            areaPath,
            description,
            startDate,
            endDate,
        }, apiVersion: "7.1");
    }

    [McpServerTool(Name = "testplan_create_test_suite"), Description("Cria uma test suite. Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> CreateTestSuite(string project, int planId, int parentSuiteId, string name, bool confirm = false)
    {
        _writes.EnsureAllowed("testplan_create_test_suite", confirm);
        return _client.PostAsync($"{Uri.EscapeDataString(project)}/_apis/testplan/Plans/{planId}/suites", new
        {
            suiteType = "staticTestSuite",
            name,
            parentSuite = new { id = parentSuiteId },
        }, apiVersion: "7.1");
    }

    [McpServerTool(Name = "testplan_add_test_cases_to_suite"), Description("Adiciona test cases a uma suite. Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> AddTestCasesToSuite(string project, int planId, int suiteId, string testCaseIds, bool confirm = false)
    {
        _writes.EnsureAllowed("testplan_add_test_cases_to_suite", confirm);
        return _client.PostAsync(
            $"{Uri.EscapeDataString(project)}/_apis/testplan/Plans/{planId}/Suites/{suiteId}/TestCase",
            testCaseIds.Split(',', StringSplitOptions.TrimEntries).Select(id => new { workItem = new { id } }),
            apiVersion: "7.1");
    }

    [McpServerTool(Name = "testplan_create_test_case"), Description("Cria um work item do tipo Test Case. Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> CreateTestCase(
        string project,
        string title,
        bool confirm = false,
        string? areaPath = null,
        string? iterationPath = null,
        int? priority = null,
        string? steps = null)
    {
        _writes.EnsureAllowed("testplan_create_test_case", confirm);
        var ops = new List<object>
        {
            new { op = "add", path = "/fields/System.Title", value = title },
        };
        if (!string.IsNullOrWhiteSpace(areaPath)) ops.Add(new { op = "add", path = "/fields/System.AreaPath", value = (object)areaPath });
        if (!string.IsNullOrWhiteSpace(iterationPath)) ops.Add(new { op = "add", path = "/fields/System.IterationPath", value = (object)iterationPath });
        if (priority is not null) ops.Add(new { op = "add", path = "/fields/Microsoft.VSTS.Common.Priority", value = (object)priority });
        if (!string.IsNullOrWhiteSpace(steps)) ops.Add(new { op = "add", path = "/fields/Microsoft.VSTS.TCM.Steps", value = (object)steps });
        return _client.PostAsync(
            $"{Uri.EscapeDataString(project)}/_apis/wit/workitems/$Test%20Case",
            ops,
            contentType: "application/json-patch+json");
    }

    [McpServerTool(Name = "testplan_update_test_case_steps"), Description("Atualiza os passos de um test case. Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> UpdateTestCaseSteps(int id, string steps, bool confirm = false, string? project = null)
    {
        _writes.EnsureAllowed("testplan_update_test_case_steps", confirm);
        var prefix = string.IsNullOrWhiteSpace(project) ? string.Empty : Uri.EscapeDataString(project) + "/";
        return _client.PatchAsync(
            $"{prefix}_apis/wit/workitems/{id}",
            new[] { new { op = "add", path = "/fields/Microsoft.VSTS.TCM.Steps", value = steps } },
            contentType: "application/json-patch+json");
    }
}
