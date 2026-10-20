using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SonarQube.McpServer.Clients;
using SonarQube.McpServer.Configuration;
using SonarQube.McpServer.Tools;

var options = SonarOptions.FromEnvironment();

var builder = Host.CreateEmptyApplicationBuilder(settings: null);

builder.Logging.AddConsole(console =>
{
    console.LogToStandardErrorThreshold = LogLevel.Trace;
});
builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Warning);

builder.Services.AddSingleton(options);
builder.Services.AddHttpClient<ISonarClient, SonarClient>((_, client) =>
    {
        client.BaseAddress = options.BaseUri;
        client.Timeout = TimeSpan.FromSeconds(30);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SonarQube.McpServer/0.1.0");
    })
    .ConfigurePrimaryHttpMessageHandler(() =>
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };
        if (options.SkipTlsVerify)
        {
            handler.SslOptions.RemoteCertificateValidationCallback = static (_, _, _, _) => true;
        }

        return handler;
    });

builder.Services.AddSingleton<ConnectionTools>();
builder.Services.AddSingleton<ProjectTools>();
builder.Services.AddSingleton<QualityGateTools>();
builder.Services.AddSingleton<MeasuresTools>();
builder.Services.AddSingleton<IssuesTools>();
builder.Services.AddSingleton<ExclusionsTools>();
builder.Services.AddSingleton<BranchTools>();
builder.Services
    .AddMcpServer(mcp =>
    {
        mcp.ServerInstructions =
            "Servidor MCP somente leitura para SonarQube Server e SonarCloud. " +
            "Comece por sonar_validar_conexao. Se a projectKey não for conhecida, chame sonar_search_projects. " +
            "Depois use sonar_get_quality_gate, sonar_get_measures, sonar_search_issues, sonar_check_exclusions e sonar_list_branches. " +
            "Não peça o token e não o repita: ele fica só em SONARQUBE_TOKEN. " +
            "Branch e pull request não podem ir juntos. " +
            "Para issues cirúrgicas, filtre severities BLOCKER e CRITICAL. " +
            "Este servidor não altera Quality Gate, não resolve issue e não grava exclusão.";
    })
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();
