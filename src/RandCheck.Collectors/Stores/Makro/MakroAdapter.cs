using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using RandCheck.Core.Matching;
using RandCheck.Core.Models;
using RandCheck.Core.Normalisation;

namespace RandCheck.Collectors.Stores.Makro;

/// <summary>
/// Reads Makro (makro.co.za) pages. Product pages carry schema.org Product data with the
/// price in rand; category pages carry an ItemList of product links and "Page X of Y".
/// Checked 2026-12-10: robots.txt allows product and category pages, and the terms of use
/// contain no clause against automated collection. See docs/store-terms.md.
/// </summary>
public sealed partial class MakroAdapter : IStoreAdapter
{
    // schema.org barcode properties, most common first.
    private static readonly string[] BarcodeKeys = ["gtin13", "gtin", "gtin12", "gtin8", "gtin14"];

    public string StoreId => "makro";

    [GeneratedRegex(@"Page\s+(?<current>\d+)\s+of\s+(?<total>\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex PagingPattern();

    [GeneratedRegex(@"(?<=href="")/[^""]+/p/itm[0-9a-f]+\?[^""]*pid=[A-Z0-9]+[^""]*", RegexOptions.CultureInvariant)]
    private static partial Regex ProductLinkPattern();

    public ListingPage ParseListing(Uri pageUrl, string html)
    {
        ArgumentNullException.ThrowIfNull(pageUrl);
        ArgumentNullException.ThrowIfNull(html);

        // The ItemList structured data only lists the first 10 products, so read the product links too.
        var fromItemList = JsonLd.FindByType(html, "ItemList")
            .SelectMany(list => list.TryGetProperty("itemListElement", out var items) && items.ValueKind == JsonValueKind.Array
                ? items.EnumerateArray()
                : Enumerable.Empty<JsonElement>())
            .Select(item => item.GetString("url"));
        var fromLinks = ProductLinkPattern().Matches(html).Select(m => m.Value);

        var urls = fromItemList.Concat(fromLinks)
            .Where(url => url is not null)
            .Select(url => Canonical(new Uri(pageUrl, url!.Replace("&amp;", "&", StringComparison.Ordinal))))
            .Where(url => url.Query.StartsWith("?pid=", StringComparison.Ordinal))
            .Distinct()
            .ToList();

        Uri? next = null;
        var paging = PagingPattern().Match(html);
        if (paging.Success)
        {
            var current = int.Parse(paging.Groups["current"].Value, CultureInfo.InvariantCulture);
            var total = int.Parse(paging.Groups["total"].Value, CultureInfo.InvariantCulture);
            if (current < total)
            {
                next = WithPage(pageUrl, current + 1);
            }
        }

        return new ListingPage(urls, next);
    }

    public Offer? ParseProduct(Uri pageUrl, string html, DateTimeOffset checkedAt)
    {
        ArgumentNullException.ThrowIfNull(pageUrl);
        ArgumentNullException.ThrowIfNull(html);

        var products = JsonLd.FindByType(html, "Product");
        if (products.Count == 0)
        {
            return null;
        }

        var product = products[0];
        if (product.ValueKind != JsonValueKind.Object
            || !product.TryGetProperty("offers", out var offers))
        {
            return null;
        }

        if (offers.ValueKind == JsonValueKind.Array)
        {
            offers = offers.EnumerateArray().FirstOrDefault();
        }

        if (offers.GetString("priceCurrency") != "ZAR" || ReadPrice(offers) is not { } price)
        {
            return null;
        }

        var name = product.GetString("name");
        var storeProductId = product.GetString("productID") ?? product.GetString("sku");
        if (name is null || storeProductId is null)
        {
            return null;
        }

        // The product name leaves out the size; the last breadcrumb has it: "Name (36.8 g, Pack of 12)".
        var title = LastBreadcrumbName(html) is { } crumb && crumb.StartsWith(name, StringComparison.OrdinalIgnoreCase)
            ? crumb
            : name;

        var url = product.GetString("url") is { } u ? Canonical(new Uri(pageUrl, u)) : Canonical(pageUrl);
        var brand = product.TryGetProperty("brand", out var b) ? b.GetString("name") ?? (b.ValueKind == JsonValueKind.String ? b.GetString() : null) : null;
        var inStock = offers.GetString("availability")?.EndsWith("InStock", StringComparison.Ordinal) ?? false;

        return new Offer(
            Id: $"{StoreId}:{storeProductId}",
            StoreId: StoreId,
            StoreProductId: storeProductId,
            ProductId: BarcodeKeys
                .Select(key => Barcode.ToProductId(product.GetString(key)))
                .FirstOrDefault(id => id is not null),
            Title: title,
            Brand: brand,
            Category: product.GetString("category"),
            Size: PackSizeParser.Parse(title),
            Url: url,
            PriceZar: price,
            InStock: inStock,
            CheckedAt: checkedAt);
    }

    private static decimal? ReadPrice(JsonElement offer)
    {
        if (!offer.TryGetProperty("price", out var price))
        {
            return null;
        }

        return price.ValueKind switch
        {
            JsonValueKind.Number when price.TryGetDecimal(out var d) && d > 0 => d,
            JsonValueKind.String when decimal.TryParse(price.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var s) && s > 0 => s,
            _ => null,
        };
    }

    private static string? LastBreadcrumbName(string html) =>
        JsonLd.FindByType(html, "BreadcrumbList")
            .SelectMany(list => list.TryGetProperty("itemListElement", out var items) && items.ValueKind == JsonValueKind.Array
                ? items.EnumerateArray()
                : Enumerable.Empty<JsonElement>())
            .Select(item => item.TryGetProperty("item", out var inner) ? inner.GetString("name") : item.GetString("name"))
            .LastOrDefault(n => n is not null);

    /// <summary>Keeps only the path and the "pid" parameter, dropping tracking parameters.</summary>
    internal static Uri Canonical(Uri url)
    {
        var pid = QueryValue(url, "pid");
        var builder = new UriBuilder(url.Scheme, url.Host) { Path = url.AbsolutePath, Query = pid is null ? string.Empty : $"pid={pid}" };
        return builder.Uri;
    }

    private static Uri WithPage(Uri url, int page)
    {
        var parts = url.Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !p.StartsWith("page=", StringComparison.Ordinal))
            .Append($"page={page.ToString(CultureInfo.InvariantCulture)}");
        return new UriBuilder(url) { Query = string.Join('&', parts) }.Uri;
    }

    private static string? QueryValue(Uri url, string key) =>
        url.Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Split('=', 2))
            .Where(kv => kv.Length == 2 && kv[0] == key)
            .Select(kv => Uri.UnescapeDataString(kv[1]))
            .FirstOrDefault();
}
