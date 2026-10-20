using SonarQube.McpServer.Models;

namespace SonarQube.McpServer.Clients;

public interface ISonarClient
{
    Task<ConnectionReport> ValidateAsync(CancellationToken cancellationToken);

    Task<ProjectSearchReport> SearchProjectsAsync(string? query, int pageSize, CancellationToken cancellationToken);

    Task<QualityGateReport> GetQualityGateAsync(
        string projectKey,
        string? branch,
        string? pullRequest,
        CancellationToken cancellationToken);

    Task<MeasuresReport> GetMeasuresAsync(
        string projectKey,
        string? branch,
        string? pullRequest,
        IReadOnlyList<string>? metricKeys,
        CancellationToken cancellationToken);

    Task<IssueSearchReport> SearchIssuesAsync(
        string projectKey,
        string? branch,
        string? pullRequest,
        IReadOnlyList<string>? severities,
        IReadOnlyList<string>? types,
        int pageSize,
        CancellationToken cancellationToken);

    Task<ExclusionsReport> CheckExclusionsAsync(string projectKey, CancellationToken cancellationToken);

    Task<BranchListReport> ListBranchesAsync(string projectKey, CancellationToken cancellationToken);
}
