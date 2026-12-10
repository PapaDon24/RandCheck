using RandCheck.Core.Models;

namespace RandCheck.Collectors;

/// <summary>
/// Turns one store's public product pages into <see cref="Offer"/> records.
/// Each store gets its own adapter. Adapters must respect the store's robots.txt
/// and terms of use, fetch slowly, and never collect personal information.
/// </summary>
public interface IStoreAdapter
{
    /// <summary>Short id used in storage and URLs, for example "pnp".</summary>
    string StoreId { get; }

    /// <summary>Parses one fetched product or listing page into offers.</summary>
    IReadOnlyList<Offer> ParsePage(Uri pageUrl, string html, DateTimeOffset checkedAt);
}
