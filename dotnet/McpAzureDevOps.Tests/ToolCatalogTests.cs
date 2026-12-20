using System.Reflection;
using McpAzureDevOps.Catalog;
using ModelContextProtocol.Server;
using Xunit;

namespace McpAzureDevOps.Tests;

public sealed class ToolCatalogTests
{
    [Fact]
    public void Manifest_has_exactly_105_unique_tools()
    {
        Assert.Equal(105, ToolCatalog.All.Count);
        Assert.Equal(105, ToolCatalog.Names.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Assembly_registers_every_catalog_tool()
    {
        var names = typeof(McpAzureDevOps.Tools.CoreTools).Assembly
            .GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Select(m => m.GetCustomAttribute<McpServerToolAttribute>())
            .Where(a => a is not null)
            .Select(a => a!.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .ToHashSet(StringComparer.Ordinal);

        var missing = ToolCatalog.Names.Where(n => !names.Contains(n)).ToArray();
        Assert.True(missing.Length == 0, "Ferramentas sem implementação: " + string.Join(", ", missing));
        Assert.Equal(105, names.Count);
    }
}
