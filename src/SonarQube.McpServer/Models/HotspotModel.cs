namespace SonarQube.McpServer.Models;

public sealed record HotspotItem(
    string Key,
    string Message,
    string File,
    int? Line,
    string? Rule,
    string Probability,
    string? SecurityCategory,
    string Status,
    string? Resolution,
    string? Assignee);

public sealed record HotspotSearchReport(
    string ProjectKey,
    string? Branch,
    string? PullRequest,
    string Resumo,
    int Total,
    int Page,
    bool HasMore,
    int High,
    int Medium,
    int Low,
    IReadOnlyList<HotspotItem> Hotspots,
    string ProximaAcao);

public sealed record HotspotDetail(
    string Key,
    string? ProjectKey,
    string Message,
    string File,
    int? Line,
    string Status,
    string? Resolution,
    string Probability,
    string? SecurityCategory,
    string? RuleKey,
    string? RuleName,
    string? Risk,
    string? Vulnerability,
    string? HowToFix,
    string? Snippet,
    string Orientacao,
    string? Aviso);
