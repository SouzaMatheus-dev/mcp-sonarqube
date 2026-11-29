using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarQube.McpServer.Clients;

namespace SonarQube.McpServer.Tools;

[McpServerToolType]
public sealed class ReviewTools(ISonarClient client)
{
    [McpServerTool(Name = "sonar_orientar_revisao"), Description("Orientação antes do merge. Confere se a análise é desta ponta, lê o período de código novo, Quality Gate, arquivos que derrubam cobertura ou duplicação, security hotspots, issues Blocker/Critical e regras silenciadas. Veredito Análise desatualizada impede liberar o merge. Siga proximosPassos. Não altera o Sonar.")]
    public Task<string> OrientarRevisao(
        [Description("Chave do projeto ou da Application no SonarQube ou SonarCloud.")] string projectKey,
        [Description("Nome da branch. Não combine com pullRequest.")] string? branch = null,
        [Description("Identificador do pull request. Não combine com branch.")] string? pullRequest = null,
        [Description("Commit da ponta do pull request ou da branch. Se diferir do commit analisado, o veredito fica Análise desatualizada.")] string? headRevision = null,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.ReviewAsync(projectKey, branch, pullRequest, headRevision, cancellationToken));

    [McpServerTool(Name = "sonar_status_analise"), Description("Estado da última análise do scanner neste projeto, branch ou pull request. EM_ANDAMENTO, FALHOU e DESATUALIZADA significam que o Quality Gate não é desta ponta.")]
    public Task<string> StatusAnalise(
        [Description("Chave do projeto ou da Application no SonarQube ou SonarCloud.")] string projectKey,
        [Description("Nome da branch. Não combine com pullRequest.")] string? branch = null,
        [Description("Identificador do pull request. Não combine com branch.")] string? pullRequest = null,
        [Description("Commit da ponta. Vazio só informa o commit analisado.")] string? headRevision = null,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.GetScannerAsync(projectKey, branch, pullRequest, headRevision, cancellationToken));

    [McpServerTool(Name = "sonar_periodo_codigo_novo"), Description("Explica o que o Sonar considera código novo. Em pull request, o código novo é o diff. Na branch, pode ser a versão anterior, uma janela de dias ou uma branch de referência.")]
    public Task<string> PeriodoCodigoNovo(
        [Description("Chave do projeto ou da Application no SonarQube ou SonarCloud.")] string projectKey,
        [Description("Nome da branch. Não combine com pullRequest.")] string? branch = null,
        [Description("Identificador do pull request. Não combine com branch.")] string? pullRequest = null,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.GetNewCodePeriodAsync(projectKey, branch, pullRequest, cancellationToken));
}
