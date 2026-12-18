# MCP-AzureDevOps

[![NuGet](https://img.shields.io/nuget/v/McpAzureDevOps?logo=nuget&logoColor=white&label=NuGet&color=004880)](https://www.nuget.org/packages/McpAzureDevOps)
[![.NET](https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![MCP](https://img.shields.io/badge/MCP-1.4-111111)](https://modelcontextprotocol.io)
[![License](https://img.shields.io/github/license/SouzaMatheus-dev/mcp-azuredevops?color=blue)](LICENSE)

Servidor MCP corporativo para **Azure DevOps Services** e **Azure DevOps Server** com **SSO delegado**.

- Services: Entra ID (Authorization Code + PKCE / device code)
- Server: Windows Integrated Authentication (Kerberos/NTLM)
- PAT apenas como fallback explícito
- **90 ferramentas** (repos, pipelines, work items, wiki, search, test plans, advanced security)
- Mutações **desligadas** por padrão (`AZDO_ENABLE_WRITES=false`)

## Pacote NuGet

| Instalação | Comando | SDK |
|---|---|---|
| **Global tool** | `dotnet tool install --global McpAzureDevOps` | .NET **8+** |
| **dotnet dnx** | `dotnet dnx McpAzureDevOps --yes` | .NET **10+** |

## Início rápido (Services + SSO)

```powershell
dotnet tool install --global McpAzureDevOps
```

Gemini / Cursor (`mcp.json`):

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

Na primeira chamada, o navegador abre o login corporativo. Tokens ficam no cache DPAPI do usuário Windows.

## Azure DevOps Server (on-premises)

```json
{
  "mcpServers": {
    "azuredevops-server": {
      "command": "mcp-azuredevops",
      "env": {
        "AZDO_ORG": "DefaultCollection",
        "AZDO_BASE_URL": "https://tfs.empresa.local/DefaultCollection",
        "AZDO_AUTH_MODE": "windows",
        "AZDO_ENABLE_WRITES": "false"
      }
    }
  }
}
```

## Variáveis de ambiente

| Variável | Padrão | Descrição |
|---|---|---|
| `AZDO_ORG` | — | Organização (Services) ou collection (Server) |
| `AZDO_PROJECT` | — | Projeto padrão opcional |
| `AZDO_BASE_URL` | `https://dev.azure.com/{org}` | URL HTTPS do Server |
| `AZDO_AUTH_MODE` | `auto` | `entra`, `device`, `windows`, `pat` |
| `AZDO_TENANT_ID` | `organizations` | Tenant Entra ID |
| `AZDO_CLIENT_ID` | Azure CLI público | App registration corporativa (recomendado) |
| `AZDO_PAT` | — | Fallback PAT (não use se houver SSO) |
| `AZDO_ENABLE_WRITES` | `false` | Libera ferramentas de escrita |
| `AZDO_ALLOW_HOSTS` | — | Hosts extras (vírgula) para Server |
| `AZDO_API_VERSION` | `7.1` | Versão REST |
| `AZDO_TIMEOUT_SECONDS` | `30` | Timeout HTTP |

## App registration (Entra ID)

1. App pública (SPA/desktop) no tenant
2. Permissão delegada **Azure DevOps → user_impersonation**
3. Redirect `http://localhost`
4. Defina `AZDO_CLIENT_ID` e `AZDO_TENANT_ID`

O MCP usa o client ID do Azure CLI se nenhum app for informado. Empresas devem registrar o próprio app.

## Segurança

- Identidade delegada: o MCP não eleva permissões
- Allowlist de hosts + TLS obrigatório
- Tokens no cache protegido do SO, nunca em stdout
- Escrita exige `AZDO_ENABLE_WRITES=true` **e** `confirm=true`
- Search, Advanced Security e Test Plans dependem da edição/licença

## Documentação

| Guia | Conteúdo |
|---|---|
| [Instalação](docs/instalacao.md) | NuGet, requisitos, SSO |
| [Configuração MCP](docs/configuracao-mcp.md) | Gemini, Cursor, Claude, VS Code |
| [Ferramentas](docs/ferramentas.md) | Catálogo das 90 tools |
| [Publicação NuGet](docs/publicacao-nuget.md) | Pack e Trusted Publisher |

## Licença

MIT
