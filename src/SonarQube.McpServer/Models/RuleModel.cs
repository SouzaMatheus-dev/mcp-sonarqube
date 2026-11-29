namespace SonarQube.McpServer.Models;

public sealed record RuleDetail(
    string Key,
    string Name,
    string? Language,
    string? Type,
    string? Severity,
    IReadOnlyList<IssueImpact> Impacts,
    string? Risk,
    string? Assess,
    string? HowToFix,
    string Orientacao);
