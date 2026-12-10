namespace RandCheck.Core.Models;

/// <summary>One store's listing of a product, with its latest price in rand.</summary>
public sealed record Offer(
    string Id,
    string StoreId,
    string? ProductId,
    string Title,
    Uri Url,
    decimal PriceZar,
    bool InStock,
    DateTimeOffset CheckedAt);
