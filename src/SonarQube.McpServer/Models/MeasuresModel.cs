namespace SonarQube.McpServer.Models;

public static class SonarMetrics
{
    public static readonly string[] Default =
    [
        "new_coverage",
        "coverage",
        "new_reliability_rating",
        "reliability_rating",
        "new_security_rating",
        "security_rating",
        "new_security_hotspots_reviewed",
        "security_hotspots_reviewed",
        "security_review_rating",
        "new_security_review_rating",
        "security_hotspots",
        "new_security_hotspots",
        "new_bugs",
        "bugs",
        "new_vulnerabilities",
        "vulnerabilities",
        "new_code_smells",
        "code_smells",
        "new_maintainability_rating",
        "sqale_rating",
        "sqale_index",
        "new_technical_debt",
        "new_duplicated_lines_density",
        "duplicated_lines_density",
    ];
}

public sealed record MeasureItem(string Metric, string? Value, string? Display, bool OnNewCode);

public sealed record MeasuresReport(
    string ProjectKey,
    string? Branch,
    string? PullRequest,
    string Resumo,
    IReadOnlyList<MeasureItem> Measures,
    IReadOnlyList<string> Missing);
