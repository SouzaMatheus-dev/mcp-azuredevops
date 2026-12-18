namespace McpAzureDevOps.Services;

internal static class QueryParams
{
    public static Dictionary<string, string?> Of(params (string Key, object? Value)[] pairs)
    {
        var query = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in pairs)
        {
            if (value is null)
            {
                continue;
            }

            var text = value.ToString();
            if (!string.IsNullOrWhiteSpace(text))
            {
                query[key] = text;
            }
        }

        return query;
    }
}
