using System.Reflection;
using ModelContextProtocol.Server;

namespace SonarQube.McpServer.Tests;

public class PackageReadmeTests
{
    [Fact]
    public void ReadmeDoPacoteCitaCadaFerramenta()
    {
        var readmePath = Path.Combine(AppContext.BaseDirectory, "README.md");
        var readme = File.ReadAllText(readmePath);
        var names = typeof(SonarQube.McpServer.Tools.ConnectionTools).Assembly
            .GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>())
            .Select(attribute => attribute?.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Cast<string>()
            .Distinct()
            .ToList();

        Assert.NotEmpty(names);
        var missing = names.Where(name => !readme.Contains(name, StringComparison.Ordinal)).ToList();
        Assert.True(missing.Count == 0, "README.md do pacote não cita: " + string.Join(", ", missing));
    }
}
