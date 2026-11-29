using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarQube.McpServer.Clients;

namespace SonarQube.McpServer.Tools;

[McpServerToolType]
public sealed class HotspotTools(ISonarClient client)
{
    [McpServerTool(Name = "sonar_search_hotspots"), Description("Lista security hotspots de um projeto ou de uma Application do Sonar. Esta lista não vem em sonar_search_issues. Padrão: status TO_REVIEW. Cada item traz probabilidade HIGH, MEDIUM ou LOW, categoria, arquivo, linha e regra. Para risco e correção, chame sonar_show_hotspot.")]
    public Task<string> SearchHotspots(
        [Description("Chave do projeto ou da Application no SonarQube ou SonarCloud.")] string projectKey,
        [Description("Nome da branch. Não combine com pullRequest.")] string? branch = null,
        [Description("Identificador do pull request. Não combine com branch.")] string? pullRequest = null,
        [Description("TO_REVIEW, REVIEWED ou ALL. Padrão TO_REVIEW.")] string? status = "TO_REVIEW",
        [Description("FIXED, SAFE ou ACKNOWLEDGED. Só com status REVIEWED. ACKNOWLEDGED existe nas versões recentes.")] string? resolution = null,
        [Description("Categoria securityCategory, como sql-injection ou xss. Vazio não filtra.")] string? category = null,
        [Description("true limita aos hotspots do código novo (SonarQube 9.5+). Use em pull request.")] bool onNewCode = false,
        [Description("Caminho do arquivo, como src/Pedido.cs. Vazio não filtra.")] string? file = null,
        [Description("HIGH, MEDIUM ou LOW. Vazio não filtra. O filtro vale para a página pedida.")] string[]? probabilities = null,
        [Description("Página, começando em 1.")] int page = 1,
        [Description("Itens por página, de 1 a 100. Padrão 25.")] int pageSize = 25,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.SearchHotspotsAsync(
            projectKey,
            branch,
            pullRequest,
            status,
            resolution,
            category,
            onNewCode,
            file,
            probabilities,
            page,
            pageSize,
            cancellationToken));

    [McpServerTool(Name = "sonar_show_hotspot"), Description("Abre um security hotspot: risco, como avaliar, correção e trecho de código. Use a key de sonar_search_hotspots. Leitura apenas: não muda o status.")]
    public Task<string> ShowHotspot(
        [Description("Key do security hotspot.")] string hotspotKey,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.GetHotspotAsync(hotspotKey, cancellationToken));
}
