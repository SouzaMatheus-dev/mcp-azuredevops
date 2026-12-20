using System.Globalization;
using System.Text.Json;

namespace McpAzureDevOps.Services;

internal static class JsonRead
{
    public static JsonElement Prop(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) ? value : default;

    public static string? Str(JsonElement element, string property) =>
        Prop(element, property) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    public static string? Text(JsonElement element, string property) => Prop(element, property) switch
    {
        { ValueKind: JsonValueKind.String } value => value.GetString(),
        { ValueKind: JsonValueKind.Number } value => value.GetRawText(),
        _ => null,
    };

    public static int? Int(JsonElement element, string property) =>
        Prop(element, property) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number) ? number : null;

    public static double? Number(JsonElement element, string property) => Prop(element, property) switch
    {
        { ValueKind: JsonValueKind.Number } value => value.GetDouble(),
        { ValueKind: JsonValueKind.String } value when double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => null,
    };

    public static DateTime? Date(JsonElement element, string property) =>
        Str(element, property) is { } text && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
            ? date
            : null;

    public static DateTime? Day(JsonElement element, string property) =>
        Str(element, property) is { } text && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date)
            ? date.Date
            : null;

    public static IEnumerable<JsonElement> Items(JsonElement element, string property = "value") =>
        Prop(element, property) is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray() : [];
}
