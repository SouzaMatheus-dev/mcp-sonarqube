using System.Text.Json;
using SonarQube.McpServer.Models;

namespace SonarQube.McpServer.Clients;

public sealed partial class SonarClient
{
    private static readonly string[] HotspotProbabilities = ["HIGH", "MEDIUM", "LOW"];

    public async Task<HotspotSearchReport> SearchHotspotsAsync(
        string projectKey,
        string? branch,
        string? pullRequest,
        string? status,
        string? resolution,
        string? category,
        bool onNewCode,
        string? file,
        IReadOnlyList<string>? probabilities,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var key = RequireProject(projectKey);
        var (branchName, pull) = RequireScope(branch, pullRequest);
        var hotspotStatus = NormalizeHotspotStatus(status);
        var hotspotResolution = NormalizeResolution(resolution, hotspotStatus);
        var hotspotCategory = NormalizeCategory(category);
        var probability = NormalizeList(probabilities, HotspotProbabilities, "Probabilidade");
        var size = ClampPage(pageSize, 25);
        var pageIndex = page < 1 ? 1 : page;
        var path = SonarFormat.Clean(file);

        using var document = await GetAsync(
            Query(
                "api/hotspots/search",
                ("projectKey", key),
                ("branch", branchName),
                ("pullRequest", pull),
                ("status", hotspotStatus),
                ("resolution", hotspotResolution),
                ("sonarsourceSecurity", hotspotCategory),
                ("inNewCodePeriod", onNewCode ? "true" : null),
                ("files", path),
                ("p", pageIndex.ToString()),
                ("ps", size.ToString())),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var total = ReadTotal(document.RootElement, 0);
        var items = new List<HotspotItem>();
        if (document.RootElement.TryGetProperty("hotspots", out var raw) && raw.ValueKind == JsonValueKind.Array)
        {
            foreach (var hotspot in raw.EnumerateArray())
            {
                items.Add(ReadHotspotItem(key, hotspot));
            }
        }

        var matched = items
            .Where(item => probability.Count == 0 || probability.Contains(item.Probability, StringComparer.Ordinal))
            .OrderBy(item => SonarFormat.ProbabilityRank(item.Probability))
            .ThenBy(item => item.File, StringComparer.Ordinal)
            .ThenBy(item => item.Line ?? int.MaxValue)
            .ToArray();
        var high = matched.Count(item => item.Probability == "HIGH");
        var medium = matched.Count(item => item.Probability == "MEDIUM");
        var low = matched.Count(item => item.Probability == "LOW");
        var hasMore = pageIndex * size < total;
        var statusLabel = hotspotStatus ?? "todos os status";
        var resumo = $"{matched.Length} hotspot(s) nesta página ({statusLabel}). HIGH {high}, MEDIUM {medium}, LOW {low}. Total {total}.";
        if (probability.Count > 0)
        {
            resumo += " O filtro de probabilidade vale para esta página.";
        }

        if (hasMore)
        {
            resumo += " Há mais resultados. Avance page.";
        }

        var categorias = matched
            .Where(item => item.Probability == "HIGH")
            .Select(item => SonarFormat.CategoryLabel(item.SecurityCategory))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (categorias.Length > 0)
        {
            resumo += " Categorias HIGH: " + string.Join(", ", categorias) + ".";
        }

        return new HotspotSearchReport(
            key,
            branchName,
            pull,
            resumo,
            total,
            pageIndex,
            hasMore,
            high,
            medium,
            low,
            matched,
            SonarGuidance.HotspotNext(high, matched.Length, total, hasMore));
    }

    public async Task<HotspotDetail> GetHotspotAsync(string hotspotKey, CancellationToken cancellationToken)
    {
        var key = SonarFormat.Clean(hotspotKey);
        if (key is null)
        {
            throw new SonarException("Informe a key do security hotspot. Ela vem de sonar_search_hotspots.");
        }

        using var document = await GetAsync(
            Query("api/hotspots/show", ("hotspot", key)),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        var root = document.RootElement;
        var projectKey = root.TryGetProperty("project", out var project) && project.ValueKind == JsonValueKind.Object
            ? ReadString(project, "key") ?? ""
            : "";
        var file = ReadComponentPath(root, projectKey);
        var line = ReadLine(root);
        var componentKey = ReadComponentKey(root);
        string? sourceBranch = null;
        string? sourcePull = null;
        if (root.TryGetProperty("component", out var component) && component.ValueKind == JsonValueKind.Object)
        {
            sourcePull = ReadString(component, "pullRequest");
            sourceBranch = sourcePull is null ? ReadString(component, "branch") : null;
        }

        string? ruleKey = null;
        string? ruleName = null;
        string? category = null;
        var probability = "";
        string? risk = null;
        string? vulnerability = null;
        string? fix = null;
        if (root.TryGetProperty("rule", out var rule) && rule.ValueKind == JsonValueKind.Object)
        {
            ruleKey = ReadString(rule, "key");
            ruleName = ReadString(rule, "name");
            category = ReadString(rule, "securityCategory");
            probability = (ReadString(rule, "vulnerabilityProbability") ?? "").ToUpperInvariant();
            risk = SonarFormat.ToPlain(ReadString(rule, "riskDescription"));
            vulnerability = SonarFormat.ToPlain(ReadString(rule, "vulnerabilityDescription"));
            fix = SonarFormat.ToPlain(ReadString(rule, "fixRecommendations"));
        }

        var avisos = new List<string>();
        if (!string.IsNullOrWhiteSpace(ruleKey))
        {
            using var ruleDocument = await TryGetAsync(
                Query("api/rules/show", ("key", ruleKey), ("organization", CloudOrganization())),
                cancellationToken).ConfigureAwait(false);
            if (ruleDocument is null)
            {
                avisos.Add("A descrição atual da regra não veio. O texto abaixo usa o resumo do hotspot.");
            }
            else if (ruleDocument.RootElement.TryGetProperty("rule", out var ruleElement))
            {
                var text = ReadRuleText(ruleElement);
                risk = text.Risk ?? risk;
                vulnerability = text.Assess ?? vulnerability;
                fix = text.HowToFix ?? fix;
                ruleName = text.Name ?? ruleName;
            }
        }

        string? snippet = null;
        if (line is not null && !string.IsNullOrWhiteSpace(componentKey))
        {
            var from = Math.Max(1, line.Value - 4);
            var to = line.Value + 4;
            using var sourceDocument = await TryGetAsync(
                Query(
                    "api/sources/lines",
                    ("key", componentKey),
                    ("from", from.ToString()),
                    ("to", to.ToString()),
                    ("branch", sourceBranch),
                    ("pullRequest", sourcePull)),
                cancellationToken).ConfigureAwait(false);
            snippet = sourceDocument is null ? null : FormatSnippet(sourceDocument.RootElement, line);
            if (snippet is null)
            {
                avisos.Add("O trecho de código não está disponível nesta análise.");
            }
        }

        var hasFlow = root.TryGetProperty("flows", out var flows)
            && flows.ValueKind == JsonValueKind.Array
            && flows.GetArrayLength() > 0;

        return new HotspotDetail(
            ReadString(root, "key") ?? key,
            string.IsNullOrWhiteSpace(projectKey) ? null : projectKey,
            ReadString(root, "message") ?? "",
            file,
            line,
            ReadString(root, "status") ?? "",
            ReadString(root, "resolution"),
            probability,
            category,
            ruleKey,
            ruleName,
            SonarFormat.Clip(risk, 2500),
            SonarFormat.Clip(vulnerability, 2500),
            SonarFormat.Clip(fix, 2500),
            snippet,
            SonarGuidance.HotspotOrientacao(probability, hasFlow),
            avisos.Count == 0 ? null : string.Join(" ", avisos));
    }

    public async Task<RuleDetail> GetRuleAsync(string ruleKey, CancellationToken cancellationToken)
    {
        var key = SonarFormat.Clean(ruleKey);
        if (key is null)
        {
            throw new SonarException("Informe a key da regra, como csharpsquid:S2259. Ela vem da issue ou do hotspot.");
        }

        using var document = await GetAsync(
            Query("api/rules/show", ("key", key), ("organization", CloudOrganization())),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!document.RootElement.TryGetProperty("rule", out var rule))
        {
            throw new SonarException("A resposta não trouxe a regra.");
        }

        var text = ReadRuleText(rule);
        return new RuleDetail(
            ReadString(rule, "key") ?? key,
            text.Name ?? key,
            text.Language,
            text.Type,
            text.Severity,
            text.Impacts,
            text.Risk,
            text.Assess,
            text.HowToFix,
            SonarGuidance.RuleOrientacao());
    }

    public async Task<ReviewReport> ReviewAsync(
        string projectKey,
        string? branch,
        string? pullRequest,
        string? headRevision,
        CancellationToken cancellationToken)
    {
        var key = RequireProject(projectKey);
        var (branchName, pull) = RequireScope(branch, pullRequest);
        var avisos = new List<string>();
        var (analyzedAt, version, analysisAviso) = await ReadAnalysisAsync(key, branchName, pull, cancellationToken)
            .ConfigureAwait(false);
        if (analysisAviso is not null)
        {
            avisos.Add(analysisAviso);
        }

        var scanner = await GetScannerAsync(key, branchName, pull, headRevision, cancellationToken).ConfigureAwait(false);
        analyzedAt ??= scanner.AnalyzedAt;
        var newCode = await GetNewCodePeriodAsync(key, branchName, pull, cancellationToken).ConfigureAwait(false);

        QualityGateReport? gate = null;
        try
        {
            gate = await GetQualityGateAsync(key, branchName, pull, cancellationToken).ConfigureAwait(false);
        }
        catch (SonarException ex) when (ex.StatusCode is not (401 or 403))
        {
            avisos.Add("Quality Gate: " + ex.Message);
        }

        MeasuresReport? measures = null;
        try
        {
            measures = await GetMeasuresAsync(key, branchName, pull, null, cancellationToken).ConfigureAwait(false);
        }
        catch (SonarException ex) when (ex.StatusCode is not (401 or 403))
        {
            avisos.Add("Métricas: " + ex.Message);
        }

        var hotspotsOnNewCode = pull is not null
            || gate?.FailedConditions.Any(item => item.Metric.Contains("security_hotspot", StringComparison.Ordinal)) == true;
        HotspotSearchReport? hotspots = null;
        try
        {
            hotspots = await SearchHotspotsAsync(
                key,
                branchName,
                pull,
                "TO_REVIEW",
                null,
                null,
                hotspotsOnNewCode,
                null,
                null,
                1,
                100,
                cancellationToken).ConfigureAwait(false);
        }
        catch (SonarException ex) when (ex.StatusCode is not (401 or 403))
        {
            avisos.Add("Security hotspots: " + ex.Message);
        }

        var issuesOnNewCode = pull is not null
            || gate?.FailedConditions.Any(item => item.Metric.StartsWith("new_", StringComparison.Ordinal)) == true;
        var types = new List<string> { "BUG", "VULNERABILITY" };
        if (gate?.FailedConditions.Any(item =>
                item.Metric.Contains("maintainability", StringComparison.Ordinal)
                || item.Metric.Contains("code_smell", StringComparison.Ordinal)
                || item.Metric.Contains("sqale", StringComparison.Ordinal)) == true)
        {
            types.Add("CODE_SMELL");
        }

        IssueSearchReport? issues = null;
        try
        {
            issues = await SearchIssuesAsync(
                key,
                branchName,
                pull,
                ["BLOCKER", "CRITICAL"],
                types,
                15,
                issuesOnNewCode,
                cancellationToken).ConfigureAwait(false);
        }
        catch (SonarException ex) when (ex.StatusCode is not (401 or 403))
        {
            avisos.Add("Issues: " + ex.Message);
        }

        ExclusionsReport? exclusions = null;
        try
        {
            exclusions = await CheckExclusionsAsync(key, cancellationToken).ConfigureAwait(false);
        }
        catch (SonarException ex) when (ex.StatusCode is not (401 or 403))
        {
            avisos.Add("Exclusões: " + ex.Message);
        }

        IReadOnlyList<GateFile> files = [];
        var fileMetric = GateFileMetric(gate);
        if (fileMetric is not null)
        {
            try
            {
                var gateFiles = await ListGateFilesAsync(key, branchName, pull, fileMetric, 8, cancellationToken)
                    .ConfigureAwait(false);
                files = gateFiles.Files;
            }
            catch (SonarException ex) when (ex.StatusCode is not (401 or 403))
            {
                avisos.Add("Arquivos do gate: " + ex.Message);
            }
        }

        return SonarGuidance.Build(
            key,
            branchName,
            pull,
            analyzedAt,
            version,
            gate,
            measures,
            hotspots,
            issues,
            exclusions,
            avisos,
            hotspotsOnNewCode,
            issuesOnNewCode,
            scanner,
            newCode,
            files);
    }

    private async Task<(string? AnalyzedAt, string? Version, string? Aviso)> ReadAnalysisAsync(
        string projectKey,
        string? branch,
        string? pullRequest,
        CancellationToken cancellationToken)
    {
        try
        {
            using var document = await GetAsync(
                Query(
                    "api/components/show",
                    ("component", projectKey),
                    ("branch", branch),
                    ("pullRequest", pullRequest)),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            if (!document.RootElement.TryGetProperty("component", out var component))
            {
                return (null, null, "A resposta não trouxe a data da análise.");
            }

            return (ReadString(component, "analysisDate"), ReadString(component, "version"), null);
        }
        catch (SonarException ex) when (ex.StatusCode is not (401 or 403))
        {
            return (null, null, "Data da análise indisponível. " + ex.Message);
        }
    }

    private async Task<JsonDocument?> TryGetAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return await GetAsync(path, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (SonarException)
        {
            return null;
        }
    }

    private static string? NormalizeHotspotStatus(string? status)
    {
        var value = SonarFormat.Clean(status)?.ToUpperInvariant() ?? "TO_REVIEW";
        if (value is "ALL" or "TODOS")
        {
            return null;
        }

        if (value is not ("TO_REVIEW" or "REVIEWED"))
        {
            throw new SonarException($"Status de hotspot inválido: {value}. Use TO_REVIEW, REVIEWED ou ALL.");
        }

        return value;
    }

    private static string? NormalizeResolution(string? resolution, string? status)
    {
        var value = SonarFormat.Clean(resolution)?.ToUpperInvariant();
        if (value is null)
        {
            return null;
        }

        if (value is not ("FIXED" or "SAFE" or "ACKNOWLEDGED"))
        {
            throw new SonarException("Resolução de hotspot inválida. Use FIXED, SAFE ou ACKNOWLEDGED.");
        }

        if (status != "REVIEWED")
        {
            throw new SonarException("Resolução só vale com status REVIEWED. FIXED, SAFE e ACKNOWLEDGED são o resultado da revisão.");
        }

        return value;
    }

    private static string? NormalizeCategory(string? category)
    {
        var value = SonarFormat.Clean(category)?.ToLowerInvariant();
        if (value is null)
        {
            return null;
        }

        if (value.Length is < 2 or > 40 || value.Any(ch => ch is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '-')))
        {
            throw new SonarException("Categoria de hotspot inválida. Use a securityCategory da busca, como sql-injection ou xss.");
        }

        return value;
    }

    private static HotspotItem ReadHotspotItem(string projectKey, JsonElement hotspot)
    {
        var ruleKey = ReadString(hotspot, "ruleKey");
        var category = ReadString(hotspot, "securityCategory");
        var probability = ReadString(hotspot, "vulnerabilityProbability");
        if (hotspot.TryGetProperty("rule", out var rule) && rule.ValueKind == JsonValueKind.Object)
        {
            ruleKey ??= ReadString(rule, "key");
            category ??= ReadString(rule, "securityCategory");
            probability ??= ReadString(rule, "vulnerabilityProbability");
        }

        return new HotspotItem(
            ReadString(hotspot, "key") ?? "",
            ReadString(hotspot, "message") ?? "",
            ReadComponentPath(hotspot, projectKey),
            ReadLine(hotspot),
            ruleKey,
            (probability ?? "").ToUpperInvariant(),
            category,
            ReadString(hotspot, "status") ?? "",
            ReadString(hotspot, "resolution"),
            ReadString(hotspot, "assignee"));
    }

    private static string ReadComponentPath(JsonElement hotspot, string projectKey)
    {
        if (!hotspot.TryGetProperty("component", out var component))
        {
            return "";
        }

        if (component.ValueKind == JsonValueKind.String)
        {
            return SonarFormat.ToFile(projectKey, component.GetString());
        }

        if (component.ValueKind != JsonValueKind.Object)
        {
            return "";
        }

        var path = ReadString(component, "path") ?? ReadString(component, "longName");
        return string.IsNullOrWhiteSpace(path)
            ? SonarFormat.ToFile(projectKey, ReadString(component, "key"))
            : path;
    }

    private static string? ReadComponentKey(JsonElement hotspot)
    {
        if (!hotspot.TryGetProperty("component", out var component))
        {
            return null;
        }

        return component.ValueKind switch
        {
            JsonValueKind.String => component.GetString(),
            JsonValueKind.Object => ReadString(component, "key"),
            _ => null,
        };
    }

    private static string? FormatSnippet(JsonElement root, int? focus)
    {
        if (!root.TryGetProperty("sources", out var sources) || sources.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var lines = new List<string>();
        foreach (var source in sources.EnumerateArray())
        {
            if (lines.Count == 15)
            {
                break;
            }

            if (!source.TryGetProperty("line", out var lineElement) || !lineElement.TryGetInt32(out var line))
            {
                continue;
            }

            var code = SonarFormat.ToPlain(ReadString(source, "code")) ?? "";
            code = code.Replace('\r', ' ').Replace('\n', ' ').Trim();
            var marker = focus == line ? ">" : " ";
            lines.Add($"{marker} {line,4} | {code}");
        }

        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

    private readonly record struct RuleText(
        string? Name,
        string? Language,
        string? Type,
        string? Severity,
        IReadOnlyList<IssueImpact> Impacts,
        string? Risk,
        string? Assess,
        string? HowToFix);

    private static RuleText ReadRuleText(JsonElement rule)
    {
        var sections = ReadSections(rule);
        string? Section(string name) => sections.TryGetValue(name, out var text) ? text : null;
        var risk = Section("root_cause") ?? Section("default") ?? Section("introduction");
        var assess = Section("assess_the_problem");
        var fix = Section("how_to_fix");
        if (risk is null && assess is null && fix is null)
        {
            risk = SonarFormat.Clip(
                SonarFormat.ToPlain(ReadString(rule, "mdDesc")) ?? SonarFormat.ToPlain(ReadString(rule, "htmlDesc")),
                2500);
        }

        return new RuleText(
            ReadString(rule, "name"),
            ReadString(rule, "langName") ?? ReadString(rule, "lang"),
            ReadString(rule, "type"),
            ReadString(rule, "severity"),
            ReadImpacts(rule),
            SonarFormat.Clip(risk, 2500),
            SonarFormat.Clip(assess, 2500),
            SonarFormat.Clip(fix, 2500));
    }

    private static Dictionary<string, string> ReadSections(JsonElement rule)
    {
        if (!TryGetSections(rule, out var sections))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var grouped = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var section in sections.EnumerateArray())
        {
            var name = ReadString(section, "key") ?? "default";
            var content = SonarFormat.Clip(SonarFormat.ToPlain(ReadString(section, "content")), 1500);
            if (content is null)
            {
                continue;
            }

            string? context = null;
            if (section.TryGetProperty("context", out var ctx) && ctx.ValueKind == JsonValueKind.Object)
            {
                context = ReadString(ctx, "displayName") ?? ReadString(ctx, "key");
            }

            var text = context is null ? content : context + "\n" + content;
            if (!grouped.TryGetValue(name, out var list))
            {
                list = [];
                grouped[name] = list;
            }

            list.Add(text);
        }

        return grouped.ToDictionary(
            pair => pair.Key,
            pair => SonarFormat.Clip(string.Join("\n\n", pair.Value), 2500) ?? "",
            StringComparer.Ordinal);
    }

    private static bool TryGetSections(JsonElement rule, out JsonElement sections)
    {
        sections = default;
        if (!rule.TryGetProperty("descriptionSections", out var raw))
        {
            return false;
        }

        if (raw.ValueKind == JsonValueKind.Array)
        {
            sections = raw;
            return true;
        }

        if (raw.ValueKind == JsonValueKind.Object
            && raw.TryGetProperty("descriptionSections", out var nested)
            && nested.ValueKind == JsonValueKind.Array)
        {
            sections = nested;
            return true;
        }

        return false;
    }
}
