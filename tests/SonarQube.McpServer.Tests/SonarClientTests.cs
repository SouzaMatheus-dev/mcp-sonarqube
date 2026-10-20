using System.Net;
using System.Text;
using SonarQube.McpServer.Clients;
using SonarQube.McpServer.Configuration;

namespace SonarQube.McpServer.Tests;

public class SonarClientTests
{
    [Fact]
    public async Task QualityGateMapeiaErrorParaFailed()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""
            {
              "projectStatus": {
                "status": "ERROR",
                "conditions": [
                  {
                    "status": "ERROR",
                    "metricKey": "new_coverage",
                    "comparator": "LT",
                    "errorThreshold": "80",
                    "actualValue": "62.5"
                  },
                  {
                    "status": "OK",
                    "metricKey": "new_bugs",
                    "comparator": "GT",
                    "errorThreshold": "0",
                    "actualValue": "0"
                  }
                ]
              }
            }
            """);

        var report = await Client(handler).GetQualityGateAsync("pagamentos", "main", null, CancellationToken.None);

        Assert.Equal("FAILED", report.Status);
        Assert.Equal("ERROR", report.SonarStatus);
        Assert.Single(report.FailedConditions);
        Assert.Equal("new_coverage", report.FailedConditions[0].Metric);
        Assert.Equal("62.5", report.FailedConditions[0].Actual);
        Assert.Equal("80", report.FailedConditions[0].Threshold);
        Assert.Contains("projectKey=pagamentos", handler.Requests[0].Uri);
        Assert.Contains("branch=main", handler.Requests[0].Uri);
        Assert.DoesNotContain("token-de-teste", handler.Requests[0].Uri);
    }

    [Fact]
    public async Task BasicAuthUsaTokenComoUsuarioESenhaVazia()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""{"projectStatus":{"status":"OK","conditions":[]}}""");

        await Client(handler).GetQualityGateAsync("app", null, null, CancellationToken.None);

        var expected = Convert.ToBase64String(Encoding.ASCII.GetBytes("token-de-teste:"));
        Assert.Equal("Basic " + expected, handler.Requests[0].Authorization);
    }

    [Fact]
    public async Task BearerNaoVaiNaQuery()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""{"projectStatus":{"status":"WARN","conditions":[]}}""");
        var options = SonarOptions.Create("https://sonarcloud.io", "bearer-secreto", "acme", SonarAuthScheme.Bearer);

        var report = await Client(handler, options).GetQualityGateAsync("app", null, "42", CancellationToken.None);

        Assert.Equal("WARN", report.Status);
        Assert.Equal("Bearer bearer-secreto", handler.Requests[0].Authorization);
        Assert.DoesNotContain("bearer-secreto", handler.Requests[0].Uri);
        Assert.Contains("pullRequest=42", handler.Requests[0].Uri);
        Assert.DoesNotContain("organization", handler.Requests[0].Uri);
    }

    [Fact]
    public async Task MedidasLeemPeriodoERating()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""
            {
              "component": {
                "key": "app",
                "measures": [
                  { "metric": "coverage", "value": "81.2" },
                  { "metric": "new_coverage", "period": { "index": 1, "value": "70.0" } },
                  { "metric": "reliability_rating", "value": "1.0" },
                  { "metric": "sqale_index", "value": "90" }
                ]
              }
            }
            """);

        var report = await Client(handler).GetMeasuresAsync("app", null, null, null, CancellationToken.None);
        var coverage = Assert.Single(report.Measures, item => item.Metric == "coverage");
        var fresh = Assert.Single(report.Measures, item => item.Metric == "new_coverage");
        var rating = Assert.Single(report.Measures, item => item.Metric == "reliability_rating");
        var debt = Assert.Single(report.Measures, item => item.Metric == "sqale_index");

        Assert.Equal("81.2%", coverage.Display);
        Assert.True(fresh.OnNewCode);
        Assert.Equal("70.0%", fresh.Display);
        Assert.Equal("A (1.0)", rating.Display);
        Assert.Equal("1h 30min", debt.Display);
        Assert.Contains("metricKeys=", handler.Requests[0].Uri);
        Assert.Contains("new_coverage", Uri.UnescapeDataString(handler.Requests[0].Uri));
        Assert.Contains("bugs", report.Missing);
    }

    [Fact]
    public async Task IssuesTrazemArquivoLinhaESeveridade()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""
            {
              "total": 1,
              "issues": [
                {
                  "key": "AX1",
                  "type": "BUG",
                  "severity": "BLOCKER",
                  "message": "Null reference",
                  "component": "app:src/Pedido.cs",
                  "line": 18,
                  "rule": "csharpsquid:S2259",
                  "debt": "15min",
                  "status": "OPEN"
                }
              ]
            }
            """);

        var report = await Client(handler).SearchIssuesAsync(
            "app",
            null,
            null,
            ["blocker"],
            ["bug"],
            25,
            CancellationToken.None);

        var issue = Assert.Single(report.Issues);
        Assert.Equal("src/Pedido.cs", issue.File);
        Assert.Equal(18, issue.Line);
        Assert.Equal("BLOCKER", issue.Severity);
        Assert.Equal("15min", issue.Debt);
        Assert.Contains("severities=BLOCKER", handler.Requests[0].Uri);
        Assert.Contains("types=BUG", handler.Requests[0].Uri);
        Assert.Contains("resolved=false", handler.Requests[0].Uri);
        Assert.DoesNotContain("hotspots", handler.Requests[0].Uri);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task HotspotAltoViraCritical()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""
            {
              "paging": { "total": 1 },
              "hotspots": [
                {
                  "key": "HS1",
                  "component": "app:src/Sql.cs",
                  "vulnerabilityProbability": "HIGH",
                  "message": "SQL injection",
                  "line": 9,
                  "ruleKey": "roslyn:S2077",
                  "status": "TO_REVIEW"
                }
              ]
            }
            """);

        var report = await Client(handler).SearchIssuesAsync(
            "app",
            null,
            null,
            ["CRITICAL"],
            ["SECURITY_HOTSPOT"],
            10,
            CancellationToken.None);

        var hotspot = Assert.Single(report.Issues);
        Assert.Equal("SECURITY_HOTSPOT", hotspot.Type);
        Assert.Equal("CRITICAL", hotspot.Severity);
        Assert.Equal("src/Sql.cs", hotspot.File);
        Assert.Contains("/api/hotspots/search", handler.Requests[0].Uri);
    }

    [Fact]
    public async Task ExclusaoAmplaEMarcada()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""
            {
              "settings": [
                {
                  "key": "sonar.coverage.exclusions",
                  "value": "**/*.cs,**/generated/**",
                  "inherited": true
                }
              ]
            }
            """);

        var report = await Client(handler).CheckExclusionsAsync("app", CancellationToken.None);
        var coverage = Assert.Single(report.Settings, item => item.Key == "sonar.coverage.exclusions");
        Assert.True(coverage.Inherited);
        Assert.Contains(coverage.Patterns, item => item.Pattern == "**/*.cs" && item.Broad);
        Assert.Contains(coverage.Patterns, item => item.Pattern == "**/generated/**" && !item.Broad);
        Assert.Contains("amplo", report.Resumo);
        var analysis = Assert.Single(report.Settings, item => item.Key == "sonar.exclusions");
        Assert.Empty(analysis.Patterns);
    }

    [Fact]
    public async Task CommunityEditionExplicaBranchIndisponivel()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""{"errors":[{"msg":"Component app not found or branch support requires Developer Edition"}]}""", HttpStatusCode.BadRequest);
        handler.Enqueue("""{"errors":[{"msg":"Pull request support requires Developer Edition"}]}""", HttpStatusCode.NotFound);

        var report = await Client(handler).ListBranchesAsync("app", CancellationToken.None);

        Assert.Empty(report.Branches);
        Assert.Empty(report.PullRequests);
        Assert.NotNull(report.Aviso);
        Assert.Contains("Developer", report.Resumo);
        Assert.DoesNotContain("token-de-teste", report.Aviso);
    }

    [Fact]
    public async Task BranchEPullRequestJuntosNaoChamamARede()
    {
        var handler = new QueueHandler();
        var error = await Assert.ThrowsAsync<SonarException>(() =>
            Client(handler).GetQualityGateAsync("app", "main", "10", CancellationToken.None));

        Assert.Contains("não os dois", error.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task TokenAusenteNaoChamaARede()
    {
        var handler = new QueueHandler();
        var options = SonarOptions.Create("http://localhost:9000");
        var error = await Assert.ThrowsAsync<SonarException>(() =>
            Client(handler, options).GetMeasuresAsync("app", null, null, null, CancellationToken.None));

        Assert.Contains("SONARQUBE_TOKEN", error.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ErroNaoDevolveOToken()
    {
        const string token = "sqp_super-secreto";
        var handler = new QueueHandler();
        handler.Enqueue($"{{\"errors\":[{{\"msg\":\"credencial {token} recusada\"}}]}}", HttpStatusCode.Unauthorized);
        var options = SonarOptions.Create("http://localhost:9000", token);

        var error = await Assert.ThrowsAsync<SonarException>(() =>
            Client(handler, options).GetQualityGateAsync("app", null, null, CancellationToken.None));

        Assert.Equal(401, error.StatusCode);
        Assert.DoesNotContain(token, error.Message);
        Assert.Contains("[token omitido]", error.Message);
        Assert.Contains("user token", error.Message);
    }

    [Fact]
    public async Task SonarCloudSemOrganizacaoNaoBuscaProjeto()
    {
        var handler = new QueueHandler();
        var options = SonarOptions.Create("https://sonarcloud.io", "token-de-teste");
        var error = await Assert.ThrowsAsync<SonarException>(() =>
            Client(handler, options).SearchProjectsAsync("pag", 20, CancellationToken.None));

        Assert.Contains("SONARQUBE_ORGANIZATION", error.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task BuscaDeProjetoMandaOrganizacaoNoSonarCloud()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""
            {
              "paging": { "total": 1 },
              "components": [ { "key": "acme_pagamentos", "name": "Pagamentos" } ]
            }
            """);
        var options = SonarOptions.Create("https://sonarcloud.io", "token-de-teste", "acme");

        var report = await Client(handler, options).SearchProjectsAsync("pag", 20, CancellationToken.None);

        var project = Assert.Single(report.Projects);
        Assert.Equal("acme_pagamentos", project.Key);
        Assert.Contains("organization=acme", handler.Requests[0].Uri);
        Assert.Contains("qualifiers=TRK", handler.Requests[0].Uri);
    }

    [Fact]
    public async Task SeveridadeInvalidaNaoChamaARede()
    {
        var handler = new QueueHandler();
        var error = await Assert.ThrowsAsync<SonarException>(() =>
            Client(handler).SearchIssuesAsync("app", null, null, ["urgente"], null, 25, CancellationToken.None));

        Assert.Contains("Valor inválido para Severidade", error.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ValidarConexaoNaoEcoaOToken()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""{"status":"UP","version":"10.6.0"}""");
        handler.Enqueue("""{"valid":true}""");

        var report = await Client(handler).ValidateAsync(CancellationToken.None);

        Assert.True(report.Authenticated);
        Assert.Equal("UP", report.SystemStatus);
        Assert.Equal("10.6.0", report.Version);
        Assert.DoesNotContain("token-de-teste", report.Resumo);
        Assert.Equal("basic", report.Auth);
    }

    private static SonarClient Client(QueueHandler handler, SonarOptions? options = null)
    {
        options ??= SonarOptions.Create("http://localhost:9000", "token-de-teste");
        var http = new HttpClient(handler) { BaseAddress = options.BaseUri };
        return new SonarClient(http, options);
    }
}
