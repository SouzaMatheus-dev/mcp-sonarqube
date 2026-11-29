namespace SonarQube.McpServer.Models;

public sealed record ExclusionPattern(string Pattern, bool Broad, string? Note);

public sealed record ExclusionSetting(string Key, bool Inherited, IReadOnlyList<ExclusionPattern> Patterns);

public sealed record IgnoredRule(string Id, string? RuleKey, string? Resource, bool Broad);

public sealed record ExclusionsReport(
    string ProjectKey,
    string Resumo,
    IReadOnlyList<ExclusionSetting> Settings,
    IReadOnlyList<IgnoredRule> IgnoredRules);
