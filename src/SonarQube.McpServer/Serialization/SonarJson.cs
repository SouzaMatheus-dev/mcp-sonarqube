using System.Text.Json;
using System.Text.Json.Serialization;

namespace SonarQube.McpServer.Serialization;

public static class SonarJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };

    public static string Of(object value) => JsonSerializer.Serialize(value, Options);

    public static string Error(string message) => Of(new { erro = message });
}
