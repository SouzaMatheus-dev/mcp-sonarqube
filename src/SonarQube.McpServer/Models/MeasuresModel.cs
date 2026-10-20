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
        "sqale_index",
        "new_technical_debt",
        "duplicated_lines_density",
        "code_smells",
        "bugs",
        "vulnerabilities",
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
