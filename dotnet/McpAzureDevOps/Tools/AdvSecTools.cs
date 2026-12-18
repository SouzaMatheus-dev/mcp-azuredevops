using System.ComponentModel;
using McpAzureDevOps.Services;
using ModelContextProtocol.Server;

namespace McpAzureDevOps.Tools;

[McpServerToolType]
public sealed class AdvSecTools
{
    private readonly AzureDevOpsClient _client;

    public AdvSecTools(AzureDevOpsClient client) => _client = client;

    [McpServerTool(Name = "advsec_get_alerts"), Description("Lista alertas de Advanced Security de um repositório.")]
    public Task<string> GetAlerts(
        string project,
        string repository,
        string? alertType = null,
        string? states = null,
        string? severities = null,
        string? ruleId = null,
        string? ruleName = null,
        string? toolName = null,
        string? @ref = null,
        bool? onlyDefaultBranch = true,
        string? confidenceLevels = "high,other",
        string? validity = null,
        int? top = 100,
        string? orderBy = "severity",
        string? continuationToken = null) =>
        _client.GetAsync(
            $"{Uri.EscapeDataString(project)}/_apis/alert/alerts",
            QueryParams.Of(
                ("repository", repository),
                ("criteria.alertType", alertType),
                ("criteria.states", states),
                ("criteria.severities", severities),
                ("criteria.ruleId", ruleId),
                ("criteria.ruleName", ruleName),
                ("criteria.toolName", toolName),
                ("criteria.ref", @ref),
                ("criteria.onlyDefaultBranch", onlyDefaultBranch),
                ("criteria.confidenceLevels", confidenceLevels),
                ("criteria.validity", validity),
                ("$top", top),
                ("orderBy", orderBy),
                ("continuationToken", continuationToken)),
            apiVersion: "7.2-preview.1",
            hostKind: "advsec");

    [McpServerTool(Name = "advsec_get_alert_details"), Description("Obtém detalhes de um alerta de Advanced Security.")]
    public Task<string> GetAlertDetails(
        string project,
        string repository,
        int alertId,
        string? @ref = null) =>
        _client.GetAsync(
            $"{Uri.EscapeDataString(project)}/_apis/alert/alerts/{alertId}",
            QueryParams.Of(("repository", repository), ("ref", @ref)),
            apiVersion: "7.2-preview.1",
            hostKind: "advsec");
}
