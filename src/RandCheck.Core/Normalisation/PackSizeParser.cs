using System.Globalization;
using System.Text.RegularExpressions;
using RandCheck.Core.Models;

namespace RandCheck.Core.Normalisation;

/// <summary>Reads the pack size out of a grocery product title, such as "Clover Full Cream Milk 2L".</summary>
public static partial class PackSizeParser
{
    // Optional "6 x" multipack prefix, then an amount and a unit.
    [GeneratedRegex(
        @"(?:(?<count>\d+)\s*[x×]\s*)?(?<amount>\d+(?:[.,]\d+)?)\s*(?<unit>kg|g|ml|l|litres?|liters?|'?s|pack|pk)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SizePattern();

    // "Pack of 12", as used by Makro: "(36.8 g, Pack of 12)".
    [GeneratedRegex(@"\bpack\s+of\s+(?<count>\d+)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PackOfPattern();

    /// <summary>Returns the pack size, or null when the title has none.</summary>
    public static PackSize? Parse(string title)
    {
        ArgumentNullException.ThrowIfNull(title);

        var packOf = PackOfPattern().Match(title);
        var packOfCount = packOf.Success
            ? int.Parse(packOf.Groups["count"].Value, CultureInfo.InvariantCulture)
            : 1;

        // Use the last match: sizes are usually at the end ("Coke 6 x 330ml", "Sugar 2.5kg").
        var matches = SizePattern().Matches(title);
        if (matches.Count == 0)
        {
            return packOf.Success && packOfCount > 0 ? new PackSize(packOfCount, SizeUnit.Each) : null;
        }

        var match = matches[^1];
        var count = match.Groups["count"].Success
            ? int.Parse(match.Groups["count"].Value, CultureInfo.InvariantCulture)
            : packOfCount;
        var amount = decimal.Parse(
            match.Groups["amount"].Value.Replace(',', '.'),
            NumberStyles.Number,
            CultureInfo.InvariantCulture);

        var (factor, unit) = match.Groups["unit"].Value.ToLowerInvariant() switch
        {
            "kg" => (1000m, SizeUnit.Gram),
            "g" => (1m, SizeUnit.Gram),
            "ml" => (1m, SizeUnit.Millilitre),
            "l" or "litre" or "litres" or "liter" or "liters" => (1000m, SizeUnit.Millilitre),
            _ => (1m, SizeUnit.Each),
        };

        // "Noodles 68g 12pk": the last match is only a count, so it multiplies an earlier weight or volume.
        if (unit == SizeUnit.Each && !match.Groups["count"].Success && matches.Count > 1
            && Parse(title[..match.Index]) is { Unit: not SizeUnit.Each } single)
        {
            var packs = amount * count;
            return packs > 0 ? new PackSize(single.Quantity * packs, single.Unit) : null;
        }

        var quantity = count * amount * factor;
        return quantity > 0 ? new PackSize(quantity, unit) : null;
    }
}
