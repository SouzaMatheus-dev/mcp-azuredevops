using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using McpAzureDevOps.Auth;
using McpAzureDevOps.Services;
using McpAzureDevOps.Tools;

var builder = Host.CreateEmptyApplicationBuilder(settings: null);

builder.Logging.AddConsole(options =>
{
    options.LogToStandardErrorThreshold = LogLevel.Trace;
});

builder.Services.AddSingleton<McpConfig>();
builder.Services.AddSingleton<HostAllowList>();
builder.Services.AddSingleton<MutationGuard>();
builder.Services.AddSingleton<ITokenProvider>(sp => TokenProviderFactory.Create(sp.GetRequiredService<McpConfig>()));
builder.Services.AddSingleton<AzureDevOpsClient>();
builder.Services.AddSingleton<AdvSecTools>();
builder.Services.AddSingleton<CoreTools>();
builder.Services.AddSingleton<PipelinesTools>();
builder.Services.AddSingleton<RepoTools>();
builder.Services.AddSingleton<SearchTools>();
builder.Services.AddSingleton<TestPlanTools>();
builder.Services.AddSingleton<WikiTools>();
builder.Services.AddSingleton<WitTools>();
builder.Services.AddSingleton<WorkTools>();
builder.Services.AddSingleton<FlowTools>();
builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInstructions =
            "Especialista em Azure DevOps corporativo. Use SSO Entra ID (Services) ou Windows Integrated (Server). " +
            "Crie work items, PRs, wikis, branches e pipelines com a identidade SSO. " +
            "AZDO_ENABLE_WRITES=false deixa o servidor somente leitura. " +
            "Comece por core_list_projects e core_list_project_teams. " +
            "Não invente IDs: descubra projetos, repositórios, pipelines e work items pelas ferramentas de listagem.";
    })
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();
