using RandCheck.Core.Matching;
using RandCheck.Core.Models;

namespace RandCheck.Core.Tests;

public class ProductMatcherTests
{
    private static Offer Make(string store, string id, string title, decimal price, string? brand = null, string? barcode = null, PackSize? size = null) =>
        new($"{store}:{id}", store, id, barcode, title, brand, null, size, new Uri($"https://{store}.example/{id}"), price, true, DateTimeOffset.UnixEpoch);

    private static readonly PackSize Grams400 = new(400m, SizeUnit.Gram);

    [Fact]
    public void Same_barcode_at_two_stores_is_one_product_and_names_the_cheaper_store()
    {
        var matches = ProductMatcher.Match(
        [
            Make("makro", "a", "Royco Pasta Sauce Tomato (400 g)", 39.95m, barcode: "ean:6009682957170"),
            Make("game", "b", "ROYCO WET PASTA SAUCE 400G TOMATO", 41.99m, barcode: "ean:6009682957170"),
        ]);

        var match = Assert.Single(matches);
        Assert.Equal(MatchKind.Barcode, match.MatchedBy);
        Assert.Equal("makro", match.CheapestStore);
        Assert.Equal(2, match.Offers.Count);
    }

    [Fact]
    public void Same_barcode_with_different_pack_sizes_is_not_matched()
    {
        var matches = ProductMatcher.Match(
        [
            Make("makro", "a", "Maggi 2 Minute Noodles Beef (68 g)", 9.95m, barcode: "ean:6009188009557", size: new PackSize(68m, SizeUnit.Gram)),
            Make("game", "b", "MAGGI 2MIN NOODLE 68G 12PK Beef", 69.99m, barcode: "ean:6009188009557", size: new PackSize(816m, SizeUnit.Gram)),
        ]);

        Assert.Equal(2, matches.Count);
    }

    [Fact]
    public void Same_brand_size_and_name_match_without_a_barcode()
    {
        var matches = ProductMatcher.Match(
        [
            Make("makro", "a", "B Well Canola Oil (2 L)", 67.95m, brand: "B Well", size: new PackSize(2000m, SizeUnit.Millilitre)),
            Make("game", "b", "B-WELL CANOLA OIL 2L", 64.99m, brand: "B-WELL", size: new PackSize(2000m, SizeUnit.Millilitre)),
        ]);

        var match = Assert.Single(matches);
        Assert.Equal(MatchKind.Name, match.MatchedBy);
        Assert.Equal("game", match.CheapestStore);
    }

    [Fact]
    public void Different_flavours_are_not_matched()
    {
        var matches = ProductMatcher.Match(
        [
            Make("makro", "a", "Royco Pasta Sauce Tomato (400 g)", 39.95m, brand: "Royco", size: Grams400),
            Make("game", "b", "ROYCO PASTA SAUCE 400G MUSHROOM", 41.99m, brand: "ROYCO", size: Grams400),
        ]);

        Assert.Equal(2, matches.Count);
        Assert.All(matches, m => Assert.Equal(MatchKind.OneStore, m.MatchedBy));
    }

    [Fact]
    public void Different_pack_sizes_are_not_matched()
    {
        var matches = ProductMatcher.Match(
        [
            Make("makro", "a", "Tastic Rice (10 kg)", 149.95m, brand: "Tastic", size: new PackSize(10000m, SizeUnit.Gram)),
            Make("game", "b", "TASTIC RICE 2KG", 42.99m, brand: "TASTIC", size: new PackSize(2000m, SizeUnit.Gram)),
        ]);

        Assert.Equal(2, matches.Count);
    }

    [Fact]
    public void Offers_at_the_same_store_are_never_matched_by_name()
    {
        var matches = ProductMatcher.Match(
        [
            Make("game", "a", "ROYCO PASTA SAUCE TOMATO 400G", 41.99m, brand: "ROYCO", size: Grams400),
            Make("game", "b", "ROYCO PASTA SAUCE TOMATO 400G", 39.99m, brand: "ROYCO", size: Grams400),
        ]);

        Assert.Equal(2, matches.Count);
    }

    [Theory]
    [InlineData("6009682957170", "ean:6009682957170")]
    [InlineData("06009682957170", "ean:6009682957170")]
    [InlineData("16009702444106", "ean:16009702444106")]
    [InlineData("12345", null)]
    [InlineData("ABC1234567890", null)]
    [InlineData(null, null)]
    public void Barcodes_drop_padding_but_keep_case_indicators(string? raw, string? expected) =>
        Assert.Equal(expected, Barcode.ToProductId(raw));
}
