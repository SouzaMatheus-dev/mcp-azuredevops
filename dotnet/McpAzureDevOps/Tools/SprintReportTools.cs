using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using McpAzureDevOps.Services;
using ModelContextProtocol.Server;
using static McpAzureDevOps.Services.JsonRead;

namespace McpAzureDevOps.Tools;

[McpServerToolType]
public sealed class SprintReportTools
{
    private const string Completed = "Completed";
    private const string Removed = "Removed";
    private const string Resolved = "Resolved";
    private const string InProgress = "InProgress";
    private const string Proposed = "Proposed";

    private static readonly string[] EffortFields =
    [
        "Microsoft.VSTS.Scheduling.StoryPoints",
        "Microsoft.VSTS.Scheduling.Effort",
        "Microsoft.VSTS.Scheduling.Size",
    ];

    private readonly AzureDevOpsClient _client;
    private readonly WitTools _wit;

    public SprintReportTools(AzureDevOpsClient client, WitTools wit)
    {
        _client = client;
        _wit = wit;
    }

    internal Func<DateTime> Today { get; set; } = () => DateTime.Now.Date;

    [McpServerTool(Name = "work_sprint_report"), Description(
        "Relatório detalhado de uma sprint em uma chamada (somente leitura): datas e dias úteis, capacidade × trabalho restante por pessoa e por atividade, " +
        "itens por categoria de estado, concluído × planejado (itens e esforço), escopo adicionado/removido após o início, burndown diário, " +
        "itens parados, bloqueados e sem responsável, e cycle time dos concluídos. Funciona com qualquer processo: usa as categorias de estado " +
        "(Proposed/InProgress/Resolved/Completed/Removed) e a configuração de backlog do time. Escopo e burndown usam o Analytics; sem ele, as demais seções continuam (status=partial).")]
    public async Task<string> SprintReport(
        [Description("Projeto. Padrão: AZDO_PROJECT.")] string? project = null,
        [Description("Time. Padrão: time padrão do projeto.")] string? team = null,
        [Description("'current' (padrão), 'previous', nome da sprint, caminho (Projeto\\Sprint 1) ou ID (GUID).")] string iteration = "current",
        [Description("Dias sem mudança de estado para um item em andamento ser considerado parado.")] int staleDays = 3,
        [Description("Tags que marcam bloqueio, separadas por vírgula. O campo Microsoft.VSTS.CMMI.Blocked=Yes também conta.")] string blockedTags = "Blocked,Bloqueado,Impedimento,Impediment",
        [Description("Campo de esforço dos requisitos. Padrão: o primeiro preenchido entre StoryPoints, Effort e Size.")] string? effortField = null,
        [Description("Campo de atividade das tasks.")] string activityField = "Microsoft.VSTS.Common.Activity",
        [Description("Inclui a lista de itens da sprint na resposta.")] bool includeItems = true)
    {
        var warnings = new List<string>();
        var sections = new Dictionary<string, bool>();
        var projectName = (string.IsNullOrWhiteSpace(project) ? _client.Config.DefaultProject : project)
            ?? throw new InvalidOperationException("Informe project (ou configure AZDO_PROJECT).");
        var teamName = string.IsNullOrWhiteSpace(team) ? await DefaultTeamAsync(projectName) : team;
        var teamPath = $"{Uri.EscapeDataString(projectName)}/{Uri.EscapeDataString(teamName)}";
        var today = Today();

        var sprint = await ResolveIterationAsync(teamPath, iteration);
        var settings = await Optional("teamSettings", sections, warnings, async () =>
        {
            using var doc = JsonDocument.Parse(await _client.GetAsync($"{teamPath}/_apis/work/teamsettings"));
            return Items(doc.RootElement, "workingDays").Select(d => d.GetString()).OfType<string>().ToList();
        });
        var workingDays = ParseWorkingDays(settings);

        var teamDaysOff = await Optional("teamDaysOff", sections, warnings, async () =>
        {
            using var doc = JsonDocument.Parse(await _client.GetAsync($"{teamPath}/_apis/work/teamsettings/iterations/{Uri.EscapeDataString(sprint.Id)}/teamdaysoff"));
            return Ranges(doc.RootElement, "daysOff");
        }) ?? [];

        var calendar = Calendar(sprint, workingDays, teamDaysOff, today);

        var ids = await IterationWorkItemIdsAsync(teamPath, sprint.Id);
        var items = ids.All.Count == 0 ? [] : await _wit.GetWorkItemsAsync(ids.All, fields: null);
        var categories = await StateCategoriesAsync(projectName, items.Select(i => Str(Fields(i), "System.WorkItemType")).OfType<string>().Distinct(), warnings);
        var backlog = await Optional("backlogConfiguration", sections, warnings, () => BacklogTypesAsync(teamPath));
        var blocked = blockedTags.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var rows = items.Select(item => ToRow(item, categories, backlog, ids.Children, effortField, activityField, blocked, today)).ToList();
        var live = rows.Where(r => r.Category != Removed).ToList();
        var requirements = live.Where(r => r.Level == "requirement").ToList();
        var tasks = live.Where(r => r.Level == "task").ToList();

        var capacity = await Optional("capacity", sections, warnings, () => CapacityAsync(teamPath, sprint, workingDays, teamDaysOff, today));
        var analytics = sprint.Path is null
            ? null
            : await Optional("analytics", sections, warnings, () => AnalyticsAsync(projectName, teamName, sprint.Path));
        if (sprint.Path is null)
        {
            sections["analytics"] = false;
            warnings.Add("analytics: caminho da sprint desconhecido; escopo e burndown não calculados.");
        }

        var removedFromSprint = new List<object>();
        var removedRows = new List<Row>();
        if (analytics?.RemovedIds is { Count: > 0 } removedIds)
        {
            var removedItems = await _wit.GetWorkItemsAsync(removedIds.Except(ids.All), fields: null);
            var missingTypes = removedItems.Select(i => Str(Fields(i), "System.WorkItemType")).OfType<string>().Where(t => !categories.ContainsKey(t)).Distinct();
            foreach (var pair in await StateCategoriesAsync(projectName, missingTypes, warnings))
            {
                categories[pair.Key] = pair.Value;
            }

            removedRows.AddRange(removedItems.Select(item => ToRow(item, categories, backlog, ids.Children, effortField, activityField, blocked, today)));
            removedFromSprint.AddRange(removedItems.Select(i => new
            {
                id = Int(i, "id"),
                type = Str(Fields(i), "System.WorkItemType"),
                title = Str(Fields(i), "System.Title"),
                state = Str(Fields(i), "System.State"),
                movedTo = Str(Fields(i), "System.IterationPath"),
            }));
        }

        var remainingWork = Round(live.Where(r => !IsDone(r.Category)).Sum(r => r.RemainingWork ?? 0));
        var completedWork = Round(live.Sum(r => r.CompletedWork ?? 0));
        var people = ByPerson(live, capacity);
        var activities = ByActivity(tasks, capacity);
        var cycle = CycleTimes(requirements.Count > 0 ? requirements : live);
        var addedIds = analytics?.AddedIds ?? [];
        var plannedRequirements = analytics is null
            ? null
            : requirements.Where(r => !addedIds.Contains(r.Id))
                .Concat(removedRows.Where(r => r.Level == "requirement" && !addedIds.Contains(r.Id)))
                .ToList();

        var report = new
        {
            status = sections.Values.All(ok => ok) ? "success" : "partial",
            scope = new { organization = _client.Config.Organization, project = projectName, team = teamName },
            sprint = new
            {
                id = sprint.Id,
                name = sprint.Name,
                path = sprint.Path,
                start = sprint.Start?.ToString("yyyy-MM-dd"),
                finish = sprint.Finish?.ToString("yyyy-MM-dd"),
                timeFrame = sprint.TimeFrame,
                calendar,
            },
            summary = new
            {
                requirements = Summary(requirements, plannedRequirements, addedIds),
                tasks = new
                {
                    total = tasks.Count,
                    done = tasks.Count(t => IsDone(t.Category)),
                    inProgress = tasks.Count(t => t.Category == InProgress),
                    notStarted = tasks.Count(t => t.Category == Proposed),
                },
                remainingWorkHours = remainingWork,
                completedWorkHours = completedWork,
                remainingCapacityHours = capacity?.RemainingHours,
                totalCapacityHours = capacity?.TotalHours,
                capacityBalanceHours = capacity is null ? (double?)null : Round(capacity.RemainingHours - remainingWork),
                overcommitted = capacity is null ? (bool?)null : remainingWork > capacity.RemainingHours,
                byStateCategory = live.GroupBy(r => r.Category).ToDictionary(g => g.Key, g => g.Count()),
                byState = live.GroupBy(r => $"{r.Type}: {r.State}").OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.Count()),
            },
            people,
            activities,
            scopeChange = analytics is null ? null : new
            {
                added = rows.Where(r => addedIds.Contains(r.Id)).Select(r => new { r.Id, r.Type, r.Title, r.State, r.Effort, r.AssignedTo }),
                removed = removedFromSprint,
            },
            burndown = analytics?.Burndown,
            attention = new
            {
                blocked = live.Where(r => r.Blocked && !IsDone(r.Category)).Select(Brief),
                stale = live.Where(r => r.Category == InProgress && r.DaysInState >= staleDays).OrderByDescending(r => r.DaysInState).Select(Brief),
                unassigned = live.Where(r => r.AssignedTo is null && !IsDone(r.Category)).Select(Brief),
                notStartedRequirements = calendar.ElapsedPercent >= 50
                    ? requirements.Where(r => r.Category == Proposed).Select(Brief)
                    : Enumerable.Empty<object>(),
                tasksWithoutRemainingWork = tasks.Where(t => !IsDone(t.Category) && (t.RemainingWork is null || t.RemainingWork == 0)).Select(Brief),
            },
            cycleTime = cycle,
            items = includeItems ? live.OrderBy(r => r.Level).ThenBy(r => r.Parent).ThenBy(r => r.Id) : null,
            warnings,
            notes = new[]
            {
                "Categorias de estado vêm do processo de cada tipo de work item; 'done' inclui Resolved e Completed.",
                "Horas de capacidade = capacidade diária × dias úteis restantes (descontando folgas do time e da pessoa), contando hoje.",
            },
        };

