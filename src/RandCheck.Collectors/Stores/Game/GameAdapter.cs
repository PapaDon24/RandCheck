using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using RandCheck.Core.Matching;
using RandCheck.Core.Models;
using RandCheck.Core.Normalisation;

namespace RandCheck.Collectors.Stores.Game;

/// <summary>
/// Reads Game (game.co.za). The site is a single-page app that loads everything from its own
/// JSON API, so jobs keep the public page address (".../l/c/G2064" for a category,
/// ".../p/000000850014101004" for a product) and <see cref="RequestFor"/> maps it to the API:
/// a POST search for a category page, a GET for a product. Product data includes the barcode,
/// which lets the same product be matched at Makro.
/// Checked 2026-12-15: robots.txt allows all paths for "*" (Crawl-delay 1; we wait 10 s).
/// See docs/store-terms.md.
/// </summary>
public sealed partial class GameAdapter : IStoreAdapter
{
    /// <summary>Game prices and stock are per delivery zone; this is the site's default zone.</summary>
    public const string Zone = "G205";

    private static readonly Uri Site = new("https://www.game.co.za/");

    public string StoreId => "game";

    [GeneratedRegex(@"/l/c/(?<code>G\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex CategoryCodePattern();

    [GeneratedRegex(@"/p/(?<code>\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex ProductCodePattern();

    public PageRequest RequestFor(CollectJob job)
    {
        ArgumentNullException.ThrowIfNull(job);
        var api = $"https://www.game.co.za/occ/v2/game/channel/web/zone/{Zone}";

        if (job.Kind == CollectJobKind.Listing && CategoryCodePattern().Match(job.Url.AbsolutePath) is { Success: true } category)
        {
            var page = (job.Page - 1).ToString(CultureInfo.InvariantCulture);
            return new PageRequest(
                new Uri($"{api}/category/{category.Groups["code"].Value}/search?fields=DEFAULT&currentPage={page}"),
                "{\"query\":\"\"}",
                PageRequest.Json);
        }

        if (job.Kind == CollectJobKind.Product && ProductCodePattern().Match(job.Url.AbsolutePath) is { Success: true } product)
        {
            return new PageRequest(new Uri($"{api}/products/{product.Groups["code"].Value}?fields=FULL"), Accept: PageRequest.Json);
        }

        return new PageRequest(job.Url);
    }

    /// <summary>Reads one page of category search results. Page numbers in the API start at 0.</summary>
    public ListingPage ParseListing(Uri pageUrl, string html)
    {
        ArgumentNullException.ThrowIfNull(pageUrl);
        ArgumentNullException.ThrowIfNull(html);

        using var doc = Parse(html);
        if (doc is null)
        {
            return new ListingPage([], null);
        }

        var root = doc.RootElement;
        var urls = root.TryGetProperty("products", out var products) && products.ValueKind == JsonValueKind.Array
            ? products.EnumerateArray()
                .Select(p => p.GetString("url"))
                .OfType<string>()
                .Select(u => new Uri(Site, u))
                .Distinct()
                .ToList()
            : [];

        Uri? next = null;
        if (root.TryGetProperty("pagination", out var paging)
            && paging.TryGetProperty("currentPage", out var current) && current.TryGetInt32(out var currentPage)
            && paging.TryGetProperty("totalPages", out var total) && total.TryGetInt32(out var totalPages)
            && currentPage + 1 < totalPages)
        {
            // Jobs carry the public category address; the page number travels in the job itself.
            next = new UriBuilder(pageUrl) { Query = $"page={currentPage + 2}" }.Uri;
        }

        return new ListingPage(urls, next);
    }

    /// <summary>Reads one product from the product API, or null when there is no rand price.</summary>
    public Offer? ParseProduct(Uri pageUrl, string html, DateTimeOffset checkedAt)
    {
        ArgumentNullException.ThrowIfNull(pageUrl);
        ArgumentNullException.ThrowIfNull(html);

        using var doc = Parse(html);
        if (doc is null)
        {
            return null;
        }

        var product = doc.RootElement;
        var code = product.GetString("code");
        var name = product.GetString("name");
        if (code is null || name is null
            || !product.TryGetProperty("price", out var price)
            || price.GetString("currencyIso") != "ZAR"
            || !price.TryGetProperty("value", out var value) || !value.TryGetDecimal(out var amount) || amount <= 0)
        {
            return null;
        }

        var url = product.GetString("url") is { } path ? new Uri(Site, path) : new Uri(pageUrl.GetLeftPart(UriPartial.Path));

        return new Offer(
            Id: $"{StoreId}:{code}",
            StoreId: StoreId,
            StoreProductId: code,
            ProductId: Barcode.ToProductId(product.GetString("ean")),
            Title: name,
            Brand: product.GetString("brand"),
            Category: product.GetString("categoryL3") ?? product.GetString("categoryL2"),
            Size: PackSizeParser.Parse(name),
            Url: url,
            PriceZar: amount,
            InStock: InStock(product),
            CheckedAt: checkedAt);
    }

    private static bool InStock(JsonElement product)
    {
        if (!product.TryGetProperty("stock", out var stock))
        {
            return false;
        }

        if (stock.GetString("stockLevelStatus") is { } status)
        {
            return !status.Equals("outOfStock", StringComparison.OrdinalIgnoreCase);
        }

        return stock.TryGetProperty("stockLevel", out var level) && level.TryGetInt32(out var n) && n > 0;
    }

    private static JsonDocument? Parse(string json)
    {
        try
        {
            var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                return doc;
            }

            doc.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
