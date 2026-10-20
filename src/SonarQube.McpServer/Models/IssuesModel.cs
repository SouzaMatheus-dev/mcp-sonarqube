namespace SonarQube.McpServer.Models;

public sealed record IssueItem(
    string Key,
    string Type,
    string Severity,
    string Message,
    string File,
    int? Line,
    string? Rule,
    string? Debt,
    string? Status);

public sealed record IssueSearchReport(
    string ProjectKey,
    string? Branch,
    string? PullRequest,
    string Resumo,
    int Total,
    bool HasMore,
    IReadOnlyList<IssueItem> Issues);
