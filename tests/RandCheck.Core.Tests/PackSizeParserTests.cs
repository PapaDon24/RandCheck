using RandCheck.Core.Models;
using RandCheck.Core.Normalisation;

namespace RandCheck.Core.Tests;

public class PackSizeParserTests
{
    [Theory]
    [InlineData("Clover Full Cream Milk 2L", 2000, SizeUnit.Millilitre)]
    [InlineData("Coca-Cola Original 6 x 330ml", 1980, SizeUnit.Millilitre)]
    [InlineData("Selati White Sugar 2.5kg", 2500, SizeUnit.Gram)]
    [InlineData("Albany Superior White Bread 700g", 700, SizeUnit.Gram)]
    [InlineData("Sunfoil Sunflower Oil 2 Litres", 2000, SizeUnit.Millilitre)]
    [InlineData("Jungle Oats 1,5kg", 1500, SizeUnit.Gram)]
    [InlineData("Eggs Large 18's", 18, SizeUnit.Each)]
    [InlineData("Oreo Golden Biscuit (36.8 g, Pack of 12)", 441.6, SizeUnit.Gram)]
    [InlineData("Coca-Cola Original (500 ml, Pack of 6)", 3000, SizeUnit.Millilitre)]
    [InlineData("Huggies Wipes (Pack of 3)", 3, SizeUnit.Each)]
    [InlineData("MAGGI 2MIN NOODLE 68G 12PK Durban Curry", 816, SizeUnit.Gram)]
    [InlineData("TOP CLASS SOYA MINCE 400G MUTTON 400, G", 400, SizeUnit.Gram)]
    public void Parses_common_grocery_sizes(string title, decimal quantity, SizeUnit unit)
    {
        var size = PackSizeParser.Parse(title);

        Assert.NotNull(size);
        Assert.Equal(quantity, size.Quantity);
        Assert.Equal(unit, size.Unit);
    }

    [Fact]
    public void Returns_null_when_there_is_no_size()
    {
        Assert.Null(PackSizeParser.Parse("Fresh Avocado"));
    }

    [Fact]
    public void Unit_price_is_per_litre_for_liquids()
    {
        var size = new PackSize(2000, SizeUnit.Millilitre);

        Assert.Equal(20.00m, size.UnitPrice(40.00m));
        Assert.Equal("per L", size.UnitPriceLabel);
    }
}
