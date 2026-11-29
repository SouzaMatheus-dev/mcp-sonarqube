using SonarQube.McpServer.Models;

namespace SonarQube.McpServer.Clients;

internal static class SonarGuidance
{
    public static string HotspotNext(int high, int shown, int total, bool hasMore)
    {
        if (shown == 0 && !hasMore)
        {
            return total == 0
                ? "Nenhum security hotspot neste filtro. Vulnerabilidades ficam em sonar_search_issues, tipo VULNERABILITY."
                : "Nenhum hotspot da probabilidade pedida. Vulnerabilidades ficam em sonar_search_issues, tipo VULNERABILITY.";
        }

        if (high > 0)
        {
            return "Comece pelos HIGH. Para cada key, chame sonar_show_hotspot e explique o risco e a correção ao dev. Este servidor não muda o status.";
        }

        if (shown == 0 && hasMore)
        {
            return "Esta página não tem hotspot da probabilidade pedida. Avance page.";
        }

        if (hasMore)
        {
            return "Nenhum HIGH nesta página e ainda há hotspots. Avance page antes de encerrar a revisão.";
        }

        return "Revise os hotspots com o dev. Use sonar_show_hotspot para abrir o risco e a correção de cada key.";
    }

    public static string HotspotOrientacao(string probability, bool hasFlow)
    {
        var prioridade = probability == "HIGH"
            ? "Prioridade alta. Trate este hotspot antes de code smell."
            : "Mostre este ponto ao dev e decidam se o código é explorável.";
        var fluxo = hasFlow
            ? " Há fluxo de dados: siga a origem do valor até esta linha."
            : "";
        return prioridade
            + " Explique o risco e a correção abaixo. O dev corrige o código ou justifica SAFE no Sonar. Este servidor não muda o status."
            + fluxo;
    }

    public static string RuleOrientacao() =>
        "Explique a causa e a correção abaixo, no arquivo e na linha da issue. Fique no que a regra descreve.";

    public static string ConditionAdvice(QualityGateCondition condition)
    {
        var metric = condition.Metric;
        var atual = string.IsNullOrWhiteSpace(condition.Actual) ? "sem valor" : condition.Actual;
        var limite = string.IsNullOrWhiteSpace(condition.Threshold) ? "sem limite" : condition.Threshold;
        var texto = $"{metric} está em {atual} e o limite é {limite}.";
        var proximo = metric switch
        {
            "new_coverage" or "coverage" =>
                " Peça testes nos arquivos do campo arquivos, antes de refatorar smell antigo.",
            "new_duplicated_lines_density" or "duplicated_lines_density" =>
                " Extraia o trecho comum nos arquivos do campo arquivos.",
            "new_security_hotspots_reviewed" or "security_hotspots_reviewed" =>
                " Chame sonar_search_hotspots com status TO_REVIEW"
                + (metric.StartsWith("new_", StringComparison.Ordinal) ? " e onNewCode true." : "."),
            "new_security_rating" or "security_rating" or "new_vulnerabilities" or "vulnerabilities" =>
                " Busque sonar_search_issues com type VULNERABILITY e severidade BLOCKER e CRITICAL.",
            "new_reliability_rating" or "reliability_rating" or "new_bugs" or "bugs" =>
                " Busque sonar_search_issues com type BUG e severidade BLOCKER e CRITICAL.",
            "new_maintainability_rating" or "sqale_rating" or "new_code_smells" or "code_smells" or "sqale_index" or "new_technical_debt" =>
                " Trate os code smells do código que a condição mede, não a dívida antiga inteira.",
            "new_violations" =>
                " Chame sonar_search_issues com onNewCode true.",
            _ => "",
        };
        return texto + proximo;
    }

