using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarQube.McpServer.Clients;

namespace SonarQube.McpServer.Tools;

[McpServerToolType]
public sealed class QualityGateTools(ISonarClient client)
{
    [McpServerTool(Name = "sonar_get_quality_gate"), Description("Status oficial do Quality Gate (PASSED, FAILED ou WARN) de um projeto, branch ou pull request. Devolve as condições fora do limite com métrica, valor atual e threshold. Condição de security hotspot segue em sonar_search_hotspots, não nas issues.")]
    public Task<string> GetQualityGate(
        [Description("Chave do projeto no SonarQube ou SonarCloud.")] string projectKey,
        [Description("Nome da branch. Não combine com pullRequest.")] string? branch = null,
        [Description("Identificador do pull request. Não combine com branch.")] string? pullRequest = null,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.GetQualityGateAsync(projectKey, branch, pullRequest, cancellationToken));
}
