using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarQube.McpServer.Clients;

namespace SonarQube.McpServer.Tools;

[McpServerToolType]
public sealed class ExclusionsTools(ISonarClient client)
{
    [McpServerTool(Name = "sonar_check_exclusions"), Description("Audita exclusões de cobertura, análise e duplicação, além de regras silenciadas. Marca padrão amplo e regra ignorada que pode esconder código de negócio ou deixar o Quality Gate verde.")]
    public Task<string> CheckExclusions(
        [Description("Chave do projeto no SonarQube ou SonarCloud.")] string projectKey,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.CheckExclusionsAsync(projectKey, cancellationToken));
}