    public static ReviewReport Build(
        string projectKey,
        string? branch,
        string? pullRequest,
        string? analyzedAt,
        string? projectVersion,
        QualityGateReport? gate,
        MeasuresReport? measures,
        HotspotSearchReport? hotspots,
        IssueSearchReport? issues,
        ExclusionsReport? exclusions,
        IReadOnlyList<string> avisos,
        bool hotspotsOnNewCode,
        bool issuesOnNewCode,
        ScannerReport? analise,
        NewCodePeriodReport? codigoNovo,
        IReadOnlyList<GateFile> arquivos)
    {
        var bloqueios = new List<string>();
        var atencoes = new List<string>();
        var broad = exclusions?.Settings
            .SelectMany(item => item.Patterns)
            .Where(item => item.Broad)
            .Select(item => item.Pattern)
            .Distinct(StringComparer.Ordinal)
            .ToArray() ?? [];

        if (gate is null)
        {
            bloqueios.Add("Quality Gate não foi lido. Sem ele não dá para liberar o merge.");
        }
        else
        {
            foreach (var condition in gate.FailedConditions)
            {
                var texto = ConditionAdvice(condition);
                if (condition.Status == "FAILED")
                {
                    bloqueios.Add(texto);
                }
                else
                {
                    atencoes.Add(texto);
                }
            }

            if (gate.Status == "FAILED" && bloqueios.Count == 0)
            {
                bloqueios.Add("Quality Gate FAILED, sem o detalhe das condições.");
            }
        }

        if (hotspots is not null && hotspots.High > 0)
        {
            var categorias = hotspots.Hotspots
                .Where(item => item.Probability == "HIGH")
                .Select(item => SonarFormat.CategoryLabel(item.SecurityCategory))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var extra = categorias.Length == 0 ? "" : " Categorias: " + string.Join(", ", categorias) + ".";
            atencoes.Add($"{hotspots.High} hotspot(s) HIGH em TO_REVIEW nesta página.{extra} Probabilidade alta pede correção ou justificativa.");
        }

        if (issues is not null && issues.Issues.Count > 0)
        {
            var escopo = issues.OnNewCode ? " no código novo" : "";
            atencoes.Add($"{issues.Issues.Count} issue(s) Blocker/Critical{escopo}.");
        }

        if (broad.Length > 0)
        {
            atencoes.Add("Exclusão ampla: " + string.Join(", ", broad) + ". Confirme com o dev se código de negócio ficou de fora da análise.");
        }

        var ignored = exclusions?.IgnoredRules ?? [];
        if (ignored.Count > 0)
        {
            var amostra = string.Join(", ", ignored.Take(4).Select(DescribeIgnored));
            atencoes.Add("Regra silenciada: " + amostra + ". Uma regra ignorada pode deixar o Quality Gate verde.");
        }

        if (analise is not null)
        {
            foreach (var warning in analise.Warnings.Take(3))
            {
                atencoes.Add("Aviso do scanner: " + warning);
            }
        }

        if (arquivos.Count > 0)
        {
            atencoes.Add(string.Join(", ", arquivos.Take(5).Select(item => item.File + " (" + (item.Display ?? item.Value) + ")")) + ".");
        }

        var analiseRuim = analise?.Estado is "EM_ANDAMENTO" or "FALHOU" or "DESATUALIZADA";
        string veredito;
        if (analiseRuim)
        {
            veredito = "Análise desatualizada";
        }
        else if (gate?.Status == "FAILED")
        {
            veredito = "Bloqueia o merge";
        }
        else if (analise is null || analise.Estado == "DESCONHECIDA" || gate is null || hotspots is null)
        {
            veredito = "Diagnóstico incompleto";
        }
        else if (gate.Status == "WARN"
            || hotspots.Total > 0
            || (issues?.Issues.Count ?? 0) > 0
            || broad.Length > 0
            || ignored.Count > 0
            || (analise.Warnings.Count > 0))
        {
            veredito = "Revise antes de seguir";
        }
        else
        {
            veredito = "Pode seguir";
        }

        var passos = new List<string>();
        if (analiseRuim)
        {
            passos.Add("Espere a análise desta ponta antes de liberar o merge. " + analise!.Resumo);
        }

        passos.AddRange(bloqueios);
        if (hotspots is null)
        {
            passos.Add("A lista de security hotspots falhou. Repita sonar_search_hotspots antes de concluir a revisão de segurança.");
        }
        else if (hotspots.High > 0)
        {
            var keys = string.Join(", ", hotspots.Hotspots.Where(item => item.Probability == "HIGH").Take(8).Select(item => item.Key));
            passos.Add($"Chame sonar_show_hotspot nas keys {keys}. Explique o risco e a correção ao dev. Este servidor não muda o status.");
        }
        else if (hotspots.Total > 0)
        {
            var keys = string.Join(", ", hotspots.Hotspots.Take(5).Select(item => item.Key));
            var lista = string.IsNullOrWhiteSpace(keys) ? "" : $" Keys nesta página: {keys}.";
            passos.Add($"Há {hotspots.Total} security hotspot(s) TO_REVIEW.{lista} A revisão de segurança fecha quando cada um deixa de estar TO_REVIEW. Use sonar_show_hotspot.");
        }

        if (issues is not null && issues.Issues.Count > 0)
        {
            var keys = string.Join(", ", issues.Issues.Select(item => item.Key).Where(item => !string.IsNullOrWhiteSpace(item)).Take(5));
            if (!string.IsNullOrWhiteSpace(keys))
            {
                passos.Add($"Chame sonar_show_issue nas keys {keys}. O detalhe traz trecho, autor e comentários.");
            }

            var regras = string.Join(
                ", ",
                issues.Issues.Select(item => item.Rule).Where(item => !string.IsNullOrWhiteSpace(item)).Distinct().Take(5));
            if (!string.IsNullOrWhiteSpace(regras))
            {
                passos.Add($"Chame sonar_show_rule nas regras {regras}. Aponte arquivo e linha de cada issue.");
            }
        }

        if (arquivos.Count > 0)
        {
            var nomes = string.Join(", ", arquivos.Take(5).Select(item => item.File));
            passos.Add("Atue primeiro nestes arquivos: " + nomes + ". Use sonar_arquivos_do_gate se precisar de outra métrica.");
        }

        if (broad.Length > 0)
        {
            passos.Add("Revise a exclusão ampla com o dev antes de confiar na cobertura.");
        }

        if (ignored.Count > 0)
        {
            passos.Add("Confirme com o dev se a regra silenciada esconde issue deste pull request.");
        }

        if (passos.Count == 0 && veredito == "Pode seguir")
        {
            passos.Add("Nada prioritário neste recorte. Quality Gate passou, sem hotspot TO_REVIEW e sem issue Blocker/Critical nesta consulta.");
        }

        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(analyzedAt))
        {
            partes.Add("Última análise em " + analyzedAt + ".");
        }

