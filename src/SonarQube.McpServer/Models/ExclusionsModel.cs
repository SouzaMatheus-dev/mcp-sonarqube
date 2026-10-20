namespace SonarQube.McpServer.Models;

public sealed record ExclusionPattern(string Pattern, bool Broad, string? Note);

public sealed record ExclusionSetting(string Key, bool Inherited, IReadOnlyList<ExclusionPattern> Patterns);

public sealed record ExclusionsReport(
    string ProjectKey,
    string Resumo,
    IReadOnlyList<ExclusionSetting> Settings);
