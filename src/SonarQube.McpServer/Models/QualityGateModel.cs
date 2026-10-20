namespace SonarQube.McpServer.Models;

public sealed record QualityGateCondition(
    string Metric,
    string Status,
    string SonarStatus,
    string? Actual,
    string? Threshold,
    string? Comparator);

public sealed record QualityGateReport(
    string ProjectKey,
    string? Branch,
    string? PullRequest,
    string Status,
    string SonarStatus,
    string Resumo,
    IReadOnlyList<QualityGateCondition> FailedConditions,
    IReadOnlyList<QualityGateCondition> Conditions);
