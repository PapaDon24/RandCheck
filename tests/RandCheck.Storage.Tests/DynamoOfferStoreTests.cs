using RandCheck.Core.Models;

namespace RandCheck.Storage.Tests;

public class DynamoOfferStoreTests
{
    private static readonly Offer Oil = new(
        Id: "makro:EDOHFZTSVH6ZAZSS",
        StoreId: "makro",
        StoreProductId: "EDOHFZTSVH6ZAZSS",
        ProductId: null,
        Title: "B Well Pure Canola Oil (2 L)",
        Brand: "B Well",
        Category: "Edible Oils",
        Size: new PackSize(2000m, SizeUnit.Millilitre),
        Url: new Uri("https://www.makro.co.za/b-well-pure-canola-oil/p/itm60ccd5ad5fe1f?pid=EDOHFZTSVH6ZAZSS"),
        PriceZar: 67.95m,
        InStock: true,
        CheckedAt: new DateTimeOffset(2026, 12, 12, 2, 15, 0, TimeSpan.FromHours(2)));

    [Fact]
    public void Writes_a_latest_item_and_one_price_item_per_day()
    {
        var items = DynamoOfferStore.ToItems(Oil);

        Assert.Equal(2, items.Count);
        Assert.All(items, i => Assert.Equal("OFFER#makro:EDOHFZTSVH6ZAZSS", i["pk"].S));
        Assert.Equal("LATEST", items[0]["sk"].S);
        Assert.Equal("PRICE#2026-12-12", items[1]["sk"].S);
    }

    [Fact]
    public void Latest_item_keeps_price_size_and_unit_price()
    {
        var latest = DynamoOfferStore.ToItems(Oil)[0];

        Assert.Equal("67.95", latest["priceZar"].N);
        Assert.Equal("2000", latest["sizeQuantity"].N);
        Assert.Equal("Millilitre", latest["sizeUnit"].S);
        Assert.Equal("33.98", latest["unitPriceZar"].N);
        Assert.Equal("B Well", latest["brand"].S);
        Assert.True(latest["inStock"].BOOL);
        Assert.False(latest.ContainsKey("productId"));
    }

    [Fact]
    public void Price_day_uses_utc()
    {
        var lateNight = Oil with { CheckedAt = new DateTimeOffset(2026, 12, 13, 1, 0, 0, TimeSpan.FromHours(2)) };

        Assert.Equal("PRICE#2026-12-12", DynamoOfferStore.ToItems(lateNight)[1]["sk"].S);
    }
}

public class DynamoOfferCatalogTests
{
    [Fact]
    public void Reads_back_what_the_store_writes()
    {
        var offer = new Offer(
            "makro:EDOHFZTSVH6ZAZSS", "makro", "EDOHFZTSVH6ZAZSS", null, "B Well Pure Canola Oil (2 L)", "B Well", "Edible Oils",
            new PackSize(2000m, SizeUnit.Millilitre),
            new Uri("https://www.makro.co.za/b-well-pure-canola-oil/p/itm60ccd5ad5fe1f?pid=EDOHFZTSVH6ZAZSS"),
            67.95m, true, new DateTimeOffset(2026, 12, 12, 0, 15, 0, TimeSpan.Zero));

        var latest = DynamoOfferStore.ToItems(offer)[0];

        Assert.Equal(offer, DynamoOfferCatalog.FromItem(latest));
    }

    [Fact]
    public void Skips_items_that_are_not_offers()
    {
        var item = new Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue>
        {
            ["pk"] = new() { S = "SOMETHING#else" },
        };

        Assert.Null(DynamoOfferCatalog.FromItem(item));
    }
}
