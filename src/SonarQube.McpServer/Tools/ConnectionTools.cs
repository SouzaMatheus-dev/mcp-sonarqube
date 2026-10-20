using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarQube.McpServer.Clients;

namespace SonarQube.McpServer.Tools;

[McpServerToolType]
public sealed class ConnectionTools(ISonarClient client)
{
    [McpServerTool(Name = "sonar_validar_conexao"), Description("Confere se o host responde e se o token autentica. Não devolve o token. Se falhar, oriente a gerar um user token e colocá-lo só na variável de ambiente.")]
    public Task<string> ValidarConexao(CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.ValidateAsync(cancellationToken));
}
