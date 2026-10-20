namespace SonarQube.McpServer.Clients;

public sealed class SonarException : Exception
{
    public SonarException(string message, int? statusCode = null)
        : base(message)
    {
        StatusCode = statusCode;
    }

    public int? StatusCode { get; }
}
