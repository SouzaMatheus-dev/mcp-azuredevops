# McpAzureDevOps

Servidor MCP corporativo para Azure DevOps Services e Server com SSO Entra ID / Windows Integrated Authentication.

```powershell
dotnet tool install --global McpAzureDevOps
```

```json
{
  "mcpServers": {
    "azuredevops": {
      "command": "mcp-azuredevops",
      "env": {
        "AZDO_ORG": "sua-org",
        "AZDO_TENANT_ID": "xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx",
        "AZDO_ENABLE_WRITES": "false"
      }
    }
  }
}
```

Repositório: https://github.com/SouzaMatheus-dev/mcp-azuredevops

90 ferramentas. Mutações desligadas por padrão. Licença MIT.
