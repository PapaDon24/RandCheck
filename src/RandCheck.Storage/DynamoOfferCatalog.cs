using System.Globalization;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using RandCheck.Core.Models;
using RandCheck.Core.Storage;

namespace RandCheck.Storage;

/// <summary>
/// Reads every LATEST offer through the sparse "byStore" index. Only LATEST items carry a
/// storeId, so the index holds no price-history items and a scan of it stays small.
/// </summary>
public sealed class DynamoOfferCatalog(IAmazonDynamoDB dynamo, string tableName) : IOfferCatalog
{
    public const string ByStoreIndex = "byStore";

    public async Task<IReadOnlyList<Offer>> GetLatestAsync(CancellationToken cancellationToken = default)
    {
        var offers = new List<Offer>();
        Dictionary<string, AttributeValue>? startKey = null;

        do
        {
            var response = await dynamo.ScanAsync(
                new ScanRequest { TableName = tableName, IndexName = ByStoreIndex, ExclusiveStartKey = startKey },
                cancellationToken).ConfigureAwait(false);

            offers.AddRange((response.Items ?? []).Select(FromItem).OfType<Offer>());
            startKey = response.LastEvaluatedKey is { Count: > 0 } next ? next : null;
        }
        while (startKey is not null);

        return offers;
    }

    /// <summary>Turns a LATEST item back into an offer, or null if required fields are missing.</summary>
    public static Offer? FromItem(Dictionary<string, AttributeValue> item)
    {
        ArgumentNullException.ThrowIfNull(item);

        string? S(string key) => item.TryGetValue(key, out var v) ? v.S : null;
        decimal? N(string key) => item.TryGetValue(key, out var v) && decimal.TryParse(v.N, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;

        var pk = S("pk");
        if (pk is null || !pk.StartsWith("OFFER#", StringComparison.Ordinal)
            || S("storeId") is not { } storeId || S("storeProductId") is not { } storeProductId
            || S("title") is not { } title || S("url") is not { } url
            || N("priceZar") is not { } price
            || !DateTimeOffset.TryParse(S("checkedAt"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var checkedAt))
        {
            return null;
        }

        PackSize? size = N("sizeQuantity") is { } quantity && Enum.TryParse<SizeUnit>(S("sizeUnit"), out var unit)
            ? new PackSize(quantity, unit)
            : null;

        return new Offer(
            Id: pk["OFFER#".Length..],
            StoreId: storeId,
            StoreProductId: storeProductId,
            ProductId: S("productId"),
            Title: title,
            Brand: S("brand"),
            Category: S("category"),
            Size: size,
            Url: new Uri(url),
            PriceZar: price,
            InStock: item.TryGetValue("inStock", out var stock) && stock.BOOL == true,
            CheckedAt: checkedAt);
    }
}
