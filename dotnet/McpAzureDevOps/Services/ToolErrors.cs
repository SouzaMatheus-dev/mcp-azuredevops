using ModelContextProtocol.Protocol;

namespace McpAzureDevOps.Services;

public static class ToolErrors
{
    public static CallToolResult ToResult(InvalidOperationException ex) => new()
    {
        IsError = true,
        Content = [new TextContentBlock { Text = SecretRedactor.Redact(ex.Message) }],
    };
}
