using System.ComponentModel;
using ModelContextProtocol.Server;
using SonarQube.McpServer.Clients;

namespace SonarQube.McpServer.Tools;

[McpServerToolType]
public sealed class RuleTools(ISonarClient client)
{
    [McpServerTool(Name = "sonar_show_rule"), Description("Explica uma regra do Sonar: causa, como avaliar e como corrigir. Passe a rule key da issue ou do hotspot, como csharpsquid:S2259. Use o texto para orientar o dev no arquivo e na linha. Leitura apenas.")]
    public Task<string> ShowRule(
        [Description("Key da regra, como csharpsquid:S2259.")] string ruleKey,
        CancellationToken cancellationToken = default) =>
        ToolResults.Run(() => client.GetRuleAsync(ruleKey, cancellationToken));
}
