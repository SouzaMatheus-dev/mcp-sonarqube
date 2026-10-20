using SonarQube.McpServer.Clients;

namespace SonarQube.McpServer.Configuration;

public enum SonarAuthScheme
{
    Basic,
    Bearer,
}

public sealed class SonarOptions
{
    private SonarOptions(
        string hostUrl,
        string? token,
        string? organization,
        SonarAuthScheme authScheme,
        bool skipTlsVerify)
    {
        var uri = Normalize(hostUrl);
        BaseUri = uri;
        HostUrl = uri.GetLeftPart(UriPartial.Authority) + uri.AbsolutePath.TrimEnd('/');
        Token = string.IsNullOrWhiteSpace(token) ? null : token.Trim();
        Organization = string.IsNullOrWhiteSpace(organization) ? null : organization.Trim();
        AuthScheme = authScheme;
        SkipTlsVerify = skipTlsVerify;
    }

    public string HostUrl { get; }

    public Uri BaseUri { get; }

    public string? Token { get; }

    public string? Organization { get; }

    public SonarAuthScheme AuthScheme { get; }

    public bool SkipTlsVerify { get; }

    public bool IsSonarCloud =>
        BaseUri.Host.Contains("sonarcloud.io", StringComparison.OrdinalIgnoreCase);

    public static SonarOptions Create(
        string hostUrl,
        string? token = null,
        string? organization = null,
        SonarAuthScheme authScheme = SonarAuthScheme.Basic,
        bool skipTlsVerify = false) =>
        new(hostUrl, token, organization, authScheme, skipTlsVerify);

    public static SonarOptions FromEnvironment()
    {
        var host = First("SONARQUBE_HOST_URL", "SONAR_HOST_URL") ?? "http://localhost:9000";
        var token = First("SONARQUBE_TOKEN", "SONAR_TOKEN");
        var organization = First("SONARQUBE_ORGANIZATION", "SONAR_ORGANIZATION");
        var auth = First("SONARQUBE_AUTH", "SONAR_AUTH");
        var scheme = auth?.Trim().ToLowerInvariant() switch
        {
            null or "" or "basic" => SonarAuthScheme.Basic,
            "bearer" => SonarAuthScheme.Bearer,
            _ => throw new SonarException("SONARQUBE_AUTH deve ser basic ou bearer."),
        };

        return new(host, token, organization, scheme, ParseBool(First("SONARQUBE_SKIP_TLS_VERIFY", "SONAR_SKIP_TLS_VERIFY")));
    }

    public static string Redact(string? text, string? token)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        if (string.IsNullOrEmpty(token))
        {
            return text;
        }

        var redacted = text.Replace(token, "[token omitido]", StringComparison.Ordinal);
        var basic = Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes(token + ":"));
        return redacted.Replace(basic, "[token omitido]", StringComparison.Ordinal);
    }

    private static Uri Normalize(string hostUrl)
    {
        var raw = hostUrl.Trim();
        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new SonarException(
                "SONARQUBE_HOST_URL inválida. Use uma URL absoluta, por exemplo http://localhost:9000.");
        }

        var builder = new UriBuilder(uri)
        {
            UserName = "",
            Password = "",
            Query = "",
            Fragment = "",
        };

        if (!builder.Path.EndsWith('/'))
        {
            builder.Path += "/";
        }

        return builder.Uri;
    }

    private static string? First(string primary, string alias)
    {
        var value = EmptyToNull(Environment.GetEnvironmentVariable(primary))
            ?? EmptyToNull(Environment.GetEnvironmentVariable(alias));
        return value;
    }

    private static string? EmptyToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool ParseBool(string? raw) =>
        raw?.Trim().ToLowerInvariant() is "1" or "true" or "yes" or "sim";
}
