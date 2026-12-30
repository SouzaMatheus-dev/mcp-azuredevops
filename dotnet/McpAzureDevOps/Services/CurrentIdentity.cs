using System.Text.Json;

namespace McpAzureDevOps.Services;

public sealed record CurrentIdentity(
    string Id,
    string? DisplayName,
    string? Account,
    string? Descriptor,
    string? AuthorizedUserId)
{
    public bool IsImpersonated => AuthorizedUserId is not null && !string.Equals(AuthorizedUserId, Id, StringComparison.OrdinalIgnoreCase);

    public static async Task<CurrentIdentity> GetAsync(AzureDevOpsClient client)
    {
        using var doc = JsonDocument.Parse(await client.GetAsync("_apis/connectionData", apiVersion: "7.1-preview.1"));
        if (!doc.RootElement.TryGetProperty("authenticatedUser", out var user) || Text(user, "id") is not { } id)
        {
            throw new InvalidOperationException("connectionData não retornou authenticatedUser; verifique a autenticação.");
        }

        var account = user.TryGetProperty("properties", out var properties)
            && properties.TryGetProperty("Account", out var accountProperty)
                ? Text(accountProperty, "$value")
                : null;
        var authorized = doc.RootElement.TryGetProperty("authorizedUser", out var authorizedUser) ? Text(authorizedUser, "id") : null;
        return new CurrentIdentity(
            id,
            Text(user, "providerDisplayName") ?? Text(user, "customDisplayName"),
            account,
            Text(user, "subjectDescriptor") ?? Text(user, "descriptor"),
            authorized);
    }

    private static string? Text(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
