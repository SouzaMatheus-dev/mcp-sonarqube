using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarQube.McpServer.Clients;

namespace SonarQube.McpServer.Tools;

[McpServerToolType]
public sealed class ReviewTools(ISonarClient client)
{
    [McpServerTool(Name = "sonar_orientar_revisao"), Description("Orientação antes do merge. Lê data da análise, Quality Gate, métricas, security hotspots TO_REVIEW, issues Blocker/Critical e exclusões. Devolve veredito e proximosPassos. Siga esses passos com o dev. Não altera o Sonar.")]
    public Task<string> OrientarRevisao(
        [Description("Chave do projeto ou da Application no SonarQube ou SonarCloud.")] string projectKey,
        [Description("Nome da branch. Não combine com pullRequest.")] string? branch = null,
        [Description("Identificador do pull request. Não combine com branch.")] string? pullRequest = null,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.ReviewAsync(projectKey, branch, pullRequest, cancellationToken));
}
