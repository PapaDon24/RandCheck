using RandCheck.Collectors.Stores.PickNPay;
using RandCheck.Core.Models;

namespace RandCheck.Collectors.Tests;

public class PickNPayAdapterTests
{
    private static readonly DateTimeOffset CheckedAt = new(2026, 12, 23, 4, 30, 0, TimeSpan.Zero);
    private static readonly Uri Oils = new("https://www.pnp.co.za/c/sunflower-and-canola-oil191929320");
    private static readonly Uri CanolaOil = new("https://www.pnp.co.za/p/000000000000187236_EA");
    private readonly PickNPayAdapter _adapter = new();

    [Fact]
    public void A_category_page_becomes_a_post_to_the_search_api_with_a_zero_based_page()
    {
        var request = _adapter.RequestFor(new CollectJob("pnp", Oils, CollectJobKind.Listing, Page: 2));

        var url = request.Url.ToString();
        Assert.StartsWith("https://www.pnp.co.za/pnphybris/v2/pnp-spa/products/search?", url, StringComparison.Ordinal);
        Assert.Contains("allCategories%3Asunflower-and-canola-oil191929320", url, StringComparison.Ordinal);
        Assert.Contains("currentPage=1", url, StringComparison.Ordinal);
        Assert.Contains("storeCode=WC44", url, StringComparison.Ordinal);
        Assert.Equal("{}", request.JsonBody);
        Assert.Equal(PageRequest.Json, request.Accept);
    }

    [Fact]
    public void A_product_page_becomes_a_get_from_the_product_api()
    {
        var request = _adapter.RequestFor(new CollectJob("pnp", CanolaOil, CollectJobKind.Product));

        Assert.Equal(
            "https://www.pnp.co.za/pnphybris/v2/pnp-spa/products/000000000000187236_EA?fields=FULL&storeCode=WC44&scope=details",
            request.Url.ToString());
        Assert.Null(request.JsonBody);
    }

    [Fact]
    public void Reads_product_links_and_the_next_page_from_category_results()
    {
        var listing = _adapter.ParseListing(Oils, Fixture.Read("PickNPay/listing-oil-page1.json"));

        Assert.Equal(3, listing.ProductUrls.Count);
        Assert.All(listing.ProductUrls, u => Assert.StartsWith("https://www.pnp.co.za/p/", u.ToString(), StringComparison.Ordinal));
        Assert.Equal("https://www.pnp.co.za/c/sunflower-and-canola-oil191929320?page=2", listing.NextPage?.ToString());
    }

    [Fact]
    public void Reads_price_barcode_brand_and_size_from_the_product_api()
    {
        var offer = _adapter.ParseProduct(CanolaOil, Fixture.Read("PickNPay/product-canola-oil.json"), CheckedAt);

        Assert.NotNull(offer);
        Assert.Equal("pnp:000000000000187236_EA", offer.Id);
        Assert.Equal("B-Well Canola Oil 2l", offer.Title);
        Assert.Equal("B-WELL", offer.Brand);
        Assert.Equal(92.99m, offer.PriceZar);
        Assert.True(offer.InStock);
        Assert.Equal(new PackSize(2000m, SizeUnit.Millilitre), offer.Size);
        Assert.Equal(CanolaOil, offer.Url);
        Assert.Equal("Sunflower & Canola Oil", offer.Category);

        // Same barcode as Makro's B Well Pure Canola Oil (2 L), so the two can be compared.
        Assert.Equal("ean:6009644140060", offer.ProductId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>maintenance</html>")]
    [InlineData("{\"errors\":[{\"type\":\"UnknownIdentifierError\"}]}")]
    public void Returns_nothing_for_responses_without_a_price(string body)
    {
        Assert.Null(_adapter.ParseProduct(CanolaOil, body, CheckedAt));
        Assert.Empty(_adapter.ParseListing(Oils, body).ProductUrls);
    }
}
