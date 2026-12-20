using System.ComponentModel;
using System.Text.Json;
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
    public Task<string> GetBuildStatus([Description(EntityRefs.IdDescription)] JsonElement buildId, string? project = null) =>
        _client.GetAsync(BuildPath(buildId, project));

    [McpServerTool(Name = "pipelines_get_build_log"), Description("Lista logs de um build.")]
    public Task<string> GetBuildLog([Description(EntityRefs.IdDescription)] JsonElement buildId, string? project = null) =>
        _client.GetAsync($"{BuildPath(buildId, project)}/logs");

    [McpServerTool(Name = "pipelines_get_build_log_by_id"), Description("Obtém um log de build pelo ID.")]
    public Task<string> GetBuildLogById([Description(EntityRefs.IdDescription)] JsonElement buildId, int logId, string? project = null, int? startLine = null, int? endLine = null) =>
        _client.GetAsync($"{BuildPath(buildId, project)}/logs/{logId}", QueryParams.Of(
            ("startLine", startLine),
            ("endLine", endLine)));

    [McpServerTool(Name = "pipelines_diagnose_failure"), Description("Diagnostica um build com falha em uma chamada: lê a timeline, localiza stage/job/task que falharam e extrai só as linhas de erro dos logs (compilação, testes, scanners, scripts).")]
    public async Task<string> DiagnoseFailure(
        [Description(EntityRefs.IdDescription)] JsonElement buildId,
        string? project = null,
        [Description("Máximo de steps com falha detalhados.")] int maxSteps = 5,
        [Description("Máximo de linhas de erro por step.")] int maxLinesPerStep = 40,
        [Description("Linhas extras após cada linha de erro (mensagem de assert, stack).")] int contextLines = 2)
    {
        var path = BuildPath(buildId, project);
        using var buildDoc = JsonDocument.Parse(await _client.GetAsync(path));
        using var timelineDoc = JsonDocument.Parse(await _client.GetAsync($"{path}/timeline"));
        var build = buildDoc.RootElement;
        var records = timelineDoc.RootElement.TryGetProperty("records", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().ToList()
            : [];
        var byId = records.Where(r => Str(r, "id") is not null).GroupBy(r => Str(r, "id")!).ToDictionary(g => g.Key, g => g.First());

        var failed = records.Where(r => Str(r, "result") == "failed").ToList();
        var failedTasks = failed.Where(r => Str(r, "type") == "Task").ToList();
        var targets = (failedTasks.Count > 0 ? failedTasks : failed.Where(r => !failed.Any(child => Str(child, "parentId") == Str(r, "id"))).ToList())
            .OrderBy(r => Int(r, "order") ?? int.MaxValue)
            .Take(maxSteps)
            .ToList();

        var steps = new List<object>();
        foreach (var record in targets)
        {
            var issues = record.TryGetProperty("issues", out var issueList) && issueList.ValueKind == JsonValueKind.Array
                ? issueList.EnumerateArray().Where(i => Str(i, "type") == "error").Select(i => Str(i, "message")).Where(m => m is not null).Distinct().Take(maxLinesPerStep).ToList()
                : [];
            var logId = record.TryGetProperty("log", out var log) ? Int(log, "id") : null;
            List<string> errorLines = [];
            List<string> tail = [];
            if (logId is { } id)
            {
                var lines = await ReadLogLinesAsync($"{path}/logs/{id}");
                errorLines = BuildLogErrors.Extract(lines, maxLinesPerStep, contextLines);
                if (errorLines.Count == 0 && issues.Count == 0)
                {
                    tail = lines.TakeLast(15).Select(BuildLogErrors.StripTimestamp).ToList();
                }
            }

            steps.Add(new
            {
                name = Str(record, "name"),
                type = Str(record, "type"),
                location = Ancestors(record, byId),
                task = record.TryGetProperty("task", out var task) ? Str(task, "name") : null,
                logId,
                issues,
                errorLines,
                tail = tail.Count > 0 ? tail : null,
            });
        }

        var result = Str(build, "result");
        return SecretRedactor.Redact(JsonUtil.Serialize(new
        {
            build = new
            {
                id = Int(build, "id"),
                number = Str(build, "buildNumber"),
                definition = build.TryGetProperty("definition", out var definition) ? Str(definition, "name") : null,
                status = Str(build, "status"),
                result,
                sourceBranch = Str(build, "sourceBranch"),
                sourceVersion = Str(build, "sourceVersion"),
                requestedFor = build.TryGetProperty("requestedFor", out var requestedFor) ? Str(requestedFor, "displayName") : null,
                url = build.TryGetProperty("_links", out var links) && links.TryGetProperty("web", out var web) ? Str(web, "href") : null,
            },
            failedSteps = steps,
            summary = steps.Count == 0
                ? $"Nenhum step com falha na timeline (status: {Str(build, "status")}, result: {result ?? "n/d"})."
                : $"{failed.Count} registro(s) com falha; {steps.Count} step(s) detalhado(s).",
        }));
    }

    [McpServerTool(Name = "pipelines_get_build_changes"), Description("Lista commits/changes associados a um build.")]
    public Task<string> GetBuildChanges([Description(EntityRefs.IdDescription)] JsonElement buildId, string? project = null, string? continuationToken = null, bool? includeSourceChange = null, int? top = null) =>
        _client.GetAsync($"{BuildPath(buildId, project)}/changes", QueryParams.Of(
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
    public Task<string> ListArtifacts([Description(EntityRefs.IdDescription)] JsonElement buildId, string? project = null) =>
        _client.GetAsync($"{BuildPath(buildId, project)}/artifacts");

    [McpServerTool(Name = "pipelines_download_artifact"), Description("Obtém metadados/URL de download de um artefato de build.")]
    public Task<string> DownloadArtifact([Description(EntityRefs.IdDescription)] JsonElement buildId, string artifactName, string? project = null) =>
        _client.GetAsync($"{BuildPath(buildId, project)}/artifacts", QueryParams.Of(
            ("artifactName", artifactName),
            ("$format", "json")));

    [McpServerTool(Name = "pipelines_create_pipeline"), Description("Cria uma pipeline YAML.")]
    public Task<string> CreatePipeline(
        string project,
        string name,
        string yamlPath,
        string repositoryType,
        string repositoryName,
        bool confirm = true,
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

    [McpServerTool(Name = "pipelines_run_pipeline"), Description("Dispara uma execução de pipeline.")]
    public Task<string> RunPipeline(
        string project,
        int pipelineId,
        bool confirm = true,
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

    [McpServerTool(Name = "pipelines_update_build_stage"), Description("Atualiza o estágio de um build (cancel/retry/run).")]
    public Task<string> UpdateBuildStage(
        [Description(EntityRefs.IdDescription)] JsonElement buildId,
        string stageName,
        string status,
        bool confirm = true,
        string? project = null,
        bool? forceRetryAllJobs = null)
    {
        _writes.EnsureAllowed("pipelines_update_build_stage", confirm);
        return _client.PatchAsync(
            $"{BuildPath(buildId, project)}/stages/{Uri.EscapeDataString(stageName)}",
            new { state = status, forceRetryAllJobs },
            apiVersion: "7.1-preview.1");
    }

    private string BuildPath(JsonElement buildId, string? project)
    {
        var build = EntityRefs.Resolve(buildId, EntityKind.Build, _client.Config);
        var projectName = _client.Config.ResolveProject(string.IsNullOrWhiteSpace(project) ? build.Project : project);
        return $"{Uri.EscapeDataString(projectName)}/_apis/build/builds/{build.RequireId()}";
    }

    private async Task<List<string>> ReadLogLinesAsync(string path)
    {
        var bytes = await _client.GetBytesAsync(path);
        try
        {
            using var doc = JsonDocument.Parse(bytes);
            if (doc.RootElement.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Array)
            {
                return value.EnumerateArray().Select(l => l.ValueKind == JsonValueKind.String ? l.GetString() ?? string.Empty : l.ToString()).ToList();
            }
        }
        catch (JsonException)
        {
        }

        return System.Text.Encoding.UTF8.GetString(bytes).Replace("\r\n", "\n").Split('\n').ToList();
    }

    private static string Ancestors(JsonElement record, Dictionary<string, JsonElement> byId)
    {
        var names = new List<string>();
        var current = Str(record, "parentId");
        while (current is not null && byId.TryGetValue(current, out var parent) && names.Count < 5)
        {
            if (Str(parent, "name") is { } name)
            {
                names.Insert(0, name);
            }

            current = Str(parent, "parentId");
        }

        return string.Join(" > ", names);
    }

    private static string? Str(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int? Int(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.TryGetInt32(out var number)
            ? number
            : null;
}
