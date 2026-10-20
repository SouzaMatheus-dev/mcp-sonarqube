namespace SonarQube.McpServer.Models;

public sealed record BranchItem(
    string Name,
    bool IsMain,
    string? Type,
    string? QualityGate,
    string? AnalysisDate);

public sealed record PullRequestItem(
    string Key,
    string? Title,
    string? Branch,
    string? Base,
    string? QualityGate,
    string? AnalysisDate);

public sealed record BranchListReport(
    string ProjectKey,
    string Resumo,
    IReadOnlyList<BranchItem> Branches,
    IReadOnlyList<PullRequestItem> PullRequests,
    string? Aviso);
