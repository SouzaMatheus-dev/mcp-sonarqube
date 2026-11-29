namespace SonarQube.McpServer.Models;

public sealed record ScannerReport(
    string ProjectKey,
    string? Branch,
    string? PullRequest,
    string Estado,
    bool Confiavel,
    string? Revision,
    string? AnalyzedAt,
    string? ErrorMessage,
    IReadOnlyList<string> Warnings,
    string Resumo);

public sealed record NewCodePeriodReport(
    string ProjectKey,
    string? Branch,
    string? PullRequest,
    string Type,
    string? Value,
    bool Inherited,
    string Resumo);

public sealed record GateFile(
    string File,
    string Metric,
    string? Value,
    string? Display,
    string? Extra);

public sealed record GateFilesReport(
    string ProjectKey,
    string? Branch,
    string? PullRequest,
    string Metric,
    string Resumo,
    IReadOnlyList<GateFile> Files);