        if (analise is not null)
        {
            partes.Add(analise.Resumo);
        }

        if (codigoNovo is not null)
        {
            partes.Add(codigoNovo.Resumo);
        }

        partes.Add(gate is null ? "Quality Gate indisponível." : "Quality Gate " + gate.Status + ".");
        partes.Add(hotspots is null
            ? "Hotspots não consultados."
            : $"Hotspots TO_REVIEW: {hotspots.Total} (HIGH {hotspots.High} nesta página).");
        if (issues is not null)
        {
            partes.Add($"Issues Blocker/Critical nesta consulta: {issues.Issues.Count}.");
        }

        if (measures is not null && !string.IsNullOrWhiteSpace(measures.Resumo))
        {
            partes.Add(measures.Resumo);
        }

        return new ReviewReport(
            projectKey,
            branch,
            pullRequest,
            veredito,
            string.Join(" ", partes),
            analyzedAt,
            projectVersion,
            gate?.Status,
            hotspotsOnNewCode,
            issuesOnNewCode,
            analise,
            codigoNovo,
            arquivos,
            bloqueios,
            atencoes,
            hotspots?.Hotspots.Take(12).ToArray() ?? [],
            issues?.Issues ?? [],
            passos,
            avisos);
    }

    private static string DescribeIgnored(IgnoredRule rule)
    {
        var nome = string.IsNullOrWhiteSpace(rule.RuleKey) ? rule.Id : rule.RuleKey;
        return string.IsNullOrWhiteSpace(rule.Resource) ? nome : nome + " em " + rule.Resource;
    }
}
