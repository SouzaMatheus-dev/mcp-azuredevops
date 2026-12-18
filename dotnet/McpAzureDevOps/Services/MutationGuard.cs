namespace McpAzureDevOps.Services;

public sealed class MutationGuard
{
    private readonly McpConfig _config;

    public MutationGuard(McpConfig config)
    {
        _config = config;
    }

    public void EnsureAllowed(string toolName, bool confirm = true)
    {
        _ = confirm;
        if (!_config.EnableWrites)
        {
            throw new InvalidOperationException(
                $"A ferramenta '{toolName}' altera dados no Azure DevOps. " +
                "Este servidor está em modo somente leitura (AZDO_ENABLE_WRITES=false).");
        }
    }
}
