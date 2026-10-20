using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarQube.McpServer.Clients;

namespace SonarQube.McpServer.Tools;

[McpServerToolType]
public sealed class ExclusionsTools(ISonarClient client)
{
    [McpServerTool(Name = "sonar_check_exclusions"), Description("Audita sonar.coverage.exclusions e sonar.exclusions do projeto. Marca padrões amplos que podem esconder código de negócio da cobertura ou da análise.")]
    public Task<string> CheckExclusions(
        [Description("Chave do projeto no SonarQube ou SonarCloud.")] string projectKey,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.CheckExclusionsAsync(projectKey, cancellationToken));
}
