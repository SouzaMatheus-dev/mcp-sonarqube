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
            false,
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
        Assert.Contains("sonar_search_hotspots", report.Aviso);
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
            false,
            CancellationToken.None);

        var hotspot = Assert.Single(report.Issues);
        Assert.Equal("SECURITY_HOTSPOT", hotspot.Type);
        Assert.Equal("CRITICAL", hotspot.Severity);
        Assert.Equal("src/Sql.cs", hotspot.File);
        Assert.Contains("sonar_show_hotspot", report.Aviso);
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
            Client(handler).SearchIssuesAsync("app", null, null, ["urgente"], null, 25, false, CancellationToken.None));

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

    [Fact]
    public async Task IssuesNoCodigoNovoTrazemImpactoEContagem()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""
            {
              "total": 4,
              "facets": [
                { "property": "severities", "values": [ { "val": "BLOCKER", "count": 4 }, { "val": "INFO", "count": 0 } ] },
                { "property": "rules", "values": [ { "val": "csharpsquid:S2259", "count": 3 }, { "val": "csharpsquid:S1481", "count": 1 } ] }
              ],
              "issues": [
                {
                  "key": "AX1",
                  "type": "BUG",
                  "severity": "MAJOR",
                  "message": "Null",
                  "component": "app:src/Pedido.cs",
                  "line": 4,
                  "rule": "csharpsquid:S2259",
                  "impacts": [ { "softwareQuality": "RELIABILITY", "severity": "HIGH" } ]
                }
              ]
            }
            """);

        var report = await Client(handler).SearchIssuesAsync("app", null, "12", null, null, 25, true, CancellationToken.None);

        Assert.True(report.OnNewCode);
        Assert.Contains("Código novo", report.Resumo);
        Assert.Contains("BLOCKER 4", report.Resumo);
        Assert.Contains("inNewCodePeriod=true", handler.Requests[0].Uri);
        Assert.Contains("pullRequest=12", handler.Requests[0].Uri);
        var impact = Assert.Single(Assert.Single(report.Issues).Impacts!);
        Assert.Equal("RELIABILITY", impact.SoftwareQuality);
        Assert.Equal("HIGH", impact.Severity);
        var rules = Assert.Single(report.Facets!, item => item.Property == "rules");
        Assert.Equal("csharpsquid:S2259", rules.Values[0].Value);
    }

    [Fact]
    public async Task HotspotsTrazemProbabilidadeCategoriaEArquivo()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""
            {
              "paging": { "pageIndex": 1, "pageSize": 25, "total": 2 },
              "hotspots": [
                {
                  "key": "HS2",
                  "component": "app:src/Log.cs",
                  "securityCategory": "log-injection",
                  "vulnerabilityProbability": "LOW",
                  "status": "TO_REVIEW",
                  "message": "Log",
                  "line": 3,
                  "ruleKey": "csharpsquid:S5145"
                },
                {
                  "key": "HS1",
                  "component": "app:src/Sql.cs",
                  "securityCategory": "sql-injection",
                  "vulnerabilityProbability": "HIGH",
                  "status": "TO_REVIEW",
                  "message": "SQL",
                  "line": 9,
                  "ruleKey": "csharpsquid:S2077"
                }
              ]
            }
            """);

        var report = await Client(handler).SearchHotspotsAsync(
            "app", null, null, null, null, null, false, null, ["HIGH"], 1, 25, CancellationToken.None);

        var hotspot = Assert.Single(report.Hotspots);
        Assert.Equal("HS1", hotspot.Key);
        Assert.Equal("HIGH", hotspot.Probability);
        Assert.Equal("sql-injection", hotspot.SecurityCategory);
        Assert.Equal("src/Sql.cs", hotspot.File);
        Assert.Equal(2, report.Total);
        Assert.Equal(1, report.High);
        Assert.Contains("injeção de SQL", report.Resumo);
        Assert.Contains("sonar_show_hotspot", report.ProximaAcao);
        Assert.Contains("/api/hotspots/search", handler.Requests[0].Uri);
        Assert.Contains("status=TO_REVIEW", handler.Requests[0].Uri);
        Assert.DoesNotContain("issues/search", handler.Requests[0].Uri);
    }

    [Fact]
    public async Task HotspotsFiltramCategoriaArquivoECodigoNovo()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""{"paging":{"total":0},"hotspots":[]}""");

        await Client(handler).SearchHotspotsAsync(
            "app", null, null, "ALL", null, "xss", true, "src/View.cs", null, 2, 10, CancellationToken.None);

        var uri = Uri.UnescapeDataString(handler.Requests[0].Uri);
        Assert.Contains("sonarsourceSecurity=xss", uri);
        Assert.Contains("files=src/View.cs", uri);
        Assert.Contains("inNewCodePeriod=true", uri);
        Assert.Contains("p=2", uri);
        Assert.Contains("ps=10", uri);
        Assert.DoesNotContain("status=", uri);
    }

    [Fact]
    public async Task ResolucaoDeHotspotSemRevisaoNaoChamaARede()
    {
        var handler = new QueueHandler();
        var error = await Assert.ThrowsAsync<SonarException>(() =>
            Client(handler).SearchHotspotsAsync(
                "app", null, null, "TO_REVIEW", "SAFE", null, false, null, null, 1, 25, CancellationToken.None));

        Assert.Contains("REVIEWED", error.Message);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task HotspotAbertoExplicaRiscoCorrecaoETrecho()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""
            {
              "key": "HS1",
              "component": { "key": "app:src/Sql.cs", "path": "src/Sql.cs" },
              "project": { "key": "app" },
              "rule": {
                "key": "csharpsquid:S2077",
                "name": "SQL formatado",
                "securityCategory": "sql-injection",
                "vulnerabilityProbability": "HIGH",
                "riskDescription": "<p>SQL concatenado.</p>",
                "vulnerabilityDescription": "<p>Entrada do usuário.</p>",
                "fixRecommendations": "<p>Texto antigo.</p>"
              },
              "status": "TO_REVIEW",
              "line": 9,
              "message": "Confira o SQL dinâmico.",
              "flows": [ { "locations": [] } ]
            }
            """);
        handler.Enqueue("""
            {
              "rule": {
                "key": "csharpsquid:S2077",
                "name": "SQL formatado",
                "langName": "C#",
                "descriptionSections": [
                  { "key": "root_cause", "content": "<p>Concatenar SQL <b>mistura</b> dado e comando.</p>" },
                  { "key": "assess_the_problem", "content": "<p>Veja se a entrada vem de fora.</p>" },
                  { "key": "how_to_fix", "content": "<p>Prefira parâmetros.</p>", "context": { "displayName": ".NET" } }
                ]
              }
            }
            """);
        handler.Enqueue("""
            {
              "sources": [
                { "line": 8, "code": "var id = input;" },
                { "line": 9, "code": "var sql = &quot;select * from t where id = &quot; + id;" }
              ]
            }
            """);

        var detail = await Client(handler).GetHotspotAsync("HS1", CancellationToken.None);

        Assert.Equal("src/Sql.cs", detail.File);
        Assert.Equal("HIGH", detail.Probability);
        Assert.Contains("mistura", detail.Risk);
        Assert.DoesNotContain("<p>", detail.Risk);
        Assert.Contains("Prefira parâmetros", detail.HowToFix);
        Assert.Contains(".NET", detail.HowToFix);
        Assert.DoesNotContain("Texto antigo", detail.HowToFix);
        Assert.Contains(">    9 |", detail.Snippet);
        Assert.Contains("select * from t", detail.Snippet);
        Assert.Contains("fluxo de dados", detail.Orientacao);
        Assert.Null(detail.Aviso);
        Assert.Contains("/api/hotspots/show", handler.Requests[0].Uri);
        Assert.Contains("csharpsquid", Uri.UnescapeDataString(handler.Requests[1].Uri));
        Assert.Contains("/api/sources/lines", handler.Requests[2].Uri);
    }

    [Fact]
    public async Task HotspotSemFonteUsaResumoDaRegra()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""
            {
              "key": "HS9",
              "component": { "key": "app:src/Sql.cs", "path": "src/Sql.cs" },
              "project": { "key": "app" },
              "rule": {
                "key": "csharpsquid:S2077",
                "name": "SQL formatado",
                "securityCategory": "sql-injection",
                "vulnerabilityProbability": "MEDIUM",
                "riskDescription": "<p>SQL concatenado permite injeção.</p>",
                "fixRecommendations": "<p>Use comando parametrizado.</p>"
              },
              "status": "TO_REVIEW",
              "line": 4,
              "message": "Confira."
            }
            """);
        handler.Enqueue("""{"errors":[{"msg":"regra indisponível"}]}""", HttpStatusCode.NotFound);
        handler.Enqueue("""{"errors":[{"msg":"fonte indisponível"}]}""", HttpStatusCode.NotFound);

        var detail = await Client(handler).GetHotspotAsync("HS9", CancellationToken.None);

        Assert.Contains("SQL concatenado permite injeção", detail.Risk);
        Assert.Contains("comando parametrizado", detail.HowToFix);
        Assert.Null(detail.Snippet);
        Assert.Contains("trecho de código", detail.Aviso);
        Assert.Contains("descrição atual da regra", detail.Aviso);
    }

    [Fact]
    public async Task RegraExplicaComoCorrigir()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""
            {
              "rule": {
                "key": "csharpsquid:S2259",
                "name": "Referência nula",
                "langName": "C#",
                "type": "BUG",
                "severity": "MAJOR",
                "impacts": [ { "softwareQuality": "RELIABILITY", "severity": "HIGH" } ],
                "descriptionSections": [
                  { "key": "root_cause", "content": "<p>O valor pode ser nulo.</p>" },
                  { "key": "how_to_fix", "content": "<p>Teste o nulo antes de usar.</p>" }
                ]
              }
            }
            """);

        var rule = await Client(handler).GetRuleAsync("csharpsquid:S2259", CancellationToken.None);

        Assert.Equal("C#", rule.Language);
        Assert.Contains("pode ser nulo", rule.Risk);
        Assert.Contains("Teste o nulo", rule.HowToFix);
        Assert.DoesNotContain("<p>", rule.HowToFix);
        Assert.Equal("HIGH", Assert.Single(rule.Impacts).Severity);
        Assert.Contains("arquivo e na linha", rule.Orientacao);
    }

    [Fact]
    public async Task RevisaoBloqueiaQuandoGateEHotspotFalham()
    {
        var handler = new QueueHandler();
        EnqueueReview(
            handler,
            """
            {
              "projectStatus": {
                "status": "ERROR",
                "conditions": [
                  {
                    "status": "ERROR",
                    "metricKey": "new_security_hotspots_reviewed",
                    "comparator": "LT",
                    "errorThreshold": "100",
                    "actualValue": "0.0"
                  }
                ]
              }
            }
            """,
            """
            {
              "paging": { "total": 1 },
              "hotspots": [
                {
                  "key": "HS1",
                  "component": "app:src/Sql.cs",
                  "securityCategory": "sql-injection",
                  "vulnerabilityProbability": "HIGH",
                  "status": "TO_REVIEW",
                  "message": "SQL",
                  "line": 9,
                  "ruleKey": "csharpsquid:S2077"
                }
              ]
            }
            """,
            """
            {
              "total": 1,
              "issues": [
                {
                  "key": "AX1",
                  "type": "VULNERABILITY",
                  "severity": "CRITICAL",
                  "message": "XSS",
                  "component": "app:src/View.cs",
                  "line": 4,
                  "rule": "csharpsquid:S5131",
                  "status": "OPEN"
                }
              ]
            }
            """,
            """{"settings":[{"key":"sonar.coverage.exclusions","values":["**/*.cs"]}]}""");

        var report = await Client(handler).ReviewAsync("app", null, null, null, CancellationToken.None);

        Assert.Equal("Bloqueia o merge", report.Veredito);
        Assert.Contains("2026-11-20", report.Resumo);
        Assert.Contains(report.Bloqueios, item => item.Contains("new_security_hotspots_reviewed") && item.Contains("sonar_search_hotspots"));
        Assert.Contains(report.ProximosPassos, item => item.Contains("sonar_show_hotspot") && item.Contains("HS1"));
        Assert.Contains(report.ProximosPassos, item => item.Contains("sonar_show_rule") && item.Contains("csharpsquid:S5131"));
        Assert.Contains(report.Atencoes, item => item.Contains("**/*.cs"));
        Assert.True(report.HotspotsOnNewCode);
        Assert.True(report.IssuesOnNewCode);
        Assert.Contains("/api/hotspots/search", handler.Requests[6].Uri);
        Assert.Contains("inNewCodePeriod=true", handler.Requests[6].Uri);
        Assert.Contains("inNewCodePeriod=true", handler.Requests[7].Uri);
        Assert.Contains("types=BUG%2CVULNERABILITY", handler.Requests[7].Uri);
        Assert.DoesNotContain("hotspots", handler.Requests[7].Uri);
    }

    [Fact]
    public async Task RevisaoIncompletaQuandoHotspotsFalham()
    {
        var handler = new QueueHandler();
        EnqueueReview(
            handler,
            """{"projectStatus":{"status":"OK","conditions":[]}}""",
            """{"errors":[{"msg":"hotspots indisponíveis"}]}""",
            """{"total":0,"issues":[]}""",
            """{"settings":[]}""",
            HttpStatusCode.BadRequest);

        var report = await Client(handler).ReviewAsync("app", null, null, null, CancellationToken.None);

        Assert.Equal("Diagnóstico incompleto", report.Veredito);
        Assert.Contains(report.Avisos, item => item.Contains("Security hotspots"));
        Assert.Contains(report.ProximosPassos, item => item.Contains("sonar_search_hotspots"));
    }

    [Fact]
    public async Task RevisaoPodeSeguirQuandoNaoHaPendencia()
    {
        var handler = new QueueHandler();
        EnqueueReview(
            handler,
            """{"projectStatus":{"status":"OK","conditions":[]}}""",
            """{"paging":{"total":0},"hotspots":[]}""",
            """{"total":0,"issues":[]}""",
            """{"settings":[]}""");

        var report = await Client(handler).ReviewAsync("app", null, null, null, CancellationToken.None);

        Assert.Equal("Pode seguir", report.Veredito);
        Assert.Equal("ATUAL", report.Analise!.Estado);
        Assert.Contains("versão anterior", report.CodigoNovo!.Resumo);
        Assert.False(report.HotspotsOnNewCode);
        Assert.DoesNotContain("inNewCodePeriod", handler.Requests[6].Uri);
        Assert.Contains(report.ProximosPassos, item => item.Contains("Nada prioritário"));
    }

    [Fact]
    public async Task HotspotPendenteImpedeLiberarOMerge()
    {
        var handler = new QueueHandler();
        EnqueueReview(
            handler,
            """{"projectStatus":{"status":"OK","conditions":[]}}""",
            """
            {
              "paging": { "total": 1 },
              "hotspots": [
                {
                  "key": "HS3",
                  "component": "app:src/Log.cs",
                  "securityCategory": "log-injection",
                  "vulnerabilityProbability": "LOW",
                  "status": "TO_REVIEW",
                  "message": "Log",
                  "line": 2,
                  "ruleKey": "csharpsquid:S5145"
                }
              ]
            }
            """,
            """{"total":0,"issues":[]}""",
            """{"settings":[]}""");

        var report = await Client(handler).ReviewAsync("app", null, null, null, CancellationToken.None);

        Assert.Equal("Revise antes de seguir", report.Veredito);
        Assert.Contains(report.ProximosPassos, item => item.Contains("HS3") && item.Contains("sonar_show_hotspot"));
    }

    [Fact]
    public async Task RevisaoNaoLiberaAnaliseEmAndamento()
    {
        var handler = new QueueHandler();
        EnqueueReview(
            handler,
            """{"projectStatus":{"status":"OK","conditions":[]}}""",
            """{"paging":{"total":0},"hotspots":[]}""",
            """{"total":0,"issues":[]}""",
            """{"settings":[]}""",
            scanner: """{"queue":[{"status":"IN_PROGRESS","pullRequest":"9"}],"current":{"status":"SUCCESS"}}""");

        var report = await Client(handler).ReviewAsync("app", null, "9", null, CancellationToken.None);

        Assert.Equal("Análise desatualizada", report.Veredito);
        Assert.Equal("EM_ANDAMENTO", report.Analise!.Estado);
        Assert.False(report.Analise.Confiavel);
        Assert.Contains(report.ProximosPassos, item => item.Contains("Espere a análise"));
        Assert.Contains("diff", report.CodigoNovo!.Resumo);
    }

    [Fact]
    public async Task RevisaoNaoLiberaCommitDiferente()
    {
        var handler = new QueueHandler();
        EnqueueReview(
            handler,
            """{"projectStatus":{"status":"FAILED","conditions":[]}}""",
            """{"paging":{"total":0},"hotspots":[]}""",
            """{"total":0,"issues":[]}""",
            """{"settings":[]}""");

        var report = await Client(handler).ReviewAsync("app", null, null, "deadbeef", CancellationToken.None);

        Assert.Equal("Análise desatualizada", report.Veredito);
        Assert.Equal("DESATUALIZADA", report.Analise!.Estado);
        Assert.Contains("deadbeef", report.Analise.Resumo);
    }

    [Fact]
    public async Task RevisaoApontaArquivoQueDerrubaCobertura()
    {
        var handler = new QueueHandler();
        EnqueueReview(
            handler,
            """
            {
              "projectStatus": {
                "status": "ERROR",
                "conditions": [
                  {
                    "status": "ERROR",
                    "metricKey": "new_coverage",
                    "comparator": "LT",
                    "errorThreshold": "80",
                    "actualValue": "40"
                  }
                ]
              }
            }
            """,
            """{"paging":{"total":0},"hotspots":[]}""",
            """{"total":0,"issues":[]}""",
            """{"settings":[]}""");
        handler.Enqueue("""
            {
              "components": [
                {
                  "key": "app:src/B.cs",
                  "path": "src/B.cs",
                  "measures": [
                    { "metric": "new_coverage", "period": { "value": "80.0" } },
                    { "metric": "new_uncovered_lines", "period": { "value": "2" } }
                  ]
                },
                {
                  "key": "app:src/A.cs",
                  "path": "src/A.cs",
                  "measures": [
                    { "metric": "new_coverage", "period": { "value": "10.0" } },
                    { "metric": "new_uncovered_lines", "period": { "value": "40" } }
                  ]
                }
              ]
            }
            """);

        var report = await Client(handler).ReviewAsync("app", "main", null, "abc1234", CancellationToken.None);

        Assert.Equal("Bloqueia o merge", report.Veredito);
        Assert.Equal("src/A.cs", report.Arquivos[0].File);
        Assert.Equal("10.0%", report.Arquivos[0].Display);
        Assert.Equal("40 linhas descobertas", report.Arquivos[0].Extra);
        Assert.Contains(report.ProximosPassos, item => item.Contains("src/A.cs"));
        Assert.Contains("metricSort=new_coverage", Uri.UnescapeDataString(handler.Requests[^1].Uri));
        Assert.Contains("asc=true", handler.Requests[^1].Uri);
    }

    [Fact]
    public async Task IssueAbertaTrazTrechoAutorEComentario()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""
            {
              "issues": [
                {
                  "key": "AX1",
                  "type": "BUG",
                  "severity": "BLOCKER",
                  "message": "Null reference",
                  "component": "app:src/Pedido.cs",
                  "project": "app",
                  "line": 18,
                  "rule": "csharpsquid:S2259",
                  "status": "OPEN",
                  "author": "ana",
                  "comments": [
                    { "login": "ana", "markdown": "Falso positivo neste fluxo.", "createdAt": "2026-11-01T00:00:00+0000" }
                  ]
                }
              ]
            }
            """);
        handler.Enqueue("""
            {
              "app:src/Pedido.cs": {
                "sources": [
                  { "line": 18, "code": "pedido.Total.Value" }
                ]
              }
            }
            """);
        handler.Enqueue("""
            {
              "rule": {
                "key": "csharpsquid:S2259",
                "name": "Referência nula",
                "descriptionSections": [
                  { "key": "how_to_fix", "content": "<p>Teste o nulo antes de usar.</p>" }
                ]
              }
            }
            """);

        var detail = await Client(handler).GetIssueAsync("AX1", CancellationToken.None);

        Assert.Equal("ana", detail.Author);
        Assert.Equal("src/Pedido.cs", detail.File);
        Assert.Contains("Falso positivo", Assert.Single(detail.Comments).Text);
        Assert.Contains(">   18 |", detail.Snippet);
        Assert.Contains("Teste o nulo", detail.HowToFix);
        Assert.DoesNotContain("<p>", detail.HowToFix);
        Assert.Contains("comentário", detail.Orientacao);
        Assert.Contains("issues=AX1", handler.Requests[0].Uri);
        Assert.Contains("/api/sources/issue_snippets", handler.Requests[1].Uri);
    }

    [Fact]
    public async Task RegraSilenciadaEmPadraoAmploEMarcada()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""
            {
              "settings": [
                { "key": "sonar.issue.ignore.multicriteria", "value": "e1" },
                { "key": "sonar.cpd.exclusions", "values": ["**/generated/**"] }
              ]
            }
            """);
        handler.Enqueue("""
            {
              "settings": [
                { "key": "sonar.issue.ignore.multicriteria.e1.ruleKey", "value": "csharpsquid:S2259" },
                { "key": "sonar.issue.ignore.multicriteria.e1.resourceKey", "value": "**/*.cs" }
              ]
            }
            """);

        var report = await Client(handler).CheckExclusionsAsync("app", CancellationToken.None);

        var ignored = Assert.Single(report.IgnoredRules);
        Assert.Equal("csharpsquid:S2259", ignored.RuleKey);
        Assert.Equal("**/*.cs", ignored.Resource);
        Assert.True(ignored.Broad);
        Assert.Contains("silenciada", report.Resumo);
        Assert.Contains("sonar.cpd.exclusions", Uri.UnescapeDataString(handler.Requests[0].Uri));
        Assert.Contains("sonar.issue.ignore.multicriteria.e1.ruleKey", Uri.UnescapeDataString(handler.Requests[1].Uri));
    }

    [Fact]
    public async Task ArquivosDoGateOrdenamAPiorCobertura()
    {
        var handler = new QueueHandler();
        handler.Enqueue("""
            {
              "components": [
                {
                  "path": "src/Alto.cs",
                  "measures": [ { "metric": "new_coverage", "period": { "value": "90" } } ]
                },
                {
                  "path": "src/Baixo.cs",
                  "measures": [ { "metric": "new_coverage", "period": { "value": "5.0" } } ]
                }
              ]
            }
            """);

        var report = await Client(handler).ListGateFilesAsync("app", null, "15", "new_coverage", 8, CancellationToken.None);

        Assert.Equal("src/Baixo.cs", report.Files[0].File);
        Assert.Equal("src/Alto.cs", report.Files[1].File);
        var uri = Uri.UnescapeDataString(handler.Requests[0].Uri);
        Assert.Contains("pullRequest=15", uri);
        Assert.Contains("strategy=leaves", uri);
        Assert.Contains("qualifiers=FIL", uri);
        Assert.Contains("metricPeriodSort=1", uri);
    }

    private static void EnqueueReview(
        QueueHandler handler,
        string gate,
        string hotspots,
        string issues,
        string exclusions,
        HttpStatusCode hotspotStatus = HttpStatusCode.OK,
        string? scanner = null,
        string? analyses = null,
        string? newCode = null)
    {
        handler.Enqueue("""{"component":{"key":"app","name":"App","analysisDate":"2026-11-20T10:00:00+0000","version":"1.2.0"}}""");
        handler.Enqueue(scanner ?? """{"queue":[],"current":{"status":"SUCCESS","executedAt":"2026-11-20T10:00:00+0000"}}""");
        handler.Enqueue(analyses ?? """{"analyses":[{"date":"2026-11-20T10:00:00+0000","revision":"abc1234ffff"}]}""");
        handler.Enqueue(newCode ?? """{"type":"PREVIOUS_VERSION","inherited":true}""");
        handler.Enqueue(gate);
        handler.Enqueue("""{"component":{"key":"app","measures":[{"metric":"coverage","value":"81.2"}]}}""");
        handler.Enqueue(hotspots, hotspotStatus);
        handler.Enqueue(issues);
        handler.Enqueue(exclusions);
    }

    private static SonarClient Client(QueueHandler handler, SonarOptions? options = null)
    {
        options ??= SonarOptions.Create("http://localhost:9000", "token-de-teste");
        var http = new HttpClient(handler) { BaseAddress = options.BaseUri };
        return new SonarClient(http, options);
    }
}
