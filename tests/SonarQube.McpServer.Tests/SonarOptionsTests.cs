using SonarQube.McpServer.Clients;
using SonarQube.McpServer.Configuration;

namespace SonarQube.McpServer.Tests;

[CollectionDefinition("Environment", DisableParallelization = true)]
public sealed class EnvironmentCollection;

[Collection("Environment")]
public class SonarOptionsTests
{
    [Fact]
    public void HostPadraoELocalhost()
    {
        using var _ = new EnvScope();
        var options = SonarOptions.FromEnvironment();
        Assert.Equal("http://localhost:9000", options.HostUrl);
        Assert.Equal(SonarAuthScheme.Basic, options.AuthScheme);
        Assert.Null(options.Token);
        Assert.False(options.IsSonarCloud);
    }

    [Fact]
    public void VariavelCurtaEntraQuandoALongaEstaVazia()
    {
        using var scope = new EnvScope();
        scope.Set("SONAR_HOST_URL", "https://sonar.example.com");
        scope.Set("SONAR_TOKEN", "alias-token");
        scope.Set("SONAR_ORGANIZATION", "acme");
        scope.Set("SONARQUBE_AUTH", "bearer");
        scope.Set("SONARQUBE_SKIP_TLS_VERIFY", "true");

        var options = SonarOptions.FromEnvironment();

        Assert.Equal("https://sonar.example.com", options.HostUrl);
        Assert.Equal("alias-token", options.Token);
        Assert.Equal("acme", options.Organization);
        Assert.Equal(SonarAuthScheme.Bearer, options.AuthScheme);
        Assert.True(options.SkipTlsVerify);
        Assert.False(options.IsSonarCloud);
    }

    [Fact]
    public void VariavelLongaGanhaDaCurta()
    {
        using var scope = new EnvScope();
        scope.Set("SONARQUBE_HOST_URL", "https://sonarcloud.io");
        scope.Set("SONAR_HOST_URL", "http://localhost:9000");
        scope.Set("SONARQUBE_TOKEN", "principal");
        scope.Set("SONAR_TOKEN", "secundario");

        var options = SonarOptions.FromEnvironment();

        Assert.Equal("https://sonarcloud.io", options.HostUrl);
        Assert.Equal("principal", options.Token);
        Assert.True(options.IsSonarCloud);
    }

    [Fact]
    public void UrlInvalidaFalhaSemUsarARede()
    {
        var error = Assert.Throws<SonarException>(() => SonarOptions.Create("localhost:9000"));
        Assert.Contains("SONARQUBE_HOST_URL", error.Message);
    }

    [Fact]
    public void UserInfoSaiDaUrl()
    {
        var options = SonarOptions.Create("http://segredo:senha@localhost:9000/sonar/");
        Assert.Equal("http://localhost:9000/sonar", options.HostUrl);
        Assert.DoesNotContain("segredo", options.BaseUri.ToString());
        Assert.DoesNotContain("senha", options.BaseUri.ToString());
    }

    [Fact]
    public void RedacaoRemoveTokenEBasic()
    {
        const string token = "sqp_super-secreto";
        var basic = Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes(token + ":"));
        var redacted = SonarOptions.Redact($"falha {token} header {basic}", token);
        Assert.DoesNotContain(token, redacted);
        Assert.DoesNotContain(basic, redacted);
        Assert.Contains("[token omitido]", redacted);
    }

    [Fact]
    public void AuthDesconhecidoFalha()
    {
        using var scope = new EnvScope();
        scope.Set("SONARQUBE_AUTH", "ntlm");
        var error = Assert.Throws<SonarException>(SonarOptions.FromEnvironment);
        Assert.Contains("basic ou bearer", error.Message);
    }

    private sealed class EnvScope : IDisposable
    {
        private static readonly string[] Names =
        [
            "SONARQUBE_HOST_URL",
            "SONAR_HOST_URL",
            "SONARQUBE_TOKEN",
            "SONAR_TOKEN",
            "SONARQUBE_ORGANIZATION",
            "SONAR_ORGANIZATION",
            "SONARQUBE_AUTH",
            "SONAR_AUTH",
            "SONARQUBE_SKIP_TLS_VERIFY",
            "SONAR_SKIP_TLS_VERIFY",
        ];

        private readonly Dictionary<string, string?> _previous = new(StringComparer.Ordinal);

        public EnvScope()
        {
            foreach (var name in Names)
            {
                _previous[name] = Environment.GetEnvironmentVariable(name);
                Environment.SetEnvironmentVariable(name, null);
            }
        }

        public void Set(string name, string value) => Environment.SetEnvironmentVariable(name, value);

        public void Dispose()
        {
            foreach (var pair in _previous)
            {
                Environment.SetEnvironmentVariable(pair.Key, pair.Value);
            }
        }
    }
}
