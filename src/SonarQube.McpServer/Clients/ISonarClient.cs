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
        bool onNewCode,
        CancellationToken cancellationToken);

    Task<HotspotSearchReport> SearchHotspotsAsync(
        string projectKey,
        string? branch,
        string? pullRequest,
        string? status,
        string? resolution,
        string? category,
        bool onNewCode,
        string? file,
        IReadOnlyList<string>? probabilities,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    Task<HotspotDetail> GetHotspotAsync(string hotspotKey, CancellationToken cancellationToken);

    Task<RuleDetail> GetRuleAsync(string ruleKey, CancellationToken cancellationToken);

    Task<ReviewReport> ReviewAsync(
        string projectKey,
        string? branch,
        string? pullRequest,
        CancellationToken cancellationToken);

    Task<ExclusionsReport> CheckExclusionsAsync(string projectKey, CancellationToken cancellationToken);

    Task<BranchListReport> ListBranchesAsync(string projectKey, CancellationToken cancellationToken);
}
