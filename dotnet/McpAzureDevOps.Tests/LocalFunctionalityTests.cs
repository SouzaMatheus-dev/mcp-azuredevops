using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using McpAzureDevOps.Catalog;
using McpAzureDevOps.Services;
using ModelContextProtocol.Server;
using Xunit;

namespace McpAzureDevOps.Tests;

public sealed class LocalFunctionalityTests
{
    public static TheoryData<string> AllTools()
    {
        var data = new TheoryData<string>();
        foreach (var name in ToolCatalog.Names)
        {
            data.Add(name);
        }

        return data;
    }

    [Fact]
    public void Suite_cobre_o_catalogo_inteiro() => Assert.Equal(ToolCatalog.All.Count, ToolCatalog.Names.Distinct().Count());

    [Theory]
    [MemberData(nameof(AllTools))]
    public async Task Cada_ferramenta_executa_localmente_contra_http_simulado(string toolName)
    {
        var descriptor = ToolCatalog.All.Single(t => t.Name == toolName);
        var handler = new StubHandler { Response = SampleJson };
        var (instance, method) = Create(toolName, handler, enableWrites: true);
        var args = DummyArgs(toolName, method);

        var payload = await InvokeAsync(instance, method, args);

        Assert.False(string.IsNullOrWhiteSpace(payload), toolName);
        Assert.True(handler.Calls >= 1, $"{toolName} não chamou a API REST.");
        var urls = string.Join(" | ", handler.Requests.Select(r => r.Url));
        var methods = string.Join(",", handler.Requests.Select(r => r.Method));
        Assert.True(UrlMatches(descriptor.Path, handler.Requests.Select(r => r.Url)), $"{toolName}: esperado {descriptor.Path} em {urls}");
        Assert.Contains(descriptor.Method, methods, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [MemberData(nameof(AllTools))]
    public async Task Ferramenta_de_escrita_bloqueia_sem_flag(string toolName)
    {
        var descriptor = ToolCatalog.All.Single(t => t.Name == toolName);
        if (!string.Equals(descriptor.Risk, "write", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var handler = new StubHandler { Response = SampleJson };
        var (instance, method) = Create(toolName, handler, enableWrites: false);
        var args = DummyArgs(toolName, method);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => InvokeAsync(instance, method, args));
        Assert.Contains("AZDO_ENABLE_WRITES", ex.Message);
        Assert.Equal(0, handler.Calls);
    }

    private const string SampleJson = """
        {
          "id": 1,
          "pullRequestId": 1,
          "url": "https://dev.azure.com/contoso/_apis/wit/attachments/1",
          "count": 1,
          "value": [
            {
              "objectId": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
              "name": "refs/heads/main",
              "id": 1
            }
          ],
          "relations": [
            {
              "rel": "System.LinkTypes.Related",
              "url": "https://dev.azure.com/contoso/App/_apis/wit/workItems/1"
            }
          ],
          "lastMergeSourceCommit": { "commitId": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" },
          "authenticatedUser": { "id": "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa" },
          "ok": true
        }
        """;

    private static (object Instance, MethodInfo Method) Create(string toolName, StubHandler handler, bool enableWrites)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["AZDO_ORG"] = "contoso",
            ["AZDO_PROJECT"] = "App",
            ["AZDO_ENABLE_WRITES"] = enableWrites ? "true" : "false",
        };
        var config = new McpConfig(name => map.TryGetValue(name, out var value) ? value : null);
        var client = new AzureDevOpsClient(config, new FakeTokenProvider(), new HostAllowList(config), handler);
        var writes = new MutationGuard(config);

        foreach (var type in typeof(McpAzureDevOps.Tools.CoreTools).Assembly.GetTypes().Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() is not null))
        {
            var method = type.GetMethods(BindingFlags.Instance | BindingFlags.Public)
                .FirstOrDefault(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name == toolName);
            if (method is null)
            {
                continue;
            }

            var ctor = type.GetConstructors().Single();
            var ctorArgs = ctor.GetParameters().Select(p =>
                p.ParameterType == typeof(AzureDevOpsClient) ? (object)client :
                p.ParameterType == typeof(MutationGuard) ? writes :
                p.ParameterType == typeof(McpAzureDevOps.Tools.WitTools) ? new McpAzureDevOps.Tools.WitTools(client, writes) :
                p.ParameterType == typeof(McpAzureDevOps.Tools.RepoTools) ? new McpAzureDevOps.Tools.RepoTools(client, writes) :
                throw new InvalidOperationException(p.ParameterType.Name)).ToArray();
            return (ctor.Invoke(ctorArgs), method);
        }

        throw new InvalidOperationException($"Ferramenta não encontrada: {toolName}");
    }

