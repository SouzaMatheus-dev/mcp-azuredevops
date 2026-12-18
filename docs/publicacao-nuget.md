# Publicação NuGet

| Campo | Valor |
|---|---|
| PackageId | `McpAzureDevOps` |
| Comando | `mcp-azuredevops` |
| Target | `net8.0` |

```powershell
dotnet pack dotnet/McpAzureDevOps/McpAzureDevOps.csproj -c Release -o dotnet/nupkg
```

CI publica em tags `v*` via Trusted Publisher (usuário `matneves`).

Configure o Trusted Publisher em nuget.org apontando para este repositório GitHub.
