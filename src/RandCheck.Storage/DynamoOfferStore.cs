using System.Globalization;
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using RandCheck.Core.Models;
using RandCheck.Core.Storage;

namespace RandCheck.Storage;

/// <summary>
/// Stores offers in one DynamoDB table with a partition key "pk" and sort key "sk":
/// <list type="bullet">
/// <item><c>pk = OFFER#makro:ID, sk = LATEST</c>: the newest copy of the offer.</item>
/// <item><c>pk = OFFER#makro:ID, sk = PRICE#2026-12-12</c>: the price seen that day (one per day).</item>
/// </list>
/// </summary>
public sealed class DynamoOfferStore(IAmazonDynamoDB dynamo, string tableName) : IOfferStore
{
    public async Task SaveAsync(Offer offer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(offer);

        foreach (var item in ToItems(offer))
        {
            await dynamo.PutItemAsync(new PutItemRequest { TableName = tableName, Item = item }, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>The two items written for an offer: the latest copy and today's price point.</summary>
    public static IReadOnlyList<Dictionary<string, AttributeValue>> ToItems(Offer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);

        var pk = S($"OFFER#{offer.Id}");
        var checkedAt = S(offer.CheckedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        var price = N(offer.PriceZar);

        var latest = new Dictionary<string, AttributeValue>
        {
            ["pk"] = pk,
            ["sk"] = S("LATEST"),
            ["storeId"] = S(offer.StoreId),
            ["storeProductId"] = S(offer.StoreProductId),
            ["title"] = S(offer.Title),
            ["url"] = S(offer.Url.ToString()),
            ["priceZar"] = price,
            ["inStock"] = new AttributeValue { BOOL = offer.InStock },
            ["checkedAt"] = checkedAt,
        };
        AddIfPresent(latest, "brand", offer.Brand);
        AddIfPresent(latest, "category", offer.Category);
        AddIfPresent(latest, "productId", offer.ProductId);
        if (offer.Size is { } size)
        {
            latest["sizeQuantity"] = N(size.Quantity);
            latest["sizeUnit"] = S(size.Unit.ToString());
            latest["unitPriceZar"] = N(size.UnitPrice(offer.PriceZar));
        }

        var day = offer.CheckedAt.ToUniversalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var pricePoint = new Dictionary<string, AttributeValue>
        {
            ["pk"] = pk,
            ["sk"] = S($"PRICE#{day}"),
            ["priceZar"] = price,
            ["inStock"] = new AttributeValue { BOOL = offer.InStock },
            ["checkedAt"] = checkedAt,
        };

        return [latest, pricePoint];
    }

    private static AttributeValue S(string value) => new() { S = value };

    private static AttributeValue N(decimal value) => new() { N = value.ToString(CultureInfo.InvariantCulture) };

    private static void AddIfPresent(Dictionary<string, AttributeValue> item, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            item[key] = S(value);
        }
    }
}
