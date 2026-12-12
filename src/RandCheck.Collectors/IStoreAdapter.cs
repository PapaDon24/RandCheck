using RandCheck.Core.Models;

namespace RandCheck.Collectors;

/// <summary>
/// Turns one store's public pages into <see cref="Offer"/> records.
/// Each store gets its own adapter. Adapters only parse HTML; fetching is done by
/// <see cref="PoliteFetcher"/>, which obeys robots.txt and waits between requests.
/// </summary>
public interface IStoreAdapter
{
    /// <summary>Short id used in storage and URLs, for example "makro".</summary>
    string StoreId { get; }

    /// <summary>Reads product links and the next page link from a category listing page.</summary>
    ListingPage ParseListing(Uri pageUrl, string html);

    /// <summary>Reads one product page into an offer, or null when the page has no usable price.</summary>
    Offer? ParseProduct(Uri pageUrl, string html, DateTimeOffset checkedAt);
}

/// <summary>Product links found on a listing page, and the next page to read (null on the last page).</summary>
public sealed record ListingPage(IReadOnlyList<Uri> ProductUrls, Uri? NextPage);
