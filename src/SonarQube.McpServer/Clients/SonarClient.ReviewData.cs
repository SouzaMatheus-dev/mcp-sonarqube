using System.Globalization;
using System.Text.Json;
using SonarQube.McpServer.Models;

namespace SonarQube.McpServer.Clients;

public sealed partial class SonarClient
{
    private static readonly string[] GateFileMetrics =
    [
        "coverage",
        "new_coverage",
        "uncovered_lines",
        "new_uncovered_lines",
        "duplicated_lines_density",
        "new_duplicated_lines_density",
    ];

    public async Task<ScannerReport> GetScannerAsync(
        string projectKey,
        string? branch,
        string? pullRequest,
        string? headRevision,
        CancellationToken cancellationToken)
    {
        var key = RequireProject(projectKey);
        var (branchName, pull) = RequireScope(branch, pullRequest);
        var head = NormalizeRevision(headRevision);
        JsonElement? queue = null;
        JsonElement? current = null;
        string? taskError = null;
        try
        {
            using var document = await GetAsync(
                Query("api/ce/component", ("component", key)),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            if (document.RootElement.TryGetProperty("queue", out var rawQueue))
            {
                queue = rawQueue.Clone();
            }

            if (document.RootElement.TryGetProperty("current", out var rawCurrent) && rawCurrent.ValueKind == JsonValueKind.Object)
            {
                current = rawCurrent.Clone();
            }
        }
        catch (SonarException ex) when (ex.StatusCode is not (401 or 403))
        {
            taskError = ex.Message;
        }

        string? revision = null;
        string? analyzedAt = null;
        string? analysisError = null;
        try
        {
            using var document = await GetAsync(
                Query(
                    "api/project_analyses/search",
                    ("project", key),
                    ("branch", branchName),
                    ("pullRequest", pull),
                    ("ps", "1")),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            if (document.RootElement.TryGetProperty("analyses", out var analyses)
                && analyses.ValueKind == JsonValueKind.Array
                && analyses.GetArrayLength() > 0)
            {
                var analysis = analyses[0];
                revision = ReadString(analysis, "revision");
                analyzedAt = ReadString(analysis, "date");
            }
        }
        catch (SonarException ex) when (ex.StatusCode is not (401 or 403))
        {
            analysisError = ex.Message;
        }

        var running = FindTask(queue, branchName, pull, "PENDING", "IN_PROGRESS");
        if (running is not null)
        {
            return Scanner(
                key,
                branchName,
                pull,
                "EM_ANDAMENTO",
                revision,
                analyzedAt ?? ReadString(running.Value, "submittedAt"),
                null,
                [],
                "Há análise EM_ANDAMENTO neste recorte. O Quality Gate ainda é da execução anterior.");
        }

        var currentMatches = current is not null && MatchesScope(current.Value, branchName, pull);
        var status = currentMatches ? ReadString(current!.Value, "status") : null;
        if (status is "FAILED" or "CANCELED")
        {
            var error = ReadString(current!.Value, "errorMessage");
            var resumo = string.IsNullOrWhiteSpace(error)
                ? "A última análise deste recorte falhou."
                : "A última análise deste recorte falhou: " + SonarFormat.Clip(error, 240);
            return Scanner(key, branchName, pull, "FALHOU", revision, ReadString(current.Value, "executedAt") ?? analyzedAt, error, [], resumo);
        }

        var warnings = currentMatches ? ReadWarnings(current!.Value) : [];
        if (head is not null && !SameRevision(revision, head))
        {
            var analyzed = string.IsNullOrWhiteSpace(revision) ? "não informado" : revision;
            return Scanner(
                key,
                branchName,
                pull,
                "DESATUALIZADA",
                revision,
                analyzedAt,
                null,
                warnings,
                $"O commit analisado é {analyzed} e a ponta pedida é {head}.");
        }

        if (revision is not null || status == "SUCCESS")
        {
            var resumo = string.IsNullOrWhiteSpace(revision)
                ? "Análise SUCCESS deste recorte."
                : "Análise SUCCESS do commit " + revision + ".";
            if (warnings.Count > 0)
            {
                resumo += " O scanner registrou aviso.";
            }

            var analyzed = analyzedAt ?? (currentMatches ? ReadString(current!.Value, "executedAt") : null);
            if (IsOlderThanDays(analyzed, 14))
            {
                resumo += " A análise está ATUAL em relação à ponta pedida, mas tem mais de 14 dias.";
            }

            return Scanner(key, branchName, pull, "ATUAL", revision, analyzed, null, warnings, resumo);
        }

        var motivo = taskError ?? analysisError ?? "Não há análise deste recorte.";
        return Scanner(key, branchName, pull, "DESCONHECIDA", null, null, null, [], "Não foi possível confirmar a análise deste recorte. " + motivo);
    }

    public async Task<NewCodePeriodReport> GetNewCodePeriodAsync(
        string projectKey,
        string? branch,
        string? pullRequest,
        CancellationToken cancellationToken)
    {
        var key = RequireProject(projectKey);
        var (branchName, pull) = RequireScope(branch, pullRequest);
        try
        {
            using var document = await GetAsync(
                Query(
                    "api/new_code_periods/show",
                    ("project", key),
                    ("branch", branchName)),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            var type = ReadString(document.RootElement, "type") ?? "DESCONHECIDO";
            var value = ReadString(document.RootElement, "value") ?? ReadString(document.RootElement, "effectiveValue");
            var inherited = document.RootElement.TryGetProperty("inherited", out var flag) && flag.ValueKind == JsonValueKind.True;
            var definicao = DescribeNewCode(type, value);
            var resumo = pull is null
                ? "Código novo: " + definicao + "."
                : "Neste pull request, código novo é o diff contra a branch de destino. Definição do projeto: " + definicao + ".";
            return new NewCodePeriodReport(key, branchName, pull, pull is null ? type : "PULL_REQUEST", value, inherited, resumo);
        }
        catch (SonarException ex) when (ex.StatusCode is not (401 or 403))
        {
            var resumo = pull is null
                ? "Não foi possível ler o período de código novo."
                : "Neste pull request, código novo é o diff contra a branch de destino.";
            return new NewCodePeriodReport(key, branchName, pull, pull is null ? "DESCONHECIDO" : "PULL_REQUEST", null, false, resumo);
        }
    }

    public async Task<IssueDetail> GetIssueAsync(string issueKey, CancellationToken cancellationToken)
    {
        var key = SonarFormat.Clean(issueKey);
        if (key is null)
        {
            throw new SonarException("Informe a key da issue. Ela vem de sonar_search_issues.");
        }

        using var document = await GetAsync(
            Query(
                "api/issues/search",
                ("issues", key),
                ("additionalFields", "comments"),
                ("ps", "1"),
                ("organization", CloudOrganization())),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!document.RootElement.TryGetProperty("issues", out var issues)
            || issues.ValueKind != JsonValueKind.Array
            || issues.GetArrayLength() == 0)
        {
            throw new SonarException("Issue não encontrada. Confira a key devolvida por sonar_search_issues.");
        }

        var issue = issues[0];
        var projectKey = ReadString(issue, "project") ?? "";
        var component = ReadString(issue, "component");
        var ruleKey = ReadString(issue, "rule");
        var line = ReadLine(issue);
        var author = ReadString(issue, "author");
        var comments = ReadComments(issue);
        var avisos = new List<string>();
        string? snippet = null;
        using (var sourceDocument = await TryGetAsync(
            Query("api/sources/issue_snippets", ("issueKey", key)),
            cancellationToken).ConfigureAwait(false))
        {
            snippet = sourceDocument is null ? null : ReadIssueSnippets(sourceDocument.RootElement, line);
        }

        if (snippet is null)
        {
            avisos.Add("O trecho de código não está disponível nesta análise.");
        }

        string? howToFix = null;
        if (!string.IsNullOrWhiteSpace(ruleKey))
        {
            using var ruleDocument = await TryGetAsync(
                Query("api/rules/show", ("key", ruleKey), ("organization", CloudOrganization())),
                cancellationToken).ConfigureAwait(false);
            if (ruleDocument is null)
            {
                avisos.Add("A correção da regra não veio. Use sonar_show_rule se precisar tentar de novo.");
            }
            else if (ruleDocument.RootElement.TryGetProperty("rule", out var rule))
            {
                howToFix = ReadRuleText(rule).HowToFix;
            }
        }

        var destino = string.IsNullOrWhiteSpace(author) ? "quem alterou o arquivo" : author;
        var orientacao = comments.Count == 0
            ? $"Aponte o trecho para {destino}. Explique a correção abaixo se a issue ainda proceder."
            : $"Aponte o trecho para {destino}. Já existe comentário nesta issue: leia antes de reabrir a discussão.";

        return new IssueDetail(
            ReadString(issue, "key") ?? key,
            ReadString(issue, "type") ?? "",
            ReadString(issue, "severity") ?? "",
            ReadString(issue, "message") ?? "",
            SonarFormat.ToFile(projectKey, component),
            line,
            ruleKey,
            author,
            ReadString(issue, "status"),
            snippet,
            comments,
            howToFix,
            orientacao,
            avisos.Count == 0 ? null : string.Join(" ", avisos));
    }

    public async Task<GateFilesReport> ListGateFilesAsync(
        string projectKey,
        string? branch,
        string? pullRequest,
        string? metric,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var key = RequireProject(projectKey);
        var (branchName, pull) = RequireScope(branch, pullRequest);
        var metricKey = NormalizeGateMetric(metric);
        var size = Math.Clamp(pageSize <= 0 ? 8 : pageSize, 1, 20);
        var companion = CompanionMetric(metricKey);
        var keys = companion is null ? metricKey : metricKey + "," + companion;
        var onPeriod = metricKey.StartsWith("new_", StringComparison.Ordinal);
        var ascending = WorstFirstIsAscending(metricKey);
        using var document = await GetAsync(
            Query(
                "api/measures/component_tree",
                ("component", key),
                ("branch", branchName),
                ("pullRequest", pull),
                ("metricKeys", keys),
                ("strategy", "leaves"),
                ("qualifiers", "FIL"),
                ("s", onPeriod ? "metricPeriod" : "metric"),
                ("metricSort", metricKey),
                ("metricPeriodSort", onPeriod ? "1" : null),
                ("asc", ascending ? "true" : "false"),
                ("ps", size.ToString())),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var files = new List<GateFile>();
        if (document.RootElement.TryGetProperty("components", out var components) && components.ValueKind == JsonValueKind.Array)
        {
            foreach (var component in components.EnumerateArray())
            {
                var file = ReadString(component, "path");
                if (string.IsNullOrWhiteSpace(file))
                {
                    file = SonarFormat.ToFile(key, ReadString(component, "key"));
                }

                if (!component.TryGetProperty("measures", out var measures) || measures.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                string? value = null;
                string? extraValue = null;
                foreach (var measure in measures.EnumerateArray())
                {
                    var name = ReadString(measure, "metric");
                    var (measureValue, _) = ReadMeasureValue(measure);
                    if (name == metricKey)
                    {
                        value = measureValue;
                    }
                    else if (name == companion)
                    {
                        extraValue = measureValue;
                    }
                }

                if (string.IsNullOrWhiteSpace(value))
                {
                    continue;
                }

                files.Add(new GateFile(
                    file,
                    metricKey,
                    value,
                    SonarFormat.MeasureDisplay(metricKey, value),
                    ExtraText(companion, extraValue)));
            }
        }

        var ranked = ascending
            ? files.OrderBy(item => MeasureRank(item.Value, true)).ToArray()
            : files.OrderByDescending(item => MeasureRank(item.Value, false)).ToArray();
        var incomplete = IsCoverageMetric(metricKey)
            ? ranked.Where(item => MeasureRank(item.Value, true) < 100).ToArray()
            : ranked;
        var ordered = incomplete.Length == 0 ? ranked : incomplete;

        var criterio = IsCoverageMetric(metricKey)
            ? "cobertura mais baixa primeiro; arquivos com 100% só entram se não houver pior"
            : "métrica mais alta primeiro";
        var nomes = string.Join(", ", ordered.Take(5).Select(item => item.File + " (" + (item.Display ?? item.Value) + ")"));
        var resumo = ordered.Length == 0
            ? "Nenhum arquivo devolveu " + metricKey + " neste recorte."
            : "Piores arquivos em " + metricKey + " (" + criterio + "): " + nomes + ".";
        return new GateFilesReport(key, branchName, pull, metricKey, resumo, ordered);
    }

    private static ScannerReport Scanner(
        string projectKey,
        string? branch,
        string? pullRequest,
        string estado,
        string? revision,
        string? analyzedAt,
        string? error,
        IReadOnlyList<string> warnings,
        string resumo) =>
        new(
            projectKey,
            branch,
            pullRequest,
            estado,
            estado == "ATUAL",
            revision,
            analyzedAt,
            string.IsNullOrWhiteSpace(error) ? null : error,
            warnings,
            resumo);

    private static JsonElement? FindTask(JsonElement? queue, string? branch, string? pull, params string[] statuses)
    {
        if (queue is null || queue.Value.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var task in queue.Value.EnumerateArray())
        {
            var status = ReadString(task, "status");
            if (status is null || !statuses.Contains(status, StringComparer.Ordinal))
            {
                continue;
            }

            if (MatchesScope(task, branch, pull))
            {
                return task.Clone();
            }
        }

        return null;
    }

    private static bool MatchesScope(JsonElement task, string? branch, string? pull)
    {
        var taskBranch = ReadString(task, "branch");
        var taskPull = ReadString(task, "pullRequest");
        if (pull is not null)
        {
            return string.Equals(taskPull, pull, StringComparison.Ordinal);
        }

        if (branch is not null)
        {
            return string.Equals(taskBranch, branch, StringComparison.OrdinalIgnoreCase);
        }

        return taskPull is null;
    }

    private static IReadOnlyList<string> ReadWarnings(JsonElement task)
    {
        var warnings = new List<string>();
        if (task.TryGetProperty("warnings", out var raw) && raw.ValueKind == JsonValueKind.Array)
        {
            foreach (var warning in raw.EnumerateArray())
            {
                var text = warning.ValueKind == JsonValueKind.String
                    ? SonarFormat.Clip(warning.GetString(), 240)
                    : SonarFormat.Clip(ReadString(warning, "message"), 240);
                if (text is not null)
                {
                    warnings.Add(text);
                }
            }
        }

        if (warnings.Count == 0
            && task.TryGetProperty("warningCount", out var count)
            && count.TryGetInt32(out var number)
            && number > 0)
        {
            warnings.Add("O scanner registrou " + number + " aviso(s) sem detalhe.");
        }

        return warnings;
    }

    private static bool SameRevision(string? analyzed, string? head)
    {
        var left = NormalizeRevision(analyzed);
        var right = NormalizeRevision(head);
        if (left is null || right is null)
        {
            return false;
        }

        if (left == right)
        {
            return true;
        }

        var shorter = Math.Min(left.Length, right.Length);
        if (shorter < 7)
        {
            return false;
        }

        return left.StartsWith(right, StringComparison.Ordinal) || right.StartsWith(left, StringComparison.Ordinal);
    }

    private static string? NormalizeRevision(string? value)
    {
        var clean = SonarFormat.Clean(value)?.ToLowerInvariant();
        if (clean is null)
        {
            return null;
        }

        return clean.Replace(" ", "", StringComparison.Ordinal);
    }

    private static string DescribeNewCode(string type, string? value) =>
        type switch
        {
            "PREVIOUS_VERSION" => "desde a versão anterior",
            "NUMBER_OF_DAYS" => string.IsNullOrWhiteSpace(value) ? "uma janela de dias" : "os últimos " + value + " dias",
            "REFERENCE_BRANCH" => string.IsNullOrWhiteSpace(value) ? "em relação a uma branch de referência" : "em relação à branch " + value,
            "SPECIFIC_ANALYSIS" => "desde uma análise específica",
            _ => "definição " + type,
        };

    private static string? ReadIssueSnippets(JsonElement root, int? focusLine)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var chunks = new List<string>();
        foreach (var property in root.EnumerateObject())
        {
            if (chunks.Count == 2 || property.Value.ValueKind != JsonValueKind.Object || !property.Value.TryGetProperty("sources", out _))
            {
                continue;
            }

            var snippet = FormatSnippet(property.Value, focusLine);
            if (snippet is not null)
            {
                chunks.Add(snippet);
            }
        }

        return chunks.Count == 0 ? null : string.Join("\n", chunks);
    }

    private static string NormalizeGateMetric(string? metric)
    {
        var value = SonarFormat.Clean(metric)?.ToLowerInvariant() ?? "new_coverage";
        if (!GateFileMetrics.Contains(value, StringComparer.Ordinal))
        {
            throw new SonarException(
                "Métrica inválida para arquivos do gate: " + value + ". Use " + string.Join(", ", GateFileMetrics) + ".");
        }

        return value;
    }

    private static string? CompanionMetric(string metric) =>
        metric switch
        {
            "coverage" => "uncovered_lines",
            "new_coverage" => "new_uncovered_lines",
            "duplicated_lines_density" => "duplicated_lines",
            "new_duplicated_lines_density" => "new_duplicated_lines",
            _ => null,
        };

    private static bool WorstFirstIsAscending(string metric) =>
        metric is "coverage" or "new_coverage";

    private static string? ExtraText(string? metric, string? value)
    {
        if (metric is null || string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var display = SonarFormat.MeasureDisplay(metric, value) ?? value;
        return metric is "uncovered_lines" or "new_uncovered_lines"
            ? display + " linhas descobertas"
            : display + " linhas duplicadas";
    }

    private static bool IsCoverageMetric(string metricKey) =>
        metricKey.Contains("coverage", StringComparison.OrdinalIgnoreCase);

    private static bool IsOlderThanDays(string? analyzedAt, int days)
    {
        return DateTimeOffset.TryParse(analyzedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            && parsed < DateTimeOffset.UtcNow.AddDays(-days);
    }

    private static double MeasureRank(string? value, bool missingLast)
    {
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return number;
        }

        return missingLast ? double.MaxValue : double.MinValue;
    }

    internal static string? GateFileMetric(QualityGateReport? gate)
    {
        if (gate is null)
        {
            return null;
        }

        string? fallback = null;
        foreach (var condition in gate.FailedConditions)
        {
            if (!GateFileMetrics.Contains(condition.Metric, StringComparer.Ordinal))
            {
                continue;
            }

            if (condition.Metric.StartsWith("new_", StringComparison.Ordinal))
            {
                return condition.Metric;
            }

            fallback ??= condition.Metric;
        }

        return fallback;
    }
}
