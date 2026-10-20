namespace SonarQube.McpServer.Models;

public sealed record ProjectItem(string Key, string Name);

public sealed record ProjectSearchReport(
    string? Query,
    string Resumo,
    int Total,
    IReadOnlyList<ProjectItem> Projects);

public sealed record ConnectionReport(
    string Host,
    string? Organization,
    string Auth,
    bool Authenticated,
    string? SystemStatus,
    string? Version,
    string Resumo);
