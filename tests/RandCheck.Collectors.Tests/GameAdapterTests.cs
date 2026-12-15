using RandCheck.Collectors.Stores.Game;
using RandCheck.Core.Models;

namespace RandCheck.Collectors.Tests;

public class GameAdapterTests
{
    private static readonly DateTimeOffset CheckedAt = new(2026, 12, 15, 2, 0, 0, TimeSpan.Zero);
    private static readonly Uri Pantry = new("https://www.game.co.za/Groceries-Beverages/Pantry/l/c/G2064");
    private static readonly Uri Royco = new("https://www.game.co.za/Groceries-Beverages/Pantry/Sauces-Dressings/p/000000850014101004");
    private readonly GameAdapter _adapter = new();

    [Fact]
    public void A_category_page_becomes_a_post_to_the_search_api_with_a_zero_based_page()
    {
        var request = ((IStoreAdapter)_adapter).RequestFor(new CollectJob("game", Pantry, CollectJobKind.Listing, Page: 2));

        Assert.Equal(
            "https://www.game.co.za/occ/v2/game/channel/web/zone/G205/category/G2064/search?fields=DEFAULT&currentPage=1",
            request.Url.ToString());
        Assert.Equal("{\"query\":\"\"}", request.JsonBody);
    }

    [Fact]
    public void A_product_page_becomes_a_get_from_the_product_api()
    {
        var request = _adapter.RequestFor(new CollectJob("game", Royco, CollectJobKind.Product));

        Assert.Equal(
            "https://www.game.co.za/occ/v2/game/channel/web/zone/G205/products/000000850014101004?fields=FULL",
            request.Url.ToString());
        Assert.Null(request.JsonBody);
    }

    [Fact]
    public void Reads_product_links_and_the_next_page_from_search_results()
    {
        var listing = _adapter.ParseListing(Pantry, Fixture.Read("Game/listing-pantry-page2.json"));

        Assert.Equal(3, listing.ProductUrls.Count);
        Assert.Contains(Royco, listing.ProductUrls);
        Assert.Equal("https://www.game.co.za/Groceries-Beverages/Pantry/l/c/G2064?page=3", listing.NextPage?.ToString());
    }

    [Fact]
    public void Reads_price_barcode_brand_and_size_from_the_product_api()
    {
        var offer = _adapter.ParseProduct(Royco, Fixture.Read("Game/product-royco.json"), CheckedAt);

        Assert.NotNull(offer);
        Assert.Equal("game:000000850014101004", offer.Id);
        Assert.Equal("ROYCO WET PASTA SAUCE 400G TOMATO", offer.Title);
        Assert.Equal("ROYCO", offer.Brand);
        Assert.Equal(41.99m, offer.PriceZar);
        Assert.Equal("ean:6009682957170", offer.ProductId);
        Assert.Equal(new PackSize(400m, SizeUnit.Gram), offer.Size);
        Assert.True(offer.InStock);
        Assert.Equal(Royco, offer.Url);
    }

    [Fact]
    public void Zero_stock_means_out_of_stock()
    {
        var url = new Uri("https://www.game.co.za/Groceries-Beverages/Snacks/Biscuits/p/000000850032917002");

        var offer = _adapter.ParseProduct(url, Fixture.Read("Game/product-bakers-mint.json"), CheckedAt);

        Assert.NotNull(offer);
        Assert.False(offer.InStock);
        Assert.Equal("ean:6009702444536", offer.ProductId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>blocked</html>")]
    [InlineData("{\"code\":\"1\",\"name\":\"X\"}")]
    public void Returns_nothing_for_pages_without_a_price(string body)
    {
        Assert.Null(_adapter.ParseProduct(Royco, body, CheckedAt));
        Assert.Empty(_adapter.ParseListing(Pantry, body).ProductUrls);
    }
}
