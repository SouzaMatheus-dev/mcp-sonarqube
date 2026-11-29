using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarQube.McpServer.Clients;

namespace SonarQube.McpServer.Tools;

[McpServerToolType]
public sealed class IssuesTools(ISonarClient client)
{
    [McpServerTool(Name = "sonar_search_issues"), Description("Issues abertas: bug, vulnerabilidade e code smell, com arquivo, linha, severidade, regra, autor e último comentário. Security hotspots ficam em sonar_search_hotspots. Para trecho e comentários, chame sonar_show_issue. Em pull request, use onNewCode true.")]
    public Task<string> SearchIssues(
        [Description("Chave do projeto no SonarQube ou SonarCloud.")] string projectKey,
        [Description("Nome da branch. Não combine com pullRequest.")] string? branch = null,
        [Description("Identificador do pull request. Não combine com branch.")] string? pullRequest = null,
        [Description("BLOCKER, CRITICAL, MAJOR, MINOR ou INFO. Vazio não filtra.")] string[]? severities = null,
        [Description("BUG, VULNERABILITY ou CODE_SMELL. Vazio traz issues abertas. Security hotspot não entra aqui.")] string[]? types = null,
        [Description("Itens por página, de 1 a 100. Padrão 25.")] int pageSize = 25,
        [Description("true limita às issues do código novo (SonarQube 9.5+). Use em pull request.")] bool onNewCode = false,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.SearchIssuesAsync(projectKey, branch, pullRequest, severities, types, pageSize, onNewCode, cancellationToken));

    [McpServerTool(Name = "sonar_show_issue"), Description("Abre uma issue: trecho de código, autor, comentários já feitos e correção da regra. Use a key de sonar_search_issues. Leia o comentário antes de reabrir falso positivo. Leitura apenas.")]
    public Task<string> ShowIssue(
        [Description("Key da issue.")] string issueKey,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.GetIssueAsync(issueKey, cancellationToken));
}
