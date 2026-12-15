namespace RandCheck.Core.Matching;

/// <summary>
/// Turns a product barcode (EAN-8, UPC-A, EAN-13 or GTIN-14) into a shared product id, so the
/// same product can be found at different stores. Leading zeros are dropped because stores pad
/// barcodes to different lengths. A GTIN-14 that starts with 1 to 8 is a case of several units,
/// so it keeps that digit and never matches the single item.
/// </summary>
public static class Barcode
{
    public const string Prefix = "ean:";

    /// <summary>Returns "ean:&lt;digits&gt;", or null when the value is not a barcode.</summary>
    public static string? ToProductId(string? value)
    {
        var digits = value?.Trim();
        if (string.IsNullOrEmpty(digits) || digits.Length is not (8 or 12 or 13 or 14) || !digits.All(char.IsAsciiDigit))
        {
            return null;
        }

        var trimmed = digits.TrimStart('0');
        return trimmed.Length < 7 ? null : Prefix + trimmed;
    }
}
