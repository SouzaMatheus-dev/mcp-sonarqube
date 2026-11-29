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
        client.DefaultRequestHeaders.UserAgent.ParseAdd("SonarQube.McpServer/0.3.0");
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
builder.Services.AddSingleton<HotspotTools>();
builder.Services.AddSingleton<RuleTools>();
builder.Services.AddSingleton<ReviewTools>();
builder.Services.AddSingleton<ExclusionsTools>();
builder.Services.AddSingleton<BranchTools>();
builder.Services
    .AddMcpServer(mcp =>
    {
        mcp.ServerInstructions =
            "Servidor MCP somente leitura de SonarQube Server e SonarCloud. " +
            "Você orienta o desenvolvedor: diga o que bloqueia, o que revisar e o próximo passo. " +
            "Não peça o token e não o repita. Não altere Quality Gate, não mude status de hotspot e não resolva issue. " +
            "Branch e pull request não vão juntos. " +
            "Fluxo: sonar_validar_conexao; se faltar projectKey, sonar_search_projects; " +
            "para revisar uma aplicação ou um pull request, comece por sonar_orientar_revisao e passe headRevision com o commit da ponta. Siga proximosPassos. " +
            "Veredito Análise desatualizada: espere o scanner desta ponta. Não libere o merge em cima do número antigo. " +
            "Security hotspots: sonar_search_hotspots (padrão TO_REVIEW) e sonar_show_hotspot para risco e correção. " +
            "Hotspot HIGH em TO_REVIEW é prioridade de segurança mesmo com Quality Gate verde. " +
            "Bug, vulnerabilidade e code smell: sonar_search_issues, sonar_show_issue para trecho, autor e comentário, e sonar_show_rule para a correção. " +
            "Cobertura ou duplicação fora do limite: os arquivos estão em arquivos e em sonar_arquivos_do_gate. " +
            "Quality Gate FAILED bloqueia o merge quando a análise está atual. Corrija as condições fora do limite antes de code smell antigo. " +
            "Vulnerabilidade e security hotspot são consultas diferentes.";
    })
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();
