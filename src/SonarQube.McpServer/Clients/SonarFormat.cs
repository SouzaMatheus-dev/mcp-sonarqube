namespace SonarQube.McpServer.Clients;

internal static class SonarFormat
{
    private static readonly HashSet<string> PercentMetrics = new(StringComparer.Ordinal)
    {
        "coverage",
        "new_coverage",
        "duplicated_lines_density",
        "new_duplicated_lines_density",
        "new_security_hotspots_reviewed",
    };

    private static readonly HashSet<string> SourceExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "cs", "java", "kt", "kts", "js", "jsx", "ts", "tsx", "py", "go", "php", "rb",
        "scala", "cpp", "c", "h", "hpp", "vb", "fs", "sql", "vue",
    };

    public static string MapGate(string? sonarStatus) =>
        sonarStatus?.Trim().ToUpperInvariant() switch
        {
            "OK" => "PASSED",
            "ERROR" => "FAILED",
            "WARN" => "WARN",
            null or "" => "UNKNOWN",
            var other => other,
        };

    public static string? MeasureDisplay(string metric, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (metric.Contains("rating", StringComparison.Ordinal))
        {
            var letter = value switch
            {
                "1.0" or "1" or "1.00" => "A",
                "2.0" or "2" or "2.00" => "B",
                "3.0" or "3" or "3.00" => "C",
                "4.0" or "4" or "4.00" => "D",
                "5.0" or "5" or "5.00" => "E",
                _ => null,
            };
            return letter is null ? value : $"{letter} ({value})";
        }

        if (metric is "sqale_index" or "new_technical_debt"
            && int.TryParse(value, out var minutes))
        {
            return FormatMinutes(minutes);
        }

        if (PercentMetrics.Contains(metric) && !value.Contains('%', StringComparison.Ordinal))
        {
            return value + "%";
        }

        return value;
    }

    public static string FormatMinutes(int minutes)
    {
        if (minutes < 60)
        {
            return minutes + "min";
        }

        var hours = minutes / 60;
        var rest = minutes % 60;
        return rest == 0 ? hours + "h" : $"{hours}h {rest}min";
    }

    public static string ToFile(string projectKey, string? component)
    {
        if (string.IsNullOrWhiteSpace(component))
        {
            return "";
        }

        var prefix = projectKey + ":";
        if (component.StartsWith(prefix, StringComparison.Ordinal))
        {
            return component[prefix.Length..];
        }

        var index = component.IndexOf(':');
        return index >= 0 && index < component.Length - 1
            ? component[(index + 1)..]
            : component;
    }

    public static bool IsBroadExclusion(string pattern)
    {
        var normalized = pattern.Trim().Replace('\\', '/');
        if (normalized.Length == 0)
        {
            return false;
        }

        if (normalized is "*" or "**" or "**/*" or "**/*.*" or "**/**" or "**/*/**")
        {
            return true;
        }

        var name = normalized.StartsWith("**/", StringComparison.Ordinal) ? normalized[3..] : normalized;
        if (!name.StartsWith("*.", StringComparison.Ordinal))
        {
            return false;
        }

        var extension = name[2..];
        return !extension.Contains('/') && !extension.Contains('*') && SourceExtensions.Contains(extension);
    }

    public static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