        return JsonUtil.Serialize(report);
    }

    private async Task<string> DefaultTeamAsync(string project)
    {
        using var doc = JsonDocument.Parse(await _client.GetAsync($"_apis/projects/{Uri.EscapeDataString(project)}"));
        return Str(Prop(doc.RootElement, "defaultTeam"), "name")
            ?? throw new InvalidOperationException("Projeto sem time padrão; informe team.");
    }

    private async Task<Sprint> ResolveIterationAsync(string teamPath, string iteration)
    {
        var wanted = string.IsNullOrWhiteSpace(iteration) ? "current" : iteration.Trim();
        var isCurrent = wanted.Equals("current", StringComparison.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(await _client.GetAsync(
            $"{teamPath}/_apis/work/teamsettings/iterations",
            isCurrent ? QueryParams.Of(("$timeframe", "current")) : null));
        var all = Items(doc.RootElement).Select(ToSprint).ToList();
        Sprint? match;
        if (isCurrent)
        {
            match = all.FirstOrDefault();
        }
        else if (wanted.Equals("previous", StringComparison.OrdinalIgnoreCase))
        {
            var ordered = all.Where(s => s.Start is not null).OrderBy(s => s.Start).ToList();
            var current = ordered.FindIndex(s => string.Equals(s.TimeFrame, "current", StringComparison.OrdinalIgnoreCase));
            match = current > 0 ? ordered[current - 1] : ordered.LastOrDefault(s => string.Equals(s.TimeFrame, "past", StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            match = all.FirstOrDefault(s => string.Equals(s.Id, wanted, StringComparison.OrdinalIgnoreCase))
                ?? all.FirstOrDefault(s => string.Equals(s.Path, wanted, StringComparison.OrdinalIgnoreCase))
                ?? all.FirstOrDefault(s => string.Equals(s.Name, wanted, StringComparison.OrdinalIgnoreCase));
        }

        return match ?? throw new InvalidOperationException(
            $"Sprint '{wanted}' não encontrada entre as iterações do time. Disponíveis: {string.Join(", ", all.Select(s => s.Name).Take(20))}.");
    }

    private static Sprint ToSprint(JsonElement element)
    {
        var attributes = Prop(element, "attributes");
        return new Sprint(
            Text(element, "id") ?? throw new InvalidOperationException("Iteração sem id."),
            Str(element, "name") ?? "?",
            Str(element, "path"),
            Day(attributes, "startDate"),
            Day(attributes, "finishDate"),
            Str(attributes, "timeFrame"));
    }

    private async Task<SprintIds> IterationWorkItemIdsAsync(string teamPath, string iterationId)
    {
        using var doc = JsonDocument.Parse(await _client.GetAsync($"{teamPath}/_apis/work/teamsettings/iterations/{Uri.EscapeDataString(iterationId)}/workitems"));
        var all = new List<int>();
        var children = new Dictionary<int, int>();
        foreach (var relation in Items(doc.RootElement, "workItemRelations"))
        {
            if (Int(Prop(relation, "target"), "id") is not { } target)
            {
                continue;
            }

            all.Add(target);
            if (Int(Prop(relation, "source"), "id") is { } source)
            {
                all.Add(source);
                children[target] = source;
            }
        }

        return new SprintIds(all.Distinct().ToList(), children);
    }

    private async Task<Dictionary<string, Dictionary<string, string>>> StateCategoriesAsync(string project, IEnumerable<string> types, List<string> warnings)
    {
        var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var type in types)
        {
            try
            {
                using var doc = JsonDocument.Parse(await _client.GetAsync($"{Uri.EscapeDataString(project)}/_apis/wit/workitemtypes/{Uri.EscapeDataString(type)}/states"));
                result[type] = Items(doc.RootElement)
                    .Where(s => Str(s, "name") is not null)
                    .ToDictionary(s => Str(s, "name")!, s => Str(s, "category") ?? InProgress, StringComparer.OrdinalIgnoreCase);
            }
            catch (InvalidOperationException ex)
            {
                warnings.Add($"stateCategories: '{type}' sem categorias ({ex.Message.Split('\n')[0]}); usando nomes de estado conhecidos.");
            }
        }

        return result;
    }

    private async Task<BacklogTypes> BacklogTypesAsync(string teamPath)
    {
        using var doc = JsonDocument.Parse(await _client.GetAsync($"{teamPath}/_apis/work/backlogconfiguration"));
        static HashSet<string> Names(JsonElement backlog) =>
            Items(backlog, "workItemTypes").Select(t => Str(t, "name")).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new BacklogTypes(Names(Prop(doc.RootElement, "requirementBacklog")), Names(Prop(doc.RootElement, "taskBacklog")));
    }

    private static Row ToRow(
        JsonElement item,
        Dictionary<string, Dictionary<string, string>> categories,
        BacklogTypes? backlog,
        Dictionary<int, int> children,
        string? effortField,
        string activityField,
        HashSet<string> blockedTags,
        DateTime today)
    {
        var fields = Fields(item);
        var id = Int(item, "id") ?? 0;
        var type = Str(fields, "System.WorkItemType") ?? "?";
        var state = Str(fields, "System.State") ?? "?";
        var category = categories.TryGetValue(type, out var states) && states.TryGetValue(state, out var known) ? known : GuessCategory(state);
        var level = backlog switch
        {
            { } b when b.Tasks.Contains(type) => "task",
            { } b when b.Requirements.Contains(type) => "requirement",
            _ when children.ContainsKey(id) => "task",
            _ => "requirement",
        };
        var assigned = Prop(fields, "System.AssignedTo");
        var tags = (Str(fields, "System.Tags") ?? string.Empty).Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var stateChanged = Date(fields, "Microsoft.VSTS.Common.StateChangeDate") ?? Date(fields, "System.ChangedDate");
        return new Row(
            id,
            type,
            Str(fields, "System.Title") ?? string.Empty,
            state,
            category,
            level,
            children.TryGetValue(id, out var parent) ? parent : Int(fields, "System.Parent"),
            Str(assigned, "displayName") ?? (assigned.ValueKind == JsonValueKind.String ? assigned.GetString() : null),
            Str(assigned, "id"),
            effortField is null ? EffortFields.Select(f => Number(fields, f)).FirstOrDefault(v => v is not null) : Number(fields, effortField),
            Number(fields, "Microsoft.VSTS.Scheduling.RemainingWork"),
            Number(fields, "Microsoft.VSTS.Scheduling.CompletedWork"),
            Number(fields, "Microsoft.VSTS.Scheduling.OriginalEstimate"),
            Str(fields, activityField),
            tags.Any(blockedTags.Contains) || string.Equals(Str(fields, "Microsoft.VSTS.CMMI.Blocked"), "Yes", StringComparison.OrdinalIgnoreCase),
            stateChanged is null ? null : Math.Max(0, (int)(today - stateChanged.Value.ToLocalTime().Date).TotalDays),
            Date(fields, "Microsoft.VSTS.Common.ActivatedDate"),
            Date(fields, "Microsoft.VSTS.Common.ClosedDate") ?? Date(fields, "Microsoft.VSTS.Common.ResolvedDate"));
    }

    private static string GuessCategory(string state) => state.ToLowerInvariant() switch
    {
        "closed" or "done" or "completed" or "concluído" or "concluido" or "fechado" => Completed,
        "resolved" or "resolvido" => Resolved,
        "removed" or "cut" or "removido" or "cancelado" => Removed,
        "new" or "proposed" or "to do" or "approved" or "novo" or "a fazer" => Proposed,
        _ => InProgress,
    };

    private async Task<CapacityInfo> CapacityAsync(string teamPath, Sprint sprint, HashSet<DayOfWeek> workingDays, List<(DateTime Start, DateTime End)> teamDaysOff, DateTime today)
    {
        using var doc = JsonDocument.Parse(await _client.GetAsync($"{teamPath}/_apis/work/teamsettings/iterations/{Uri.EscapeDataString(sprint.Id)}/capacities"));
        var members = doc.RootElement.ValueKind == JsonValueKind.Array
            ? doc.RootElement.EnumerateArray()
            : Items(doc.RootElement, "teamMembers").Any() ? Items(doc.RootElement, "teamMembers") : Items(doc.RootElement);
        var result = new List<MemberCapacity>();
        foreach (var member in members)
        {
            var identity = Prop(member, "teamMember");
            var personalOff = Ranges(member, "daysOff");
            var offs = teamDaysOff.Concat(personalOff).ToList();
            var totalDays = WorkingDays(sprint.Start, sprint.Finish, workingDays, offs);
            var remainingDays = WorkingDays(Max(sprint.Start, today), sprint.Finish, workingDays, offs);
            var perActivity = Items(member, "activities")
                .Select(a => (Name: Str(a, "name") ?? string.Empty, PerDay: Number(a, "capacityPerDay") ?? 0))
                .Where(a => a.PerDay > 0)
                .ToList();
            result.Add(new MemberCapacity(
                Str(identity, "id"),
                Str(identity, "displayName") ?? "?",
                perActivity.Sum(a => a.PerDay),
                totalDays,
                remainingDays,
                CountDays(personalOff, sprint, workingDays),
                perActivity));
        }

        return new CapacityInfo(
            result,
            Round(result.Sum(m => m.PerDay * m.TotalDays)),
            Round(result.Sum(m => m.PerDay * m.RemainingDays)));
    }

    private async Task<AnalyticsInfo> AnalyticsAsync(string project, string team, string iterationPath)
    {
        var filter = $"Iteration/IterationPath eq '{Quote(iterationPath)}' and Teams/any(x:x/TeamName eq '{Quote(team)}') " +
            "and DateValue ge Iteration/StartDate and DateValue le Iteration/EndDate";
        var path = $"{Uri.EscapeDataString(project)}/_odata/v4.0-preview/WorkItemSnapshot";
        Task<string> Burndown(string aggregates) => _client.GetAsync(path, new Dictionary<string, string?>
        {
            ["$apply"] = $"filter({filter} and StateCategory ne 'Removed')/groupby((DateValue,StateCategory),aggregate($count as Count,{aggregates}))",
        }, apiVersion: string.Empty, hostKind: "analytics");

        string daysPayload;
        try
        {
            daysPayload = await Burndown("RemainingWork with sum as RemainingWork,StoryPoints with sum as StoryPoints,Effort with sum as Effort,Size with sum as Size");
        }
        catch (AzureDevOpsHttpException ex) when (ex.StatusCode == System.Net.HttpStatusCode.BadRequest)
        {
            daysPayload = await Burndown("RemainingWork with sum as RemainingWork,StoryPoints with sum as StoryPoints");
        }

        using var days = JsonDocument.Parse(daysPayload);
        var burndown = Items(days.RootElement)
            .Select(r => (Day: Day(r, "DateValue"), Category: Str(r, "StateCategory") ?? InProgress, Count: Number(r, "Count") ?? 0,
                Remaining: Number(r, "RemainingWork") ?? 0, Effort: (Number(r, "StoryPoints") ?? 0) + (Number(r, "Effort") ?? 0) + (Number(r, "Size") ?? 0)))
            .Where(r => r.Day is not null)
            .GroupBy(r => r.Day!.Value)
            .OrderBy(g => g.Key)
            .Select(g => new BurndownDay(
                g.Key.ToString("yyyy-MM-dd"),
                (int)g.Sum(r => r.Count),
                (int)g.Where(r => !IsDone(r.Category)).Sum(r => r.Count),
                Round(g.Where(r => !IsDone(r.Category)).Sum(r => r.Remaining)),
                Round(g.Sum(r => r.Effort)),
                Round(g.Where(r => !IsDone(r.Category)).Sum(r => r.Effort))))
            .ToList();

        using var spans = JsonDocument.Parse(await _client.GetAsync(path, new Dictionary<string, string?>
        {
            ["$apply"] = $"filter({filter})/groupby((WorkItemId),aggregate(DateValue with min as FirstDay,DateValue with max as LastDay))",
        }, apiVersion: string.Empty, hostKind: "analytics"));
        var presence = Items(spans.RootElement)
            .Select(r => (Id: Int(r, "WorkItemId"), First: Day(r, "FirstDay"), Last: Day(r, "LastDay")))
            .Where(r => r.Id is not null && r.First is not null && r.Last is not null)
            .ToList();
        if (presence.Count == 0)
        {
            return new AnalyticsInfo(burndown, [], []);
        }

        var firstDay = presence.Min(p => p.First!.Value);
        var lastDay = presence.Max(p => p.Last!.Value);
        return new AnalyticsInfo(
            burndown,
            presence.Where(p => p.First > firstDay).Select(p => p.Id!.Value).ToHashSet(),
            presence.Where(p => p.Last < lastDay).Select(p => p.Id!.Value).ToList());
    }

    private static object Summary(List<Row> requirements, List<Row>? planned, HashSet<int> added)
    {
        var done = requirements.Where(r => IsDone(r.Category)).ToList();
        var plannedDone = planned?.Where(r => IsDone(r.Category)).ToList();
        return new
        {
            total = requirements.Count,
            done = done.Count,
            inProgress = requirements.Count(r => r.Category == InProgress),
            notStarted = requirements.Count(r => r.Category == Proposed),
            effortTotal = Round(requirements.Sum(r => r.Effort ?? 0)),
            effortDone = Round(done.Sum(r => r.Effort ?? 0)),
            completionPercent = requirements.Count == 0 ? (double?)null : Round(100.0 * done.Count / requirements.Count),
            planned = planned?.Count,
            plannedDone = plannedDone?.Count,
            plannedCompletionPercent = planned is { Count: > 0 } ? Round(100.0 * plannedDone!.Count / planned.Count) : (double?)null,
            addedAfterStart = planned is null ? (int?)null : requirements.Count(r => added.Contains(r.Id)),
        };
    }

    private static List<object> ByPerson(List<Row> rows, CapacityInfo? capacity)
    {
        var people = new Dictionary<string, (string Name, string? Id)>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows.Where(r => r.AssignedTo is not null))
        {
            people.TryAdd(row.AssignedToId ?? row.AssignedTo!, (row.AssignedTo!, row.AssignedToId));
        }

        foreach (var member in capacity?.Members ?? [])
        {
            people.TryAdd(member.Id ?? member.Name, (member.Name, member.Id));
        }

        return people.Values.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).Select(person =>
        {
            var mine = rows.Where(r => Same(r.AssignedToId, r.AssignedTo, person.Id, person.Name)).ToList();
            var member = capacity?.Members.FirstOrDefault(m => Same(m.Id, m.Name, person.Id, person.Name));
            var remaining = Round(mine.Where(r => !IsDone(r.Category)).Sum(r => r.RemainingWork ?? 0));
            var available = member is null ? (double?)null : Round(member.PerDay * member.RemainingDays);
            return (object)new
            {
                name = person.Name,
                items = mine.Count,
                done = mine.Count(r => IsDone(r.Category)),
                inProgress = mine.Count(r => r.Category == InProgress),
                remainingWorkHours = remaining,
                completedWorkHours = Round(mine.Sum(r => r.CompletedWork ?? 0)),
                capacityPerDay = member?.PerDay,
                daysOff = member?.DaysOff,
                remainingCapacityHours = available,
                balanceHours = available is null ? (double?)null : Round(available.Value - remaining),
                overloaded = available is not null && remaining > available,
            };
        }).ToList();
    }

    private static List<object> ByActivity(List<Row> tasks, CapacityInfo? capacity)
    {
        var names = tasks.Select(t => t.Activity ?? "(sem atividade)")
            .Concat(capacity?.Members.SelectMany(m => m.Activities.Select(a => string.IsNullOrEmpty(a.Name) ? "(sem atividade)" : a.Name)) ?? [])
            .Distinct(StringComparer.OrdinalIgnoreCase);
        return names.Select(name =>
        {
            var mine = tasks.Where(t => string.Equals(t.Activity ?? "(sem atividade)", name, StringComparison.OrdinalIgnoreCase)).ToList();
            var remaining = Round(mine.Where(t => !IsDone(t.Category)).Sum(t => t.RemainingWork ?? 0));
            var available = capacity is null
                ? (double?)null
                : Round(capacity.Members.Sum(m => m.Activities
                    .Where(a => string.Equals(string.IsNullOrEmpty(a.Name) ? "(sem atividade)" : a.Name, name, StringComparison.OrdinalIgnoreCase))
                    .Sum(a => a.PerDay) * m.RemainingDays));
            return (object)new
            {
                activity = name,
                tasks = mine.Count,
                done = mine.Count(t => IsDone(t.Category)),
                remainingWorkHours = remaining,
                remainingCapacityHours = available,
                balanceHours = available is null ? (double?)null : Round(available.Value - remaining),
            };
        }).ToList();
    }

    private static object? CycleTimes(List<Row> rows)
    {
        var durations = rows
            .Where(r => IsDone(r.Category) && r.Activated is not null && r.Closed is not null && r.Closed >= r.Activated)
            .Select(r => (r.Id, r.Title, Days: Round((r.Closed!.Value - r.Activated!.Value).TotalDays)))
            .OrderBy(d => d.Days)
            .ToList();
        if (durations.Count == 0)
        {
            return null;
        }

        var middle = durations.Count / 2;
        var median = durations.Count % 2 == 1 ? durations[middle].Days : Round((durations[middle - 1].Days + durations[middle].Days) / 2);
        return new
        {
            items = durations.Count,
            averageDays = Round(durations.Average(d => d.Days)),
            medianDays = median,
            maxDays = durations[^1].Days,
            slowest = durations.TakeLast(3).Reverse().Select(d => new { d.Id, d.Title, d.Days }),
        };
    }

    private static CalendarInfo Calendar(Sprint sprint, HashSet<DayOfWeek> workingDays, List<(DateTime Start, DateTime End)> teamDaysOff, DateTime today)
    {
        var total = WorkingDays(sprint.Start, sprint.Finish, workingDays, teamDaysOff);
        var remaining = WorkingDays(Max(sprint.Start, today), sprint.Finish, workingDays, teamDaysOff);
        return new CalendarInfo(
            total,
            Math.Max(0, total - remaining),
            remaining,
            total == 0 ? 0 : Round(100.0 * (total - remaining) / total),
            teamDaysOff.Select(d => $"{d.Start:yyyy-MM-dd}..{d.End:yyyy-MM-dd}").ToList());
    }

    private static int WorkingDays(DateTime? from, DateTime? to, HashSet<DayOfWeek> workingDays, List<(DateTime Start, DateTime End)> daysOff)
    {
        if (from is null || to is null || from > to)
        {
            return 0;
        }

        var count = 0;
        for (var day = from.Value.Date; day <= to.Value.Date; day = day.AddDays(1))
        {
            if (workingDays.Contains(day.DayOfWeek) && !daysOff.Any(off => day >= off.Start && day <= off.End))
            {
                count++;
            }
        }

        return count;
    }

    private static int CountDays(List<(DateTime Start, DateTime End)> daysOff, Sprint sprint, HashSet<DayOfWeek> workingDays) =>
        daysOff.Sum(off => WorkingDays(Max(off.Start, sprint.Start), Min(off.End, sprint.Finish), workingDays, []));

    private static List<(DateTime Start, DateTime End)> Ranges(JsonElement element, string property) =>
        Items(element, property)
            .Select(d => (Start: Day(d, "start"), End: Day(d, "end")))
            .Where(d => d.Start is not null && d.End is not null)
            .Select(d => (d.Start!.Value, d.End!.Value))
            .ToList();

    private static HashSet<DayOfWeek> ParseWorkingDays(List<string>? names)
    {
        var days = (names ?? [])
            .Select(n => Enum.TryParse<DayOfWeek>(n, ignoreCase: true, out var day) ? day : (DayOfWeek?)null)
            .OfType<DayOfWeek>()
            .ToHashSet();
        return days.Count > 0 ? days : [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
    }

    private static async Task<T?> Optional<T>(string name, Dictionary<string, bool> sections, List<string> warnings, Func<Task<T>> load)
        where T : class
    {
        try
        {
            var value = await load();
            sections[name] = true;
            return value;
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException)
        {
            sections[name] = false;
            warnings.Add($"{name}: indisponível ({ex.Message.Split('\n')[0]})");
            return null;
        }
    }

    private static object Brief(Row row) => new { row.Id, row.Type, row.Title, row.State, row.AssignedTo, row.DaysInState, row.RemainingWork };

    private static bool IsDone(string category) => category is Completed or Resolved;

    private static bool Same(string? id, string? name, string? otherId, string? otherName) =>
        id is not null && otherId is not null
            ? string.Equals(id, otherId, StringComparison.OrdinalIgnoreCase)
            : string.Equals(name, otherName, StringComparison.OrdinalIgnoreCase);

    private static JsonElement Fields(JsonElement item) => Prop(item, "fields");

    private static string Quote(string value) => value.Replace("'", "''");

    private static double Round(double value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);

    private static DateTime? Max(DateTime? a, DateTime? b) => a is null ? b : b is null ? a : a > b ? a : b;

    private static DateTime? Min(DateTime? a, DateTime? b) => a is null ? b : b is null ? a : a < b ? a : b;

    private sealed record Sprint(string Id, string Name, string? Path, DateTime? Start, DateTime? Finish, string? TimeFrame);

    private sealed record SprintIds(List<int> All, Dictionary<int, int> Children);

    private sealed record BacklogTypes(HashSet<string> Requirements, HashSet<string> Tasks);

    private sealed record MemberCapacity(string? Id, string Name, double PerDay, int TotalDays, int RemainingDays, int DaysOff, List<(string Name, double PerDay)> Activities);

    private sealed record CapacityInfo(List<MemberCapacity> Members, double TotalHours, double RemainingHours);

    private sealed record AnalyticsInfo(List<BurndownDay> Burndown, HashSet<int> AddedIds, List<int> RemovedIds);

    private sealed record BurndownDay(string Date, int Items, int OpenItems, double RemainingWorkHours, double Effort, double OpenEffort);

    private sealed record CalendarInfo(int WorkingDays, int ElapsedDays, int RemainingDays, double ElapsedPercent, List<string> TeamDaysOff);

    private sealed record Row(
        int Id,
        string Type,
        string Title,
        string State,
        string Category,
        string Level,
        int? Parent,
        string? AssignedTo,
        [property: System.Text.Json.Serialization.JsonIgnore] string? AssignedToId,
        double? Effort,
        double? RemainingWork,
        double? CompletedWork,
        double? OriginalEstimate,
        string? Activity,
        bool Blocked,
        int? DaysInState,
        [property: System.Text.Json.Serialization.JsonIgnore] DateTime? Activated,
        [property: System.Text.Json.Serialization.JsonIgnore] DateTime? Closed);
}
