using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarQube.McpServer.Clients;

namespace SonarQube.McpServer.Tools;

[McpServerToolType]
public sealed class IssuesTools(ISonarClient client)
{
    [McpServerTool(Name = "sonar_search_issues"), Description("Issues abertas e security hotspots ainda não revisados. Cada item traz arquivo, linha, severidade, regra e débito. Para uma lista cirúrgica, filtre severities BLOCKER e CRITICAL.")]
    public Task<string> SearchIssues(
        [Description("Chave do projeto no SonarQube ou SonarCloud.")] string projectKey,
        [Description("Nome da branch. Não combine com pullRequest.")] string? branch = null,
        [Description("Identificador do pull request. Não combine com branch.")] string? pullRequest = null,
        [Description("BLOCKER, CRITICAL, MAJOR, MINOR ou INFO. Vazio não filtra.")] string[]? severities = null,
        [Description("BUG, VULNERABILITY, CODE_SMELL ou SECURITY_HOTSPOT. Vazio traz issues abertas. SECURITY_HOTSPOT consulta hotspots TO_REVIEW.")] string[]? types = null,
        [Description("Itens por página, de 1 a 100. Padrão 25.")] int pageSize = 25,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.SearchIssuesAsync(projectKey, branch, pullRequest, severities, types, pageSize, cancellationToken));
}
