namespace SonarQube.McpServer.Models;

public sealed record ReviewReport(
    string ProjectKey,
    string? Branch,
    string? PullRequest,
    string Veredito,
    string Resumo,
    string? AnalyzedAt,
    string? ProjectVersion,
    string? QualityGate,
    bool HotspotsOnNewCode,
    bool IssuesOnNewCode,
    IReadOnlyList<string> Bloqueios,
    IReadOnlyList<string> Atencoes,
    IReadOnlyList<HotspotItem> Hotspots,
    IReadOnlyList<IssueItem> Issues,
    IReadOnlyList<string> ProximosPassos,
    IReadOnlyList<string> Avisos);
