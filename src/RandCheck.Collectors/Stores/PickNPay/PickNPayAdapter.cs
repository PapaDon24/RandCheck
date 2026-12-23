using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using RandCheck.Core.Matching;
using RandCheck.Core.Models;
using RandCheck.Core.Normalisation;

namespace RandCheck.Collectors.Stores.PickNPay;

/// <summary>
/// Reads Pick n Pay (pnp.co.za). The site is a single-page app (SAP Commerce) that loads products
/// from its own JSON API, so jobs keep the public page address (".../c/food-cupboard-423144840"
/// for a category, ".../p/000000000000187236_EA" for a product) and <see cref="RequestFor"/> maps
/// it to the API call the category or product page itself makes. Product details include the
/// barcode, which lets the same product be matched at other stores.
/// Checked 2026-12-23: robots.txt allows product and category pages, asks for Crawl-delay 10
/// and Visit-time 0400-0845 UTC. See docs/store-terms.md.
/// </summary>
public sealed partial class PickNPayAdapter : IStoreAdapter
{
    /// <summary>Prices and stock are per store; the API needs one. This is the store the site uses by default.</summary>
    public const string StoreCode = "WC44";

    /// <summary>Products per listing page.</summary>
    public const int PageSize = 50;

    private const string Api = "https://www.pnp.co.za/pnphybris/v2/pnp-spa";
    private static readonly Uri Site = new("https://www.pnp.co.za/");

    public string StoreId => "pnp";

    [GeneratedRegex(@"/c/(?<code>[a-z0-9-]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex CategoryCodePattern();

    [GeneratedRegex(@"/p/(?<code>[0-9]+_[A-Z]+)$", RegexOptions.CultureInvariant)]
    private static partial Regex ProductCodePattern();

    public PageRequest RequestFor(CollectJob job)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (job.Kind == CollectJobKind.Listing && CategoryCodePattern().Match(job.Url.AbsolutePath) is { Success: true } category)
        {
            var query = Uri.EscapeDataString($":relevance:allCategories:{category.Groups["code"].Value}");
            var page = (job.Page - 1).ToString(CultureInfo.InvariantCulture);
            return new PageRequest(
                new Uri($"{Api}/products/search?fields=products(code,name,url,price(FULL),stock(FULL)),pagination(DEFAULT)"
                    + $"&query={query}&pageSize={PageSize}&currentPage={page}&storeCode={StoreCode}"),
                "{}",
                PageRequest.Json);
        }

        if (job.Kind == CollectJobKind.Product && ProductCodePattern().Match(job.Url.AbsolutePath) is { Success: true } product)
        {
            return new PageRequest(
                new Uri($"{Api}/products/{product.Groups["code"].Value}?fields=FULL&storeCode={StoreCode}&scope=details"),
                Accept: PageRequest.Json);
        }

        return new PageRequest(job.Url);
    }

    /// <summary>Reads one page of category results. Page numbers in the API start at 0.</summary>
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
                .Select(p => p.GetString("code"))
                .OfType<string>()
                .Where(code => ProductCodePattern().IsMatch($"/p/{code}"))
                .Select(code => new Uri(Site, $"p/{code}"))
                .Distinct()
                .ToList()
            : [];

        Uri? next = null;
        if (root.TryGetProperty("pagination", out var paging)
            && paging.TryGetProperty("currentPage", out var current) && current.TryGetInt32(out var currentPage)
            && paging.TryGetProperty("totalPages", out var total) && total.TryGetInt32(out var totalPages)
            && currentPage + 1 < totalPages)
        {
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

        return new Offer(
            Id: $"{StoreId}:{code}",
            StoreId: StoreId,
            StoreProductId: code,
            ProductId: Barcode.ToProductId(DisplayValue(product, "Barcode")),
            Title: name,
            Brand: product.GetString("brand"),
            Category: LastCategory(product),
            Size: PackSizeParser.Parse(name),
            Url: new Uri(Site, $"p/{code}"),
            PriceZar: amount,
            InStock: InStock(product),
            CheckedAt: checkedAt);
    }

    // productDetailsDisplayInfoResponse.productDetailDisplayInfos[].displayInfoFields[] { name, values[] { value } }
    private static string? DisplayValue(JsonElement product, string field)
    {
        if (!product.TryGetProperty("productDetailsDisplayInfoResponse", out var response)
            || !response.TryGetProperty("productDetailDisplayInfos", out var infos) || infos.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        return infos.EnumerateArray()
            .Where(info => info.TryGetProperty("displayInfoFields", out var f) && f.ValueKind == JsonValueKind.Array)
            .SelectMany(info => info.GetProperty("displayInfoFields").EnumerateArray())
            .Where(f => f.GetString("name") == field && f.TryGetProperty("values", out var v) && v.ValueKind == JsonValueKind.Array)
            .SelectMany(f => f.GetProperty("values").EnumerateArray())
            .Select(v => v.GetString("value"))
            .FirstOrDefault(v => v is not null);
    }

    private static string? LastCategory(JsonElement product) =>
        product.TryGetProperty("categories", out var categories) && categories.ValueKind == JsonValueKind.Array
            ? categories.EnumerateArray().Select(c => c.GetString("name")).LastOrDefault(n => n is not null)
            : null;

    private static bool InStock(JsonElement product)
    {
        if (product.TryGetProperty("stock", out var stock) && stock.GetString("stockLevelStatus") is { } status)
        {
            return !status.Equals("outOfStock", StringComparison.OrdinalIgnoreCase);
        }

        return product.TryGetProperty("inStockIndicator", out var flag) && flag.ValueKind == JsonValueKind.True;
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
