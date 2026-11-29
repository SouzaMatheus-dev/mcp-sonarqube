using System.Net;
using System.Text.RegularExpressions;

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
        "security_hotspots_reviewed",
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

    public static string? ToPlain(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return null;
        }

        var text = html.Trim();
        text = Regex.Replace(text, @"<\s*br\s*/?\s*>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"</\s*(p|div|h[1-6]|li|tr)\s*>", "\n", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, @"<\s*li[^>]*>", "- ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<[^>]+>", "");
        text = WebUtility.HtmlDecode(text);
        text = Regex.Replace(text, "<[^>]+>", "");
        text = text.Replace('\u00a0', ' ');
        text = Regex.Replace(text, @"[ \t]+\n", "\n");
        text = Regex.Replace(text, @"\n{3,}", "\n\n");
        text = Regex.Replace(text, @"[ \t]{2,}", " ");
        text = text.Trim();
        return text.Length == 0 ? null : text;
    }

    public static string? Clip(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max].TrimEnd() + "...";
    }

    public static int ProbabilityRank(string probability) =>
        probability switch
        {
            "HIGH" => 0,
            "MEDIUM" => 1,
            "LOW" => 2,
            _ => 3,
        };

    public static string CategoryLabel(string? category) =>
        category switch
        {
            "sql-injection" => "injeção de SQL",
            "command-injection" => "injeção de comando",
            "path-traversal-injection" => "path traversal",
            "ldap-injection" => "injeção de LDAP",
            "xpath-injection" => "injeção de XPath",
            "rce" => "execução de código",
            "dos" => "negação de serviço",
            "ssrf" => "SSRF",
            "csrf" => "CSRF",
            "xss" => "XSS",
            "log-injection" => "injeção de log",
            "http-response-splitting" => "divisão de resposta HTTP",
            "open-redirect" => "redirecionamento aberto",
            "weak-cryptography" => "criptografia fraca",
            "auth" => "autenticação",
            "insecure-conf" => "configuração insegura",
            "file-manipulation" => "manipulação de arquivo",
            "others" or "other" => "outros",
            null or "" => "sem categoria",
            _ => category,
        };
}
