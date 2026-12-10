namespace RandCheck.Core.Models;

/// <summary>Base units used to compare pack sizes across stores.</summary>
public enum SizeUnit
{
    Gram,
    Millilitre,
    Each,
}

/// <summary>
/// The total size of a pack in a base unit, for example 2 L becomes 2000 ml
/// and 6 x 330 ml becomes 1980 ml.
/// </summary>
public sealed record PackSize(decimal Quantity, SizeUnit Unit)
{
    /// <summary>Price per kilogram, per litre or per item, so different pack sizes can be compared.</summary>
    public decimal UnitPrice(decimal priceZar) => Unit switch
    {
        SizeUnit.Gram or SizeUnit.Millilitre => Math.Round(priceZar / Quantity * 1000m, 2),
        _ => Math.Round(priceZar / Quantity, 2),
    };

    /// <summary>Label for <see cref="UnitPrice"/>, for example "per kg".</summary>
    public string UnitPriceLabel => Unit switch
    {
        SizeUnit.Gram => "per kg",
        SizeUnit.Millilitre => "per L",
        _ => "each",
    };
}
