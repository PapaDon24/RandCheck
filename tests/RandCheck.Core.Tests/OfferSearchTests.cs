using RandCheck.Core.Models;
using RandCheck.Core.Search;

namespace RandCheck.Core.Tests;

public class OfferSearchTests
{
    private static Offer O(string title, decimal price, string? brand = null, bool inStock = true) => new(
        $"makro:{title}", "makro", title, null, title, brand, null, null,
        new Uri("https://www.makro.co.za/x"), price, inStock, DateTimeOffset.UnixEpoch);

    private static readonly Offer[] Shelf =
    [
        O("B Well Pure Canola Oil (2 L)", 67.95m, "B Well"),
        O("Sunfoil Sunflower Oil (2 L)", 64.99m, "Sunfoil"),
        O("Bakers Red Label Lemon Biscuits (200 g, Pack of 12)", 240m, "Bakers"),
        O("Bakers Tennis Biscuits (200 g)", 22.99m, "Bakers", inStock: false),
        O("Crème Soda 2 L", 19.99m),
    ];

    [Fact]
    public void Every_word_must_match()
    {
        var results = OfferSearch.Search(Shelf, "canola oil");

        Assert.Equal("B Well Pure Canola Oil (2 L)", Assert.Single(results).Title);
    }

    [Fact]
    public void Matches_the_start_of_a_word_and_ignores_case_and_accents()
    {
        Assert.Equal(2, OfferSearch.Search(Shelf, "BISC").Count);
        Assert.Single(OfferSearch.Search(Shelf, "creme soda"));
    }

    [Fact]
    public void Cheapest_first_among_equal_matches()
    {
        var results = OfferSearch.Search(Shelf, "oil");

        Assert.Equal(["Sunfoil Sunflower Oil (2 L)", "B Well Pure Canola Oil (2 L)"], results.Select(r => r.Title));
    }

    [Fact]
    public void In_stock_comes_before_out_of_stock()
    {
        var results = OfferSearch.Search(Shelf, "bakers biscuits");

        Assert.True(results[0].InStock);
        Assert.False(results[1].InStock);
    }

    [Fact]
    public void Brand_counts_as_a_word()
    {
        Assert.Single(OfferSearch.Search(Shelf, "sunfoil"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ,. ")]
    public void Empty_query_returns_nothing(string? query)
    {
        Assert.Empty(OfferSearch.Search(Shelf, query));
    }

    [Fact]
    public void Limit_caps_the_results()
    {
        Assert.Single(OfferSearch.Search(Shelf, "l", limit: 1));
    }
}
