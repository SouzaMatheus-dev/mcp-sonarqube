using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarQube.McpServer.Clients;

namespace SonarQube.McpServer.Tools;

[McpServerToolType]
public sealed class MeasuresTools(ISonarClient client)
{
    [McpServerTool(Name = "sonar_get_measures"), Description("Métricas de cobertura, confiabilidade, segurança, hotspots, duplicação e dívida técnica. Sem metricKeys, devolve cobertura, ratings, hotspots por revisar, revisão de segurança, dívida, duplicação, code smells, bugs e vulnerabilidades, no código novo e no total.")]
    public Task<string> GetMeasures(
        [Description("Chave do projeto no SonarQube ou SonarCloud.")] string projectKey,
        [Description("Nome da branch. Não combine com pullRequest.")] string? branch = null,
        [Description("Identificador do pull request. Não combine com branch.")] string? pullRequest = null,
        [Description("Métricas Sonar. Vazio usa o conjunto padrão de cobertura, ratings, dívida e duplicação.")] string[]? metricKeys = null,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.GetMeasuresAsync(projectKey, branch, pullRequest, metricKeys, cancellationToken));
}
