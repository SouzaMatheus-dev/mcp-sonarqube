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

    [McpServerTool(Name = "sonar_arquivos_do_gate"), Description("Arquivos que puxam cobertura para baixo ou duplicação para cima. Use a métrica da condição fora do limite, como new_coverage ou new_duplicated_lines_density. Cada arquivo traz o valor e, quando houver, linhas descobertas ou duplicadas.")]
    public Task<string> ArquivosDoGate(
        [Description("Chave do projeto ou da Application no SonarQube ou SonarCloud.")] string projectKey,
        [Description("Nome da branch. Não combine com pullRequest.")] string? branch = null,
        [Description("Identificador do pull request. Não combine com branch.")] string? pullRequest = null,
        [Description("coverage, new_coverage, uncovered_lines, new_uncovered_lines, duplicated_lines_density ou new_duplicated_lines_density. Padrão new_coverage.")] string? metric = null,
        [Description("Arquivos devolvidos, de 1 a 20. Padrão 8.")] int pageSize = 8,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.ListGateFilesAsync(projectKey, branch, pullRequest, metric, pageSize, cancellationToken));
}
