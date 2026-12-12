namespace RandCheck.Core.Models;

/// <summary>One store's listing of a product, with its latest price in rand.</summary>
/// <param name="Id">Unique across stores: "{StoreId}:{StoreProductId}".</param>
/// <param name="StoreId">Short store id, for example "makro".</param>
/// <param name="StoreProductId">The store's own id for the listing.</param>
/// <param name="ProductId">The matched RandCheck product, or null until matching runs.</param>
/// <param name="Title">Full title as the store shows it, including pack size where available.</param>
/// <param name="Brand">Brand name, when the store provides one.</param>
/// <param name="Category">The store's category name, when provided.</param>
/// <param name="Size">Pack size parsed from the title, or null when there is none.</param>
/// <param name="Url">Link to the product on the store's website.</param>
/// <param name="PriceZar">Current price in rand.</param>
/// <param name="InStock">Whether the store shows it as available.</param>
/// <param name="CheckedAt">When the price was collected.</param>
public sealed record Offer(
    string Id,
    string StoreId,
    string StoreProductId,
    string? ProductId,
    string Title,
    string? Brand,
    string? Category,
    PackSize? Size,
    Uri Url,
    decimal PriceZar,
    bool InStock,
    DateTimeOffset CheckedAt);
