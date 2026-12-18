using System.ComponentModel;
using McpAzureDevOps.Services;
using ModelContextProtocol.Server;

namespace McpAzureDevOps.Tools;

[McpServerToolType]
public sealed class PipelinesTools
{
    private readonly AzureDevOpsClient _client;
    private readonly MutationGuard _writes;

    public PipelinesTools(AzureDevOpsClient client, MutationGuard writes)
    {
        _client = client;
        _writes = writes;
    }

    [McpServerTool(Name = "pipelines_get_builds"), Description("Lista builds de um projeto com filtros opcionais.")]
    public Task<string> GetBuilds(
        string project,
        string? branchName = null,
        string? buildIds = null,
        string? buildNumber = null,
        string? continuationToken = null,
        string? definitions = null,
        string? deletedFilter = null,
        int? maxBuildsPerDefinition = null,
        string? maxTime = null,
        string? minTime = null,
        string? properties = null,
        string? queryOrder = null,
        string? queues = null,
        string? reasonFilter = null,
        string? repositoryId = null,
        string? repositoryType = null,
        string? requestedFor = null,
        string? resultFilter = null,
        string? statusFilter = null,
        string? tagFilters = null,
        int? top = null) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/build/builds", QueryParams.Of(
            ("branchName", branchName),
            ("buildIds", buildIds),
            ("buildNumber", buildNumber),
            ("continuationToken", continuationToken),
            ("definitions", definitions),
            ("deletedFilter", deletedFilter),
            ("maxBuildsPerDefinition", maxBuildsPerDefinition),
            ("maxTime", maxTime),
            ("minTime", minTime),
            ("properties", properties),
            ("queryOrder", queryOrder),
            ("queues", queues),
            ("reasonFilter", reasonFilter),
            ("repositoryId", repositoryId),
            ("repositoryType", repositoryType),
            ("requestedFor", requestedFor),
            ("resultFilter", resultFilter),
            ("statusFilter", statusFilter),
            ("tagFilters", tagFilters),
            ("$top", top)));

    [McpServerTool(Name = "pipelines_get_build_status"), Description("Obtém o status de um build.")]
    public Task<string> GetBuildStatus(string project, int buildId) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/build/builds/{buildId}");

    [McpServerTool(Name = "pipelines_get_build_log"), Description("Lista logs de um build.")]
    public Task<string> GetBuildLog(string project, int buildId) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/build/builds/{buildId}/logs");

    [McpServerTool(Name = "pipelines_get_build_log_by_id"), Description("Obtém um log de build pelo ID.")]
    public Task<string> GetBuildLogById(string project, int buildId, int logId, int? startLine = null, int? endLine = null) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/build/builds/{buildId}/logs/{logId}", QueryParams.Of(
            ("startLine", startLine),
            ("endLine", endLine)));

    [McpServerTool(Name = "pipelines_get_build_changes"), Description("Lista commits/changes associados a um build.")]
    public Task<string> GetBuildChanges(string project, int buildId, string? continuationToken = null, bool? includeSourceChange = null, int? top = null) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/build/builds/{buildId}/changes", QueryParams.Of(
            ("continuationToken", continuationToken),
            ("includeSourceChange", includeSourceChange),
            ("$top", top)));

    [McpServerTool(Name = "pipelines_get_build_definitions"), Description("Lista definições de build/pipeline de um projeto.")]
    public Task<string> GetBuildDefinitions(
        string project,
        string? builtAfter = null,
        string? continuationToken = null,
        string? definitionIds = null,
        bool? includeAllProperties = null,
        bool? includeLatestBuilds = null,
        string? minMetricsTime = null,
        string? name = null,
        string? notBuiltAfter = null,
        string? path = null,
        int? processType = null,
        string? queryOrder = null,
        string? repositoryId = null,
        string? repositoryType = null,
        string? taskIdFilter = null,
        int? top = null,
        string? yamlFilename = null) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/build/definitions", QueryParams.Of(
            ("builtAfter", builtAfter),
            ("continuationToken", continuationToken),
            ("definitionIds", definitionIds),
            ("includeAllProperties", includeAllProperties),
            ("includeLatestBuilds", includeLatestBuilds),
            ("minMetricsTime", minMetricsTime),
            ("name", name),
            ("notBuiltAfter", notBuiltAfter),
            ("path", path),
            ("processType", processType),
            ("queryOrder", queryOrder),
            ("repositoryId", repositoryId),
            ("repositoryType", repositoryType),
            ("taskIdFilter", taskIdFilter),
            ("$top", top),
            ("yamlFilename", yamlFilename)));

    [McpServerTool(Name = "pipelines_get_build_definition_revisions"), Description("Lista revisões de uma definição de build.")]
    public Task<string> GetBuildDefinitionRevisions(string project, int definitionId) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/build/definitions/{definitionId}/revisions");

    [McpServerTool(Name = "pipelines_get_run"), Description("Obtém uma execução de pipeline.")]
    public Task<string> GetRun(string project, int pipelineId, int runId) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/pipelines/{pipelineId}/runs/{runId}", apiVersion: "7.1");

    [McpServerTool(Name = "pipelines_list_runs"), Description("Lista execuções recentes de um pipeline.")]
    public Task<string> ListRuns(string project, int pipelineId) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/pipelines/{pipelineId}/runs", apiVersion: "7.1");

    [McpServerTool(Name = "pipelines_list_artifacts"), Description("Lista artefatos de um build.")]
    public Task<string> ListArtifacts(string project, int buildId) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/build/builds/{buildId}/artifacts");

    [McpServerTool(Name = "pipelines_download_artifact"), Description("Obtém metadados/URL de download de um artefato de build.")]
    public Task<string> DownloadArtifact(string project, int buildId, string artifactName) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/build/builds/{buildId}/artifacts", QueryParams.Of(
            ("artifactName", artifactName),
            ("$format", "json")));

    [McpServerTool(Name = "pipelines_create_pipeline"), Description("Cria uma pipeline YAML. Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> CreatePipeline(
        string project,
        string name,
        string yamlPath,
        string repositoryType,
        string repositoryName,
        bool confirm = false,
        string? folder = null,
        string? repositoryConnectionId = null,
        string? repositoryId = null)
    {
        _writes.EnsureAllowed("pipelines_create_pipeline", confirm);
        var body = new
        {
            name,
            folder = folder ?? "\\",
            configuration = new
            {
                type = "yaml",
                path = yamlPath,
                repository = new
                {
                    type = repositoryType,
                    name = repositoryName,
                    id = repositoryId,
                    connection = repositoryConnectionId is null ? null : new { id = repositoryConnectionId },
                },
            },
        };
        return _client.PostAsync($"{Uri.EscapeDataString(project)}/_apis/pipelines", body, apiVersion: "7.1");
    }

    [McpServerTool(Name = "pipelines_run_pipeline"), Description("Dispara uma execução de pipeline. Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> RunPipeline(
        string project,
        int pipelineId,
        bool confirm = false,
        int? pipelineVersion = null,
        bool? previewRun = null,
        string? resources = null,
        string? stagesToSkip = null,
        string? templateParameters = null,
        string? variables = null,
        string? yamlOverride = null)
    {
        _writes.EnsureAllowed("pipelines_run_pipeline", confirm);
        var body = new Dictionary<string, object?>
        {
            ["previewRun"] = previewRun,
            ["resources"] = JsonUtil.ParseBody(resources),
            ["stagesToSkip"] = string.IsNullOrWhiteSpace(stagesToSkip) ? null : stagesToSkip.Split(',', StringSplitOptions.TrimEntries),
            ["templateParameters"] = JsonUtil.ParseBody(templateParameters),
            ["variables"] = JsonUtil.ParseBody(variables),
            ["yamlOverride"] = yamlOverride,
        };
        return _client.PostAsync(
            $"{Uri.EscapeDataString(project)}/_apis/pipelines/{pipelineId}/runs",
            body,
            QueryParams.Of(("pipelineVersion", pipelineVersion)),
            apiVersion: "7.1");
    }

    [McpServerTool(Name = "pipelines_update_build_stage"), Description("Atualiza o estágio de um build (cancel/retry/run). Requer AZDO_ENABLE_WRITES=true e confirm=true.")]
    public Task<string> UpdateBuildStage(
        string project,
        int buildId,
        string stageName,
        string status,
        bool confirm = false,
        bool? forceRetryAllJobs = null)
    {
        _writes.EnsureAllowed("pipelines_update_build_stage", confirm);
        return _client.PatchAsync(
            $"{Uri.EscapeDataString(project)}/_apis/build/builds/{buildId}/stages/{Uri.EscapeDataString(stageName)}",
            new { state = status, forceRetryAllJobs },
            apiVersion: "7.1-preview.1");
    }
}
