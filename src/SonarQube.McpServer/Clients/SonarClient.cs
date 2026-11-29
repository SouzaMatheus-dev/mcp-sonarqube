using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SonarQube.McpServer.Configuration;
using SonarQube.McpServer.Models;

namespace SonarQube.McpServer.Clients;

public sealed partial class SonarClient : ISonarClient
{
    private static readonly string[] IssueSeverities = ["BLOCKER", "CRITICAL", "MAJOR", "MINOR", "INFO"];
    private static readonly string[] IssueTypes = ["BUG", "VULNERABILITY", "CODE_SMELL", "SECURITY_HOTSPOT"];
    private static readonly string[] ExclusionKeys =
    [
        "sonar.coverage.exclusions",
        "sonar.exclusions",
        "sonar.cpd.exclusions",
        "sonar.issue.ignore.allfile",
    ];

    private const string IssueIgnoreKey = "sonar.issue.ignore.multicriteria";

    private readonly HttpClient _http;
    private readonly SonarOptions _options;

    public SonarClient(HttpClient http, SonarOptions options)
    {
        _http = http;
        _options = options;
        if (_http.BaseAddress is null)
        {
            _http.BaseAddress = options.BaseUri;
        }

        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    public async Task<ConnectionReport> ValidateAsync(CancellationToken cancellationToken)
    {
        string? version = null;
        string? systemStatus = null;
        try
        {
            using var status = await GetAsync("api/system/status", requireToken: false, cancellationToken).ConfigureAwait(false);
            version = ReadString(status.RootElement, "version");
            systemStatus = ReadString(status.RootElement, "status");
        }
        catch (SonarException ex) when (ex.StatusCode is null or >= 500)
        {
            throw;
        }
        catch (SonarException)
        {
            systemStatus = null;
        }

        var authenticated = false;
        if (_options.Token is not null)
        {
            try
            {
                using var auth = await GetAsync("api/authentication/validate", requireToken: true, cancellationToken)
                    .ConfigureAwait(false);
                authenticated = auth.RootElement.TryGetProperty("valid", out var valid)
                    && valid.ValueKind == JsonValueKind.True;
            }
            catch (SonarException ex) when (ex.StatusCode is 401 or 403)
            {
                authenticated = false;
            }
        }

        var authName = _options.AuthScheme == SonarAuthScheme.Bearer ? "bearer" : "basic";
        var resumo = authenticated
            ? $"Autenticado em {_options.HostUrl}. Servidor {systemStatus ?? "desconhecido"} {version ?? ""}.".Trim()
            : _options.Token is null
                ? "Token ausente. Defina SONARQUBE_TOKEN ou SONAR_TOKEN no ambiente do cliente MCP."
                : "Token recusado. Gere um user token no SonarQube e coloque só na variável de ambiente.";

        if (_options.IsSonarCloud && _options.Organization is null)
        {
            resumo += " SonarCloud exige SONARQUBE_ORGANIZATION.";
        }

        return new ConnectionReport(
            _options.HostUrl,
            _options.Organization,
            authName,
            authenticated,
            systemStatus,
            version,
            resumo.Trim());
    }

    public async Task<ProjectSearchReport> SearchProjectsAsync(
        string? query,
        int pageSize,
        CancellationToken cancellationToken)
    {
        EnsureSonarCloudOrganization();
        var size = ClampPage(pageSize, 20);
        var text = SonarFormat.Clean(query);
        using var document = await GetAsync(
            Query(
                "api/components/search",
                ("qualifiers", "TRK"),
                ("ps", size.ToString()),
                ("q", text),
                ("organization", CloudOrganization())),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var projects = new List<ProjectItem>();
        if (document.RootElement.TryGetProperty("components", out var components)
            && components.ValueKind == JsonValueKind.Array)
        {
            foreach (var component in components.EnumerateArray())
            {
                var key = ReadString(component, "key");
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                projects.Add(new ProjectItem(key, ReadString(component, "name") ?? key));
            }
        }

        var total = ReadTotal(document.RootElement, projects.Count);
        var shown = string.IsNullOrWhiteSpace(text) ? "sem filtro" : text;
        return new ProjectSearchReport(
            text,
            $"{projects.Count} projeto(s) nesta página ({shown}). Total {total}.",
            total,
            projects);
    }

    public async Task<QualityGateReport> GetQualityGateAsync(
        string projectKey,
        string? branch,
        string? pullRequest,
        CancellationToken cancellationToken)
    {
        var key = RequireProject(projectKey);
        var (branchName, pull) = RequireScope(branch, pullRequest);
        using var document = await GetAsync(
            Query(
                "api/qualitygates/project_status",
                ("projectKey", key),
                ("branch", branchName),
                ("pullRequest", pull)),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        if (!document.RootElement.TryGetProperty("projectStatus", out var statusElement))
        {
            throw new SonarException("A resposta do Quality Gate não trouxe projectStatus.");
        }

        var sonarStatus = ReadString(statusElement, "status") ?? "UNKNOWN";
        var conditions = new List<QualityGateCondition>();
        if (statusElement.TryGetProperty("conditions", out var rawConditions)
            && rawConditions.ValueKind == JsonValueKind.Array)
        {
            foreach (var condition in rawConditions.EnumerateArray())
            {
                var sonar = ReadString(condition, "status") ?? "UNKNOWN";
                conditions.Add(new QualityGateCondition(
                    ReadString(condition, "metricKey") ?? "",
                    SonarFormat.MapGate(sonar),
                    sonar,
                    ReadString(condition, "actualValue"),
                    ReadString(condition, "errorThreshold") ?? ReadString(condition, "warningThreshold"),
                    ReadString(condition, "comparator")));
            }
        }

        var failed = conditions.Where(item => item.Status is "FAILED" or "WARN").ToArray();
        var mapped = SonarFormat.MapGate(sonarStatus);
        var resumo = failed.Length == 0
            ? $"Quality Gate {mapped}."
            : failed.Length == 1
                ? $"Quality Gate {mapped}. 1 condição fora do limite."
                : $"Quality Gate {mapped}. {failed.Length} condições fora do limite.";

        return new QualityGateReport(key, branchName, pull, mapped, sonarStatus, resumo, failed, conditions);
    }

    public async Task<MeasuresReport> GetMeasuresAsync(
        string projectKey,
        string? branch,
        string? pullRequest,
        IReadOnlyList<string>? metricKeys,
        CancellationToken cancellationToken)
    {
        var key = RequireProject(projectKey);
        var (branchName, pull) = RequireScope(branch, pullRequest);
        var requested = metricKeys is null || metricKeys.Count == 0
            ? SonarMetrics.Default
            : metricKeys.Where(item => !string.IsNullOrWhiteSpace(item)).Select(item => item.Trim()).Distinct(StringComparer.Ordinal).ToArray();

        if (requested.Length == 0)
        {
            requested = SonarMetrics.Default;
        }

        using var document = await GetAsync(
            Query(
                "api/measures/component",
                ("component", key),
                ("metricKeys", string.Join(',', requested)),
                ("branch", branchName),
                ("pullRequest", pull)),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var found = new Dictionary<string, MeasureItem>(StringComparer.Ordinal);
        if (document.RootElement.TryGetProperty("component", out var component)
            && component.TryGetProperty("measures", out var measures)
            && measures.ValueKind == JsonValueKind.Array)
        {
            foreach (var measure in measures.EnumerateArray())
            {
                var metric = ReadString(measure, "metric");
                if (string.IsNullOrWhiteSpace(metric))
                {
                    continue;
                }

                var (value, onNewCode) = ReadMeasureValue(measure);
                found[metric] = new MeasureItem(metric, value, SonarFormat.MeasureDisplay(metric, value), onNewCode);
            }
        }

        var items = requested.Where(found.ContainsKey).Select(metric => found[metric]).ToArray();
        var missing = requested.Where(metric => !found.ContainsKey(metric)).ToArray();
        return new MeasuresReport(key, branchName, pull, BuildMeasuresResumo(items), items, missing);
    }

    public async Task<IssueSearchReport> SearchIssuesAsync(
        string projectKey,
        string? branch,
        string? pullRequest,
        IReadOnlyList<string>? severities,
        IReadOnlyList<string>? types,
        int pageSize,
        bool onNewCode,
        CancellationToken cancellationToken)
    {
        var key = RequireProject(projectKey);
        var (branchName, pull) = RequireScope(branch, pullRequest);
        var severity = NormalizeList(severities, IssueSeverities, "Severidade");
        var type = NormalizeList(types, IssueTypes, "Tipo");
        var size = ClampPage(pageSize, 25);
        var wantHotspots = type.Contains("SECURITY_HOTSPOT");
        var issueTypes = type.Where(item => item != "SECURITY_HOTSPOT").ToArray();
        var wantIssues = type.Count == 0 || issueTypes.Length > 0;

        var issues = new List<IssueItem>();
        var total = 0;
        var truncated = false;
        var hotspotIndisponivel = false;
        IReadOnlyList<IssueFacet>? facets = null;

        if (wantIssues)
        {
            using var document = await GetAsync(
                Query(
                    "api/issues/search",
                    ("componentKeys", key),
                    ("branch", branchName),
                    ("pullRequest", pull),
                    ("resolved", "false"),
                    ("inNewCodePeriod", onNewCode ? "true" : null),
                    ("severities", severity.Count == 0 ? null : string.Join(',', severity)),
                    ("types", issueTypes.Length == 0 ? null : string.Join(',', issueTypes)),
                    ("facets", "severities,types,rules"),
                    ("additionalFields", "comments"),
                    ("ps", size.ToString()),
                    ("organization", CloudOrganization())),
                cancellationToken: cancellationToken).ConfigureAwait(false);

            var pageTotal = ReadTotal(document.RootElement, 0);
            total += pageTotal;
            if (document.RootElement.TryGetProperty("issues", out var raw) && raw.ValueKind == JsonValueKind.Array)
            {
                foreach (var issue in raw.EnumerateArray())
                {
                    issues.Add(ReadIssue(key, issue));
                }
            }

            facets = ReadFacets(document.RootElement);
            truncated |= pageTotal > issues.Count;
        }

        if (wantHotspots)
        {
            try
            {
                using var document = await GetAsync(
                    Query(
                        "api/hotspots/search",
                        ("projectKey", key),
                        ("branch", branchName),
                        ("pullRequest", pull),
                        ("status", "TO_REVIEW"),
                        ("inNewCodePeriod", onNewCode ? "true" : null),
                        ("ps", size.ToString())),
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                var before = issues.Count;
                var pageTotal = ReadTotal(document.RootElement, 0);
                var matched = 0;
                if (document.RootElement.TryGetProperty("hotspots", out var raw) && raw.ValueKind == JsonValueKind.Array)
                {
                    foreach (var hotspot in raw.EnumerateArray())
                    {
                        var item = ReadHotspot(key, hotspot);
                        if (!HotspotMatches(item.Severity, severity))
                        {
                            continue;
                        }

                        matched++;
                        issues.Add(item);
                    }
                }

                total += severity.Count == 0 ? pageTotal : matched;
                truncated |= pageTotal > (issues.Count - before);
            }
            catch (SonarException ex) when (wantIssues && ex.StatusCode is not (401 or 403))
            {
                hotspotIndisponivel = true;
            }
        }

        var blockers = issues.Count(item => item.Severity is "BLOCKER" or "CRITICAL");
        var resumo = blockers == 0
            ? $"{issues.Count} issue(s) nesta página. Total {total}."
            : $"{issues.Count} issue(s) nesta página, {blockers} Blocker/Critical. Total {total}.";
        if (onNewCode)
        {
            resumo = "Código novo. " + resumo;
        }

        var severityFacet = facets?.FirstOrDefault(item => item.Property == "severities");
        if (severityFacet is not null)
        {
            resumo += " No projeto: " + string.Join(", ", severityFacet.Values.Select(item => item.Value + " " + item.Count)) + ".";
        }

        if (truncated)
        {
            resumo += " Há mais resultados. Aumente pageSize ou refine severidade e tipo.";
        }

        string? aviso;
        if (hotspotIndisponivel)
        {
            aviso = "Security hotspots não puderam ser consultados nesta instância. Repita em sonar_search_hotspots.";
            resumo += " " + aviso;
        }
        else if (!wantHotspots)
        {
            aviso = "Para security hotspots, chame sonar_search_hotspots. Esta resposta lista só issues abertas.";
        }
        else
        {
            aviso = "Estes hotspots vieram no formato de issue. sonar_search_hotspots e sonar_show_hotspot trazem probabilidade, categoria, risco e correção.";
        }

        return new IssueSearchReport(key, branchName, pull, resumo, total, truncated, issues, onNewCode, aviso, facets);
    }

    public async Task<ExclusionsReport> CheckExclusionsAsync(string projectKey, CancellationToken cancellationToken)
    {
        var key = RequireProject(projectKey);
        var requested = ExclusionKeys.Append(IssueIgnoreKey).ToArray();
        using var document = await GetAsync(
            Query(
                "api/settings/values",
                ("component", key),
                ("keys", string.Join(',', requested))),
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var byKey = ReadSettings(document.RootElement);
        var ignoreIds = byKey.TryGetValue(IssueIgnoreKey, out var ignoreSetting)
            ? ignoreSetting.Patterns.Select(item => item.Pattern).Where(IsSettingId).Distinct(StringComparer.Ordinal).Take(20).ToArray()
            : [];
        var ignoreDetailFailed = false;
        if (ignoreIds.Length > 0)
        {
            var detailKeys = ignoreIds
                .SelectMany(id => new[]
                {
                    IssueIgnoreKey + "." + id + ".ruleKey",
                    IssueIgnoreKey + "." + id + ".resourceKey",
                })
                .ToArray();
            try
            {
                using var detail = await GetAsync(
                    Query(
                        "api/settings/values",
                        ("component", key),
                        ("keys", string.Join(',', detailKeys))),
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                foreach (var pair in ReadSettings(detail.RootElement))
                {
                    byKey[pair.Key] = pair.Value;
                }
            }
            catch (SonarException ex) when (ex.StatusCode is not (401 or 403))
            {
                ignoreDetailFailed = true;
            }
        }

        var result = ExclusionKeys
            .Select(name => byKey.TryGetValue(name, out var setting)
                ? setting
                : new ExclusionSetting(name, false, []))
            .ToArray();
        var ignored = new List<IgnoredRule>();
        if (byKey.TryGetValue("sonar.issue.ignore.allfile", out var allFile))
        {
            ignored.AddRange(allFile.Patterns.Select(item => new IgnoredRule("allfile", null, item.Pattern, item.Broad)));
        }

        foreach (var id in ignoreIds)
        {
            byKey.TryGetValue(IssueIgnoreKey + "." + id + ".ruleKey", out var ruleSetting);
            byKey.TryGetValue(IssueIgnoreKey + "." + id + ".resourceKey", out var resourceSetting);
            var resource = resourceSetting?.Patterns.FirstOrDefault();
            ignored.Add(new IgnoredRule(
                id,
                ruleSetting?.Patterns.FirstOrDefault()?.Pattern,
                resource?.Pattern,
                resource?.Broad == true));
        }

        var broad = result.SelectMany(item => item.Patterns).Count(item => item.Broad);
        var configured = result.Sum(item => item.Patterns.Count);
        var resumo = configured == 0
            ? "Nenhuma exclusão de cobertura, duplicação ou análise neste projeto."
            : broad == 0
                ? $"{configured} padrão(ões) de exclusão. Nenhum cobre a árvore inteira de código-fonte."
                : $"{configured} padrão(ões) de exclusão, {broad} amplo(s). Vale revisar se código de negócio ficou de fora.";
        if (ignored.Count > 0)
        {
            var broadRules = ignored.Count(item => item.Broad);
            resumo += broadRules == 0
                ? $" {ignored.Count} regra(s) silenciada(s)."
                : $" {ignored.Count} regra(s) silenciada(s), {broadRules} em padrão amplo.";
        }

        if (ignoreDetailFailed)
        {
            resumo += " O detalhe das regras silenciadas não veio.";
        }

        return new ExclusionsReport(key, resumo, result, ignored);
    }

    private static Dictionary<string, ExclusionSetting> ReadSettings(JsonElement root)
    {
        var byKey = new Dictionary<string, ExclusionSetting>(StringComparer.Ordinal);
        if (!root.TryGetProperty("settings", out var settings) || settings.ValueKind != JsonValueKind.Array)
        {
            return byKey;
        }

        foreach (var setting in settings.EnumerateArray())
        {
            var name = ReadString(setting, "key");
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var inherited = setting.TryGetProperty("inherited", out var flag) && flag.ValueKind == JsonValueKind.True;
            byKey[name] = new ExclusionSetting(name, inherited, ReadPatterns(setting));
        }

        return byKey;
    }

    private static bool IsSettingId(string value) =>
        value.Length is >= 1 and <= 40 && value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-');

    public async Task<BranchListReport> ListBranchesAsync(string projectKey, CancellationToken cancellationToken)
    {
        var key = RequireProject(projectKey);
        var branches = new List<BranchItem>();
        var pullRequests = new List<PullRequestItem>();
        var avisos = new List<string>();

        try
        {
            using var document = await GetAsync(
                Query("api/project_branches/list", ("project", key)),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            if (document.RootElement.TryGetProperty("branches", out var raw) && raw.ValueKind == JsonValueKind.Array)
            {
                foreach (var branch in raw.EnumerateArray())
                {
                    var name = ReadString(branch, "name");
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        continue;
                    }

                    branches.Add(new BranchItem(
                        name,
                        branch.TryGetProperty("isMain", out var main) && main.ValueKind == JsonValueKind.True,
                        ReadString(branch, "type"),
                        ReadNested(branch, "status", "qualityGateStatus"),
                        ReadString(branch, "analysisDate")));
                }
            }
        }
        catch (SonarException ex) when (ex.StatusCode is not (401 or 403))
        {
            avisos.Add(ex.Message);
        }

        try
        {
            using var document = await GetAsync(
                Query("api/project_pull_requests/list", ("project", key)),
                cancellationToken: cancellationToken).ConfigureAwait(false);
            if (document.RootElement.TryGetProperty("pullRequests", out var raw) && raw.ValueKind == JsonValueKind.Array)
            {
                foreach (var pull in raw.EnumerateArray())
                {
                    var id = ReadString(pull, "key");
                    if (string.IsNullOrWhiteSpace(id))
                    {
                        continue;
                    }

                    pullRequests.Add(new PullRequestItem(
                        id,
                        ReadString(pull, "title"),
                        ReadString(pull, "branch"),
                        ReadString(pull, "base"),
                        ReadNested(pull, "status", "qualityGateStatus"),
                        ReadString(pull, "analysisDate")));
                }
            }
        }
        catch (SonarException ex) when (ex.StatusCode is not (401 or 403))
        {
            avisos.Add(ex.Message);
        }

        var aviso = avisos.Count == 0 ? null : string.Join(" ", avisos);
        var resumo = $"{branches.Count} branch(es), {pullRequests.Count} pull request(s).";
        if (aviso is not null && branches.Count == 0 && pullRequests.Count == 0)
        {
            resumo += " Branches e pull requests exigem SonarQube Developer ou superior, ou SonarCloud.";
        }

        return new BranchListReport(key, resumo, branches, pullRequests, aviso);
    }

    private async Task<JsonDocument> GetAsync(
        string path,
        bool requireToken = true,
        CancellationToken cancellationToken = default)
    {
        if (requireToken && _options.Token is null)
        {
            throw new SonarException(
                "Token ausente. Defina SONARQUBE_TOKEN ou SONAR_TOKEN no ambiente do cliente MCP. O valor não entra no repositório.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (_options.Token is not null)
        {
            ApplyAuth(request);
        }

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SonarException("A consulta ao SonarQube excedeu o tempo limite de 30 segundos.");
        }
        catch (HttpRequestException ex)
        {
            throw new SonarException(
                "Não foi possível conectar em " + _options.HostUrl + ". " + Short(SonarOptions.Redact(ex.Message, _options.Token)));
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var reason = ExtractError(body);
                var endpoint = response.RequestMessage?.RequestUri?.AbsolutePath ?? path;
                var hint = response.StatusCode switch
                {
                    HttpStatusCode.Unauthorized => " Gere um user token. Senha de usuário não serve neste servidor.",
                    HttpStatusCode.Forbidden => " O token precisa de permissão Browse no projeto.",
                    _ => "",
                };
                throw new SonarException(
                    $"SonarQube respondeu {(int)response.StatusCode} em {endpoint}. {reason}{hint}",
                    (int)response.StatusCode);
            }

            try
            {
                return JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            }
            catch (JsonException)
            {
                throw new SonarException("A resposta do SonarQube não veio em JSON.");
            }
        }
    }

    private void ApplyAuth(HttpRequestMessage request)
    {
        var token = _options.Token ?? "";
        if (_options.AuthScheme == SonarAuthScheme.Bearer)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return;
        }

        var basic = Convert.ToBase64String(Encoding.ASCII.GetBytes(token + ":"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
    }

    private string ExtractError(string body)
    {
        var redacted = Short(SonarOptions.Redact(body, _options.Token));
        if (string.IsNullOrWhiteSpace(redacted))
        {
            return "resposta vazia.";
        }

        try
        {
            using var document = JsonDocument.Parse(redacted);
            if (document.RootElement.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array)
            {
                var messages = errors.EnumerateArray()
                    .Select(item => ReadString(item, "msg"))
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .ToArray();
                if (messages.Length > 0)
                {
                    return string.Join(" ", messages);
                }
            }

            var message = ReadString(document.RootElement, "message");
            if (!string.IsNullOrWhiteSpace(message))
            {
                return message;
            }
        }
        catch (JsonException)
        {
        }

        return redacted;
    }

    private void EnsureSonarCloudOrganization()
    {
        if (_options.IsSonarCloud && _options.Organization is null)
        {
            throw new SonarException("SonarCloud exige SONARQUBE_ORGANIZATION para buscar projetos.");
        }
    }

    private string? CloudOrganization() => _options.IsSonarCloud ? _options.Organization : null;

    private static (string? Branch, string? PullRequest) RequireScope(string? branch, string? pullRequest)
    {
        var branchName = SonarFormat.Clean(branch);
        var pull = SonarFormat.Clean(pullRequest);
        if (branchName is not null && pull is not null)
        {
            throw new SonarException("Informe branch ou pullRequest, não os dois. A API do SonarQube recusa os dois juntos.");
        }

        return (branchName, pull);
    }

    private static string RequireProject(string? projectKey)
    {
        var key = SonarFormat.Clean(projectKey);
        if (key is null)
        {
            throw new SonarException("projectKey é obrigatório. Use sonar_search_projects para descobrir a chave.");
        }

        return key;
    }

    private static IReadOnlyList<string> NormalizeList(IReadOnlyList<string>? values, IReadOnlyList<string> allowed, string label)
    {
        if (values is null || values.Count == 0)
        {
            return [];
        }

        var parsed = new List<string>();
        foreach (var value in values)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            var token = value.Trim().ToUpperInvariant();
            if (!allowed.Contains(token, StringComparer.Ordinal))
            {
                throw new SonarException($"Valor inválido para {label}: {value.Trim()}. Use {string.Join(", ", allowed)}.");
            }

            if (!parsed.Contains(token, StringComparer.Ordinal))
            {
                parsed.Add(token);
            }
        }

        return parsed;
    }

    private static int ClampPage(int pageSize, int fallback)
    {
        if (pageSize <= 0)
        {
            pageSize = fallback;
        }

        return Math.Clamp(pageSize, 1, 100);
    }

    private static string Query(string path, params (string Key, string? Value)[] pairs)
    {
        var parts = new List<string>();
        foreach (var (key, value) in pairs)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            parts.Add(Uri.EscapeDataString(key) + "=" + Uri.EscapeDataString(value));
        }

        return parts.Count == 0 ? path : path + "?" + string.Join("&", parts);
    }

    private static IssueItem ReadIssue(string projectKey, JsonElement issue)
    {
        var component = ReadString(issue, "component");
        var impacts = ReadImpacts(issue);
        return new IssueItem(
            ReadString(issue, "key") ?? "",
            ReadString(issue, "type") ?? "",
            ReadString(issue, "severity") ?? "",
            ReadString(issue, "message") ?? "",
            SonarFormat.ToFile(projectKey, component),
            ReadLine(issue),
            ReadString(issue, "rule"),
            ReadString(issue, "debt") ?? ReadString(issue, "effort"),
            ReadString(issue, "status"),
            impacts.Count == 0 ? null : impacts,
            ReadString(issue, "author"),
            ReadLatestComment(issue));
    }

    private static string? ReadLatestComment(JsonElement issue)
    {
        if (!issue.TryGetProperty("comments", out var comments) || comments.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        string? latest = null;
        foreach (var comment in comments.EnumerateArray())
        {
            var text = SonarFormat.ToPlain(ReadString(comment, "markdown") ?? ReadString(comment, "htmlText"));
            if (text is not null)
            {
                latest = SonarFormat.Clip(text, 240);
            }
        }

        return latest;
    }

    private static IReadOnlyList<IssueComment> ReadComments(JsonElement issue)
    {
        if (!issue.TryGetProperty("comments", out var comments) || comments.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var items = new List<IssueComment>();
        foreach (var comment in comments.EnumerateArray())
        {
            var text = SonarFormat.Clip(
                SonarFormat.ToPlain(ReadString(comment, "markdown") ?? ReadString(comment, "htmlText")),
                500);
            if (text is null)
            {
                continue;
            }

            items.Add(new IssueComment(ReadString(comment, "login") ?? "", text, ReadString(comment, "createdAt")));
        }

        return items;
    }

    private static List<IssueImpact> ReadImpacts(JsonElement element)
    {
        var impacts = new List<IssueImpact>();
        if (!element.TryGetProperty("impacts", out var raw) || raw.ValueKind != JsonValueKind.Array)
        {
            return impacts;
        }

        foreach (var impact in raw.EnumerateArray())
        {
            var quality = ReadString(impact, "softwareQuality");
            var severity = ReadString(impact, "severity");
            if (quality is null || severity is null)
            {
                continue;
            }

            impacts.Add(new IssueImpact(quality, severity));
        }

        return impacts;
    }

    private static IReadOnlyList<IssueFacet>? ReadFacets(JsonElement root)
    {
        if (!root.TryGetProperty("facets", out var facets) || facets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var parsed = new List<IssueFacet>();
        foreach (var facet in facets.EnumerateArray())
        {
            var name = ReadString(facet, "property");
            if (string.IsNullOrWhiteSpace(name)
                || !facet.TryGetProperty("values", out var values)
                || values.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var items = new List<IssueFacetValue>();
            foreach (var value in values.EnumerateArray())
            {
                var label = ReadString(value, "val");
                var count = value.TryGetProperty("count", out var countElement) && countElement.TryGetInt32(out var number)
                    ? number
                    : 0;
                if (string.IsNullOrWhiteSpace(label) || count <= 0)
                {
                    continue;
                }

                items.Add(new IssueFacetValue(label, count));
            }

            if (name == "rules")
            {
                items = items.OrderByDescending(item => item.Count).Take(5).ToList();
            }

            if (items.Count > 0)
            {
                parsed.Add(new IssueFacet(name, items));
            }
        }

        return parsed.Count == 0 ? null : parsed;
    }

    private static IssueItem ReadHotspot(string projectKey, JsonElement hotspot)
    {
        var probability = ReadString(hotspot, "vulnerabilityProbability") ?? "";
        var severity = probability.ToUpperInvariant() switch
        {
            "HIGH" => "CRITICAL",
            "MEDIUM" => "MAJOR",
            "LOW" => "MINOR",
            _ => probability,
        };

        return new IssueItem(
            ReadString(hotspot, "key") ?? "",
            "SECURITY_HOTSPOT",
            severity,
            ReadString(hotspot, "message") ?? "",
            SonarFormat.ToFile(projectKey, ReadString(hotspot, "component")),
            ReadLine(hotspot),
            ReadString(hotspot, "ruleKey"),
            null,
            ReadString(hotspot, "status"));
    }

    private static bool HotspotMatches(string severity, IReadOnlyList<string> severities)
    {
        if (severities.Count == 0)
        {
            return true;
        }

        if (severity == "CRITICAL")
        {
            return severities.Contains("CRITICAL") || severities.Contains("BLOCKER");
        }

        return severities.Contains(severity);
    }

    private static IReadOnlyList<ExclusionPattern> ReadPatterns(JsonElement setting)
    {
        var raw = new List<string>();
        if (setting.TryGetProperty("values", out var values) && values.ValueKind == JsonValueKind.Array)
        {
            raw.AddRange(values.EnumerateArray().Select(item => item.GetString() ?? ""));
        }
        else
        {
            var single = ReadString(setting, "value");
            if (!string.IsNullOrWhiteSpace(single))
            {
                raw.AddRange(single.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
            }
        }

        return raw
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(item =>
            {
                var broad = SonarFormat.IsBroadExclusion(item);
                return new ExclusionPattern(
                    item.Trim(),
                    broad,
                    broad ? "Padrão amplo. Pode deixar código de negócio fora da cobertura ou da análise." : null);
            })
            .ToArray();
    }

    private static (string? Value, bool OnNewCode) ReadMeasureValue(JsonElement measure)
    {
        if (measure.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.String)
        {
            return (value.GetString(), false);
        }

        if (measure.TryGetProperty("period", out var period))
        {
            var periodValue = ReadString(period, "value");
            if (periodValue is not null)
            {
                return (periodValue, true);
            }
        }

        if (measure.TryGetProperty("periods", out var periods) && periods.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in periods.EnumerateArray())
            {
                var periodValue = ReadString(item, "value");
                if (periodValue is not null)
                {
                    return (periodValue, true);
                }
            }
        }

        return (null, false);
    }

    private static string BuildMeasuresResumo(IReadOnlyList<MeasureItem> items)
    {
        string? Show(string metric) => items.FirstOrDefault(item => item.Metric == metric)?.Display;
        var parts = new List<string>();
        void Add(string label, string metric)
        {
            var value = Show(metric);
            if (value is not null)
            {
                parts.Add(label + " " + value);
            }
        }

        Add("cobertura", "coverage");
        Add("cobertura nova", "new_coverage");
        Add("confiabilidade", "reliability_rating");
        Add("segurança", "security_rating");
        Add("revisão de segurança", "security_review_rating");
        Add("hotspots revisados", "security_hotspots_reviewed");
        Add("hotspots", "security_hotspots");
        Add("hotspots novos", "new_security_hotspots");
        Add("duplicação", "duplicated_lines_density");
        Add("bugs", "bugs");
        Add("vulnerabilidades", "vulnerabilities");
        Add("code smells", "code_smells");
        Add("dívida", "sqale_index");
        return parts.Count == 0 ? "Nenhuma das métricas pedidas voltou valor." : string.Join(", ", parts) + ".";
    }

    private static int ReadTotal(JsonElement root, int fallback)
    {
        if (root.TryGetProperty("total", out var total) && total.TryGetInt32(out var direct))
        {
            return direct;
        }

        if (root.TryGetProperty("paging", out var paging)
            && paging.TryGetProperty("total", out var nested)
            && nested.TryGetInt32(out var paged))
        {
            return paged;
        }

        return fallback;
    }

    private static int? ReadLine(JsonElement element)
    {
        if (element.TryGetProperty("line", out var line) && line.TryGetInt32(out var value))
        {
            return value;
        }

        if (element.TryGetProperty("textRange", out var range)
            && range.TryGetProperty("startLine", out var start)
            && start.TryGetInt32(out var startLine))
        {
            return startLine;
        }

        return null;
    }

    private static string? ReadNested(JsonElement element, string objectName, string property)
    {
        if (!element.TryGetProperty(objectName, out var nested))
        {
            return null;
        }

        return ReadString(nested, property);
    }

    private static string? ReadString(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null,
        };
    }

    private static string Short(string text)
    {
        var compact = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return compact.Length <= 300 ? compact : compact[..300];
    }
}