    private static object?[] DummyArgs(string toolName, MethodInfo method) =>
        method.GetParameters().Select(p => Dummy(toolName, p)).ToArray();

    private static object? Dummy(string toolName, ParameterInfo parameter)
    {
        if (parameter.Name is "confirm")
        {
            return true;
        }

        if (toolName is "wiki_get_page_content" && parameter.Name is "wikiIdentifier" or "project")
        {
            return "App";
        }

        if (toolName is "work_sprint_report" && parameter.Name is "team")
        {
            return "App";
        }

        if (toolName is "wit_add_artifact_link" && parameter.Name is "artifactUri")
        {
            return "vstfs:///Build/Build/1";
        }

        if (toolName is "repo_list_pull_requests_by_repo_or_project" && parameter.Name is "project")
        {
            return "App";
        }

        if (parameter.Name is "repositoryId" or "wikiIdentifier" && toolName is not "repo_list_pull_requests_by_repo_or_project")
        {
            return "App";
        }

        if (parameter.HasDefaultValue)
        {
            return parameter.DefaultValue;
        }

        var type = Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType;
        if (type == typeof(JsonElement))
        {
            return JsonSerializer.SerializeToElement(1);
        }
        if (type == typeof(bool))
        {
            return true;
        }

        if (type == typeof(int))
        {
            return 1;
        }

        if (type != typeof(string))
        {
            return type.IsValueType ? Activator.CreateInstance(type) : null;
        }

        return parameter.Name switch
        {
            "fields" => """{"System.Title":"teste-local"}""",
            "updates" when toolName is "wit_work_items_link" => """[{"id":1,"targetId":2,"rel":"System.LinkTypes.Related"}]""",
            "updates" when toolName is "wit_update_work_items_batch" => """[{"id":1,"fields":{"System.Title":"teste-local"}}]""",
            "updates" => """{"System.Title":"teste-local"}""",
            "items" => """[{"System.Title":"filho"}]""",
            "tasks" => """[{"title":"Implementar","activity":"Development","remainingWork":4}]""",
            "url" => "https://dev.azure.com/contoso/App/_workitems/edit/1",
            "iterations" when toolName is "work_assign_iterations" => """[{"id":"1","path":"App\\Sprint 1"}]""",
            "iterations" => """[{"name":"Sprint 1","startDate":"2026-01-01","finishDate":"2026-01-14"}]""",
            "activities" => """[{"name":"Development","capacityPerDay":6}]""",
            "content" => "pagina de teste",
            "wiql" => "SELECT [System.Id] FROM WorkItems",
            "searchText" or "searchFilter" => "teste",
            "testCaseIds" or "ids" or "commits" or "workItems" => "1",
            "reviewerIds" => "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
            "action" => "add",
            "status" => "active",
            "yamlPath" => "/azure-pipelines.yml",
            "repositoryType" => "git",
            "sourceRefName" => "refs/heads/feature",
            "targetRefName" => "refs/heads/main",
            "sourceCommitId" => "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            "path" => "/README.md",
            "commitMessage" => "teste local",
            "fileName" => "anexo.txt",
            "artifactUri" => "vstfs:///Build/Build/1",
            "steps" => "<steps></steps>",
            "comment" or "text" => "comentario de teste",
            _ => "App",
        };
    }

    private static async Task<string> InvokeAsync(object instance, MethodInfo method, object?[] args)
    {
        object? result;
        try
        {
            result = method.Invoke(instance, args);
        }
        catch (TargetInvocationException ex)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException ?? ex).Throw();
            throw;
        }

        switch (result)
        {
            case Task<string> typed:
                return await typed;
            case Task task:
                await task;
                return "ok";
            case string text:
                return text;
            default:
                return result?.ToString() ?? string.Empty;
        }
    }

    private static bool UrlMatches(string catalogPath, IEnumerable<string> urls)
    {
        var parts = Regex.Split(catalogPath.Trim('/'), @"\{[^}]+\}");
        var pattern = string.Join("[^/]+", parts.Select(Regex.Escape));
        var regex = new Regex(pattern, RegexOptions.IgnoreCase);
        return urls.Any(url =>
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                return false;
            }

            return regex.IsMatch(Uri.UnescapeDataString(uri.AbsolutePath));
        });
    }
}
