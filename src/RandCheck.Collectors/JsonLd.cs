using System.Text.Json;
using AngleSharp.Html.Parser;

namespace RandCheck.Collectors;

/// <summary>Reads schema.org JSON-LD blocks (structured data meant for search engines) from a page.</summary>
internal static class JsonLd
{
    private static readonly HtmlParser Parser = new();

    /// <summary>Returns every JSON-LD object on the page whose @type matches, flattening top-level arrays.</summary>
    public static IReadOnlyList<JsonElement> FindByType(string html, string type)
    {
        using var document = Parser.ParseDocument(html);
        var results = new List<JsonElement>();

        foreach (var script in document.QuerySelectorAll("script[type='application/ld+json']"))
        {
            JsonElement root;
            try
            {
                using var json = JsonDocument.Parse(script.TextContent);
                root = json.RootElement.Clone();
            }
            catch (JsonException)
            {
                continue; // A broken block on the page should not stop the others.
            }

            var candidates = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToList() : [root];
            results.AddRange(candidates.Where(c => HasType(c, type)));
        }

        return results;
    }

    public static string? GetString(this JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool HasType(JsonElement element, string type) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty("@type", out var t)
        && ((t.ValueKind == JsonValueKind.String && t.GetString() == type)
            || (t.ValueKind == JsonValueKind.Array && t.EnumerateArray().Any(x => x.GetString() == type)));
}
