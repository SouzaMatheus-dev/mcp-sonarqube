namespace SonarQube.McpServer.Models;

public sealed record IssueImpact(string SoftwareQuality, string Severity);

public sealed record IssueItem(
    string Key,
    string Type,
    string Severity,
    string Message,
    string File,
    int? Line,
    string? Rule,
    string? Debt,
    string? Status,
    IReadOnlyList<IssueImpact>? Impacts = null,
    string? Author = null,
    string? LatestComment = null);

public sealed record IssueComment(string Login, string Text, string? CreatedAt);

public sealed record IssueDetail(
    string Key,
    string Type,
    string Severity,
    string Message,
    string File,
    int? Line,
    string? Rule,
    string? Author,
    string? Status,
    string? Snippet,
    IReadOnlyList<IssueComment> Comments,
    string? HowToFix,
    string Orientacao,
    string? Aviso);

public sealed record IssueFacetValue(string Value, int Count);

public sealed record IssueFacet(string Property, IReadOnlyList<IssueFacetValue> Values);

public sealed record IssueSearchReport(
    string ProjectKey,
    string? Branch,
    string? PullRequest,
    string Resumo,
    int Total,
    bool HasMore,
    IReadOnlyList<IssueItem> Issues,
    bool OnNewCode = false,
    string? Aviso = null,
    IReadOnlyList<IssueFacet>? Facets = null);
