using RandCheck.Collectors.Stores.Makro;
using RandCheck.Core.Models;

namespace RandCheck.Collectors.Tests;

public class MakroAdapterTests
{
    private static readonly DateTimeOffset CheckedAt = new(2026, 12, 12, 2, 0, 0, TimeSpan.Zero);
    private readonly MakroAdapter _adapter = new();

    [Fact]
    public void Reads_price_title_with_size_and_brand_from_a_product_page()
    {
        var url = new Uri("https://www.makro.co.za/oreo-golden-milk-s-favourite-cream-filled-biscuit/p/itm22512b5a1acaa?pid=CKBHFU62EYPRZUHC&lid=x&ssid=y");

        var offer = _adapter.ParseProduct(url, Fixture.Read("Makro/product-oreo.html"), CheckedAt);

        Assert.NotNull(offer);
        Assert.Equal("makro:CKBHFU62EYPRZUHC", offer.Id);
        Assert.Equal(101.95m, offer.PriceZar);
        Assert.True(offer.InStock);
        Assert.Equal("Oreo", offer.Brand);
        Assert.Equal("Oreo Golden Milk's Favourite Cream Filled Biscuit (36.8 g, Pack of 12)", offer.Title);
        Assert.Equal(new PackSize(441.6m, SizeUnit.Gram), offer.Size);
        Assert.Equal(CheckedAt, offer.CheckedAt);
    }

    [Fact]
    public void Drops_tracking_parameters_from_the_product_link()
    {
        var url = new Uri("https://www.makro.co.za/oreo-golden-milk-s-favourite-cream-filled-biscuit/p/itm22512b5a1acaa?pid=CKBHFU62EYPRZUHC");

        var offer = _adapter.ParseProduct(url, Fixture.Read("Makro/product-oreo.html"), CheckedAt);

        Assert.Equal(
            "https://www.makro.co.za/oreo-golden-milk-s-favourite-cream-filled-biscuit/p/itm22512b5a1acaa?pid=CKBHFU62EYPRZUHC",
            offer!.Url.ToString());
    }

    [Fact]
    public void Works_out_the_litre_price_for_cooking_oil()
    {
        var url = new Uri("https://www.makro.co.za/b-well-pure-canola-oil/p/itm60ccd5ad5fe1f?pid=EDOHFZTSVH6ZAZSS");

        var offer = _adapter.ParseProduct(url, Fixture.Read("Makro/product-canola-oil.html"), CheckedAt);

        Assert.NotNull(offer);
        Assert.Equal(67.95m, offer.PriceZar);
        Assert.Equal(new PackSize(2000m, SizeUnit.Millilitre), offer.Size);
        Assert.Equal(33.98m, offer.Size!.UnitPrice(offer.PriceZar));
    }

    [Fact]
    public void Returns_null_for_a_page_without_product_data()
    {
        var offer = _adapter.ParseProduct(new Uri("https://www.makro.co.za/"), "<html><body>Hello</body></html>", CheckedAt);

        Assert.Null(offer);
    }

    [Fact]
    public void Reads_product_links_and_the_next_page_from_a_category_page()
    {
        var url = new Uri("https://www.makro.co.za/grocery/snacks-beverages/biscuits/pr?sid=73z,ujs,eb9");

        var page = _adapter.ParseListing(url, Fixture.Read("Makro/listing-biscuits-page1.html"));

        Assert.True(page.ProductUrls.Count >= 30, $"expected a full page of products, got {page.ProductUrls.Count}");
        Assert.All(page.ProductUrls, u =>
        {
            Assert.Contains("/p/itm", u.AbsolutePath, StringComparison.Ordinal);
            Assert.StartsWith("?pid=", u.Query, StringComparison.Ordinal);
        });
        Assert.Equal("https://www.makro.co.za/grocery/snacks-beverages/biscuits/pr?sid=73z,ujs,eb9&page=2", page.NextPage?.ToString());
    }

    [Fact]
    public void Has_no_next_page_on_the_last_page()
    {
        var page = _adapter.ParseListing(
            new Uri("https://www.makro.co.za/grocery/pr?sid=73z&page=14"),
            "<html><body><span>Page 14 of 14</span></body></html>");

        Assert.Null(page.NextPage);
        Assert.Empty(page.ProductUrls);
    }

    [Fact]
    public void Reads_the_barcode_when_the_page_has_one()
    {
        var url = new Uri("https://www.makro.co.za/b-well-pure-canola-oil/p/itm60ccd5ad5fe1f?pid=EDOHFZTSVH6ZAZSS");

        var offer = _adapter.ParseProduct(url, Fixture.Read("Makro/product-canola-oil.html"), CheckedAt);

        Assert.Equal("ean:6009644140060", offer!.ProductId);
    }
}
