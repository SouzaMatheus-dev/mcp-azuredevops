using System.Reflection;
using System.Text.Json;

namespace McpAzureDevOps.Catalog;

public static class ToolCatalog
{
    public static IReadOnlyList<ToolDescriptor> All { get; } = Load();

    public static IReadOnlyList<string> Names => All.Select(t => t.Name).ToArray();

    private static IReadOnlyList<ToolDescriptor> Load()
    {
        var assembly = typeof(ToolCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream("McpAzureDevOps.Catalog.tools.json")
            ?? throw new InvalidOperationException("Manifesto tools.json não encontrado.");
        var tools = JsonSerializer.Deserialize<List<ToolDescriptor>>(stream, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        }) ?? [];
        return tools;
    }
}

public sealed record ToolDescriptor(
    string Name,
    string Area,
    string Method,
    string Path,
    string Risk,
    string Edition);
