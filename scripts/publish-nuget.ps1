param(
    [Parameter(Mandatory = $true)]
    [string]$ApiKey,
    [string]$Version = "0.3.0",
    [string]$Project = "dotnet/McpAzureDevOps/McpAzureDevOps.csproj",
    [string]$Output = "dotnet/nupkg"
)

$ErrorActionPreference = "Stop"
dotnet pack $Project -c Release -o $Output /p:Version=$Version
$nupkg = Join-Path $Output "McpAzureDevOps.$Version.nupkg"
if (-not (Test-Path $nupkg)) { throw "Pacote nao encontrado: $nupkg" }
dotnet nuget push $nupkg --source https://api.nuget.org/v3/index.json --api-key $ApiKey --skip-duplicate
Write-Host "Publicado: https://www.nuget.org/packages/McpAzureDevOps/$Version"
