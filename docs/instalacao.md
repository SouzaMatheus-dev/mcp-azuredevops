# Instalação

Passo a passo completo (incluindo instruções para o modelo configurar sozinho): [README da raiz](../README.md).

## Requisitos

- .NET 8 SDK ou superior (global tool) / .NET 10 SDK (`dotnet dnx`)
- Conta Azure DevOps com acesso à organização
- Services: tenant Entra ID com consentimento no app
- Server: usuário de domínio com Kerberos/NTLM

## Global tool

```powershell
dotnet tool install --global McpAzureDevOps
dotnet tool update --global McpAzureDevOps
```

Comando: `mcp-azuredevops`

## App Entra ID (recomendado no corporativo)

1. Entra ID → App registrations → New registration
2. Tipo: aplicação pública / desktop
3. Redirect URI: `http://localhost`
4. API permissions → Azure DevOps → `user_impersonation` (delegated)
5. Admin consent se a política da empresa exigir
6. Copie o Application (client) ID para `AZDO_CLIENT_ID`

Não coloque client secret no MCP. O fluxo é PKCE.

## Device code (RDP / jump server sem navegador)

```
AZDO_AUTH_MODE=device
```

O código aparece no stderr do cliente MCP.

## Testes locais (sem SSO)

```powershell
.\scripts\test-local.ps1
```

Exercita as 105 ferramentas contra HTTP simulado. Não precisa de organização Azure DevOps nem de login Entra.

## Logout / limpar cache

Apague `%LOCALAPPDATA%\McpAzureDevOps\` e o cache nomeado `McpAzureDevOps` do Windows.
