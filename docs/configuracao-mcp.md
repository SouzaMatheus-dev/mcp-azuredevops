# Configuração MCP

## Cursor

Arquivo: `%USERPROFILE%\.cursor\mcp.json`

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

## Gemini CLI

Arquivo: `%USERPROFILE%\.gemini\settings.json` — mesmo bloco `mcpServers`.

## Claude Desktop

Arquivo: `%APPDATA%\Claude\claude_desktop_config.json`

## VS Code

Arquivo: `.vscode/mcp.json`

```json
{
  "servers": {
    "azuredevops": {
      "type": "stdio",
      "command": "mcp-azuredevops",
      "env": {
        "AZDO_ORG": "sua-org",
        "AZDO_ENABLE_WRITES": "false"
      }
    }
  }
}
```

Exemplos em [`examples/`](examples/).
