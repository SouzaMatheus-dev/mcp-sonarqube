using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarQube.McpServer.Clients;

namespace SonarQube.McpServer.Tools;

[McpServerToolType]
public sealed class ProjectTools(ISonarClient client)
{
    [McpServerTool(Name = "sonar_search_projects"), Description("Busca projetos pela chave ou pelo nome. Use antes das outras ferramentas quando a projectKey ainda não for conhecida. No SonarCloud, SONARQUBE_ORGANIZATION é obrigatória.")]
    public Task<string> SearchProjects(
        [Description("Trecho do nome ou da chave. Vazio lista os primeiros projetos visíveis.")] string? query = null,
        [Description("Itens por página, de 1 a 100. Padrão 20.")] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.SearchProjectsAsync(query, pageSize, cancellationToken));
}
