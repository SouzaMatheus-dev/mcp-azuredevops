using System.ComponentModel;
using System.Text.Json;
using McpAzureDevOps.Services;
using ModelContextProtocol.Server;

namespace McpAzureDevOps.Tools;

[McpServerToolType]
public sealed class WorkTools
{
    private readonly AzureDevOpsClient _client;
    private readonly MutationGuard _writes;

    public WorkTools(AzureDevOpsClient client, MutationGuard writes)
    {
        _client = client;
        _writes = writes;
    }

    [McpServerTool(Name = "work_list_iterations"), Description("Lista iterações (classification nodes) de um projeto.")]
    public Task<string> ListIterations(string project, int? depth = 2) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/wit/classificationnodes/Iterations", QueryParams.Of(("$depth", depth ?? 2)));

    [McpServerTool(Name = "work_list_team_iterations"), Description("Lista iterações atribuídas a um time. timeframe=current retorna só a sprint atual.")]
    public Task<string> ListTeamIterations(string project, string team, string? timeframe = null) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/{Uri.EscapeDataString(team)}/_apis/work/teamsettings/iterations", QueryParams.Of(("$timeframe", timeframe)));

    [McpServerTool(Name = "work_get_team_settings"), Description("Obtém configurações de um time (iteration, backlog, area).")]
    public Task<string> GetTeamSettings(string project, string? team = null)
    {
        var teamPart = string.IsNullOrWhiteSpace(team) ? string.Empty : Uri.EscapeDataString(team) + "/";
        return _client.GetAsync($"{Uri.EscapeDataString(project)}/{teamPart}_apis/work/teamsettings");
    }

    [McpServerTool(Name = "work_get_team_capacity"), Description("Obtém a capacidade de um time em uma iteração.")]
    public Task<string> GetTeamCapacity(string project, string team, string iterationId) =>
        _client.GetAsync($"{Uri.EscapeDataString(project)}/{Uri.EscapeDataString(team)}/_apis/work/teamsettings/iterations/{Uri.EscapeDataString(iterationId)}/capacities");

    [McpServerTool(Name = "work_get_iteration_capacities"), Description("Obtém capacidades de todos os times em uma iteração.")]
    public async Task<string> GetIterationCapacities(string project, string iterationId)
    {
        try
        {
            return await _client.GetAsync(
                $"{Uri.EscapeDataString(project)}/_apis/work/iterations/{Uri.EscapeDataString(iterationId)}/capacities",
                apiVersion: "7.1-preview.1");
        }
        catch (AzureDevOpsHttpException ex) when ((int)ex.StatusCode == 404)
        {
            var teamsJson = await _client.GetAsync($"_apis/projects/{Uri.EscapeDataString(project)}/teams");
            using var doc = JsonDocument.Parse(teamsJson);
            var teams = doc.RootElement.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Array
                ? value.EnumerateArray().Select(team => team.TryGetProperty("name", out var name) ? name.GetString() : null)
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Cast<string>()
                    .Take(20)
                    .ToList()
                : [];
            var capacities = new List<object>();
            foreach (var team in teams)
            {
                try
                {
                    var json = await _client.GetAsync(
                        $"{Uri.EscapeDataString(project)}/{Uri.EscapeDataString(team)}/_apis/work/teamsettings/iterations/{Uri.EscapeDataString(iterationId)}/capacities");
                    capacities.Add(new { team, capacities = JsonSerializer.Deserialize<object>(json) });
                }
                catch (AzureDevOpsHttpException teamEx)
                {
                    capacities.Add(new { team, error = teamEx.Message });
                }
            }

            return JsonUtil.Serialize(new
            {
                project,
                iterationId,
                fallback = "rota por time",
                teams = capacities,
            });
        }
    }

    [McpServerTool(Name = "work_create_iterations"), Description("Cria iterações no projeto. JSON: [{name,startDate,finishDate}].")]
    public async Task<string> CreateIterations(string project, string iterations, bool confirm = true)
    {
        _writes.EnsureAllowed("work_create_iterations", confirm);
        using var doc = JsonDocument.Parse(iterations);
        var results = new List<string>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            var name = item.GetProperty("name").GetString();
            var body = new Dictionary<string, object?>
            {
                ["name"] = name,
                ["attributes"] = new
                {
                    startDate = item.TryGetProperty("startDate", out var s) ? s.GetString() : null,
                    finishDate = item.TryGetProperty("finishDate", out var f) ? f.GetString() : null,
                },
            };
            results.Add(await _client.PostAsync($"{Uri.EscapeDataString(project)}/_apis/wit/classificationnodes/Iterations", body));
        }

        return "[" + string.Join(",", results) + "]";
    }

    [McpServerTool(Name = "work_assign_iterations"), Description("Atribui iterações a um time. JSON: [{id,path}].")]
    public Task<string> AssignIterations(string project, string team, string iterations, bool confirm = true)
    {
        _writes.EnsureAllowed("work_assign_iterations", confirm);
        var items = JsonSerializer.Deserialize<object>(iterations, JsonUtil.Options);
        return _client.PostAsync($"{Uri.EscapeDataString(project)}/{Uri.EscapeDataString(team)}/_apis/work/teamsettings/iterations", items);
    }

    [McpServerTool(Name = "work_update_team_capacity"), Description("Atualiza capacidade de um membro.")]
    public Task<string> UpdateTeamCapacity(
        string project,
        string team,
        string teamMemberId,
        string iterationId,
        string activities,
        bool confirm = true,
        string? daysOff = null)
    {
        _writes.EnsureAllowed("work_update_team_capacity", confirm);
        return _client.PatchAsync(
            $"{Uri.EscapeDataString(project)}/{Uri.EscapeDataString(team)}/_apis/work/teamsettings/iterations/{Uri.EscapeDataString(iterationId)}/capacities/{Uri.EscapeDataString(teamMemberId)}",
            new
            {
                activities = JsonUtil.ParseBody(activities),
                daysOff = JsonUtil.ParseBody(daysOff),
            });
    }
}
