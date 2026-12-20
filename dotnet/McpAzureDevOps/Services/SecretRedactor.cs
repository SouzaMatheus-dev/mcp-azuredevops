using System.Text.RegularExpressions;

namespace McpAzureDevOps.Services;

public static partial class SecretRedactor
{
    private static readonly Regex Bearer = BearerRegex();
    private static readonly Regex Basic = BasicRegex();
    private static readonly Regex PatLike = PatLikeRegex();

    public static string Redact(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value ?? string.Empty;
        }

        var redacted = Bearer.Replace(value, "Authorization: Bearer [REDACTED]");
        redacted = Basic.Replace(redacted, "Authorization: Basic [REDACTED]");
        redacted = PatLike.Replace(redacted, "$1[REDACTED]");
        return redacted;
    }

    [GeneratedRegex(@"Authorization:\s*Bearer\s+[^\s""']+", RegexOptions.IgnoreCase)]
    private static partial Regex BearerRegex();

    [GeneratedRegex(@"Authorization:\s*Basic\s+[^\s""']+", RegexOptions.IgnoreCase)]
    private static partial Regex BasicRegex();

    // Pagination keys such as $skiptoken and continuationToken are preceded by a letter and must survive redaction.
    [GeneratedRegex(@"((?<![a-z])(?:pat|token|secret|password|apikey)\s*[:=]\s*)[^\s""'&,;}\]]+", RegexOptions.IgnoreCase)]
    private static partial Regex PatLikeRegex();
}
