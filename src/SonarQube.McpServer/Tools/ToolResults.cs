using SonarQube.McpServer.Clients;
using SonarQube.McpServer.Serialization;

namespace SonarQube.McpServer.Tools;

internal static class ToolResults
{
    public static async Task<string> Run<T>(Func<Task<T>> action)
    {
        try
        {
            var value = await action().ConfigureAwait(false);
            return SonarJson.Of(value!);
        }
        catch (SonarException ex)
        {
            return SonarJson.Error(ex.Message);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return SonarJson.Error(
                "Falha inesperada ao consultar o SonarQube. Confira a URL e o token no ambiente do cliente MCP.");
        }
    }
}
