$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")

dotnet restore dotnet/McpAzureDevOps.Tests/McpAzureDevOps.Tests.csproj --configfile nuget.config
if ($LASTEXITCODE -ne 0) { throw "dotnet restore falhou." }

dotnet test dotnet/McpAzureDevOps.Tests/McpAzureDevOps.Tests.csproj -c Release --no-restore --verbosity minimal
if ($LASTEXITCODE -ne 0) { throw "Testes locais do Azure DevOps falharam." }

Write-Host "OK: 106 ferramentas exercitadas localmente contra HTTP simulado (sem SSO)."
