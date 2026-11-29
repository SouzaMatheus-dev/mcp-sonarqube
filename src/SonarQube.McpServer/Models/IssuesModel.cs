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
    IReadOnlyList<IssueImpact>? Impacts = null);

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
