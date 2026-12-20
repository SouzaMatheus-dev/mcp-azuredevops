using System.Text.RegularExpressions;

namespace McpAzureDevOps.Services;

public static partial class BuildLogErrors
{
    public static List<string> Extract(IReadOnlyList<string> lines, int maxLines, int contextLines)
    {
        var picked = new SortedSet<int>();
        for (var i = 0; i < lines.Count && picked.Count < maxLines; i++)
        {
            var line = StripTimestamp(lines[i]);
            if (Noise().IsMatch(line) || !ErrorLine().IsMatch(line))
            {
                continue;
            }

            for (var j = i; j <= Math.Min(lines.Count - 1, i + contextLines) && picked.Count < maxLines; j++)
            {
                if (!string.IsNullOrWhiteSpace(lines[j]) && !Noise().IsMatch(lines[j]))
                {
                    picked.Add(j);
                }
            }
        }

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var index in picked)
        {
            var text = StripTimestamp(lines[index]).TrimEnd();
            if (seen.Add(text))
            {
                result.Add(text.Length > 500 ? text[..500] + "…" : text);
            }
        }

        return result;
    }

    public static string StripTimestamp(string line) => Timestamp().Replace(line, string.Empty);

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?Z\s?")]
    private static partial Regex Timestamp();

    [GeneratedRegex(
        @"##\[error\]|\berror\s+[A-Z]{2,}\d{2,}\b|:\s*error\b|^\s*error\b|\bfatal\b|\bFAILED\b|\[FAIL\]|^\s*Failed\s+\S|^\s*(X|✕|✗|×)\s|npm ERR!|Exception\b|Test Run Failed|Build FAILED|exited with code [1-9]|exit code [1-9]|Process completed with exit code [1-9]|Quality Gate (status: )?(ERROR|FAILED)",
        RegexOptions.IgnoreCase)]
    private static partial Regex ErrorLine();

    [GeneratedRegex(@"\b0 (error|failed)|errors?:\s*0\b|failed:\s*0\b|-warnaserror|TreatWarningsAsErrors|continueOnError|##\[debug\]", RegexOptions.IgnoreCase)]
    private static partial Regex Noise();
}
