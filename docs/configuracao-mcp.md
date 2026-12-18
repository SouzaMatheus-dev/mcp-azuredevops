# Configuração MCP

A fonte canônica (instalação, env, JSON por cliente, catálogo e troubleshooting) é o [README da raiz](../README.md). Use esse arquivo se um modelo for configurar o MCP só com o link do GitHub ou do NuGet.

## Cursor

Arquivo: `%USERPROFILE%\.cursor\mcp.json`

```json
{
  "mcpServers": {
    "azuredevops": {
      "command": "mcp-azuredevops",
      "env": {
        "AZDO_ORG": "sua-org",
        "AZDO_PROJECT": "seu-projeto",
        "AZDO_TENANT_ID": "xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx"
      }
    }
  }
}
```

## Gemini CLI

Arquivo: `%USERPROFILE%\.gemini\settings.json` — mesmo bloco `mcpServers`.

## Claude Desktop

Arquivo: `%APPDATA%\Claude\claude_desktop_config.json` — mesmo bloco `mcpServers`.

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
        "AZDO_PROJECT": "seu-projeto",
        "AZDO_TENANT_ID": "xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx"
      }
    }
  }
}
```

Exemplos em [`examples/`](examples/).
