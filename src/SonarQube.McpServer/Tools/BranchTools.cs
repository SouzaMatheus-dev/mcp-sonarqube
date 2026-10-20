using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarQube.McpServer.Clients;

namespace SonarQube.McpServer.Tools;

[McpServerToolType]
public sealed class BranchTools(ISonarClient client)
{
    [McpServerTool(Name = "sonar_list_branches"), Description("Lista branches e pull requests já analisados, com Quality Gate e data da última análise. No Community Edition a API de branch não existe e a resposta explica isso.")]
    public Task<string> ListBranches(
        [Description("Chave do projeto no SonarQube ou SonarCloud.")] string projectKey,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.ListBranchesAsync(projectKey, cancellationToken));
}
