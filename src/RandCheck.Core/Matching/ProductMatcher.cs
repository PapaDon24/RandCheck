using RandCheck.Core.Models;
using RandCheck.Core.Search;

namespace RandCheck.Core.Matching;

/// <summary>How the offers in a <see cref="ProductMatch"/> were found to be the same product.</summary>
public enum MatchKind
{
    /// <summary>Only one store has it.</summary>
    OneStore,

    /// <summary>Same barcode: certainly the same product.</summary>
    Barcode,

    /// <summary>Same brand, same pack size and nearly the same name: very likely the same product.</summary>
    Name,
}

/// <summary>One product and its offer at each store that has it (at most one offer per store).</summary>
public sealed record ProductMatch(IReadOnlyDictionary<string, Offer> Offers, MatchKind MatchedBy)
{
    /// <summary>The store with the lowest price, or null when only one store has it.</summary>
    public string? CheapestStore => Offers.Count < 2
        ? null
        : Offers.MinBy(o => o.Value.PriceZar).Key;
}

/// <summary>
/// Groups offers from different stores that are the same product. Barcodes decide first. Offers
/// without a shared barcode are matched by name only when brand and pack size are equal and the
/// remaining words mostly agree, so different flavours or sizes are not mixed up.
/// </summary>
public static class ProductMatcher
{
    /// <summary>Share of name words (brand and sizes left out) that must agree for a name match.</summary>
    public const double NameThreshold = 0.6;

    /// <summary>Groups the offers, keeping the order in which products first appear.</summary>
    public static IReadOnlyList<ProductMatch> Match(IEnumerable<Offer> offers)
    {
        ArgumentNullException.ThrowIfNull(offers);

        // 1. Same barcode. Within one store keep the cheapest offer.
        var groups = new List<(Dictionary<string, Offer> Offers, MatchKind Kind)>();
        var byBarcode = new Dictionary<string, Dictionary<string, Offer>>(StringComparer.Ordinal);
        foreach (var offer in offers.DistinctBy(o => o.Id))
        {
            // Some stores sell a multipack under the single item's barcode, so sizes must agree too.
            if (offer.ProductId is { } id && byBarcode.TryGetValue(id, out var existing)
                && existing.Values.All(o => o.Size is null || offer.Size is null || o.Size == offer.Size))
            {
                if (!existing.TryGetValue(offer.StoreId, out var same) || offer.PriceZar < same.PriceZar)
                {
                    existing[offer.StoreId] = offer;
                }

                continue;
            }

            var group = new Dictionary<string, Offer>(StringComparer.OrdinalIgnoreCase) { [offer.StoreId] = offer };
            groups.Add((group, MatchKind.OneStore));
            if (offer.ProductId is { } newId)
            {
                byBarcode.TryAdd(newId, group);
            }
        }

        for (var i = 0; i < groups.Count; i++)
        {
            if (groups[i].Offers.Count > 1)
            {
                groups[i] = (groups[i].Offers, MatchKind.Barcode);
            }
        }

        // 2. Pair up the remaining single-store products by name, best pairs first.
        var singles = groups.Select((g, index) => (g, index)).Where(x => x.g.Offers.Count == 1)
            .Select(x => (x.index, Offer: x.g.Offers.Values.First(), Words: NameWords(x.g.Offers.Values.First())))
            .ToList();
        var pairs = new List<(int Keep, int Merge, double Score)>();
        for (var a = 0; a < singles.Count; a++)
        {
            for (var b = a + 1; b < singles.Count; b++)
            {
                var (x, y) = (singles[a], singles[b]);
                if (SameProductByName(x.Offer, x.Words, y.Offer, y.Words) is { } score)
                {
                    pairs.Add((x.index, y.index, score));
                }
            }
        }

        var merged = new HashSet<int>();
        var removed = new HashSet<int>();
        foreach (var (keep, merge, _) in pairs.OrderByDescending(p => p.Score))
        {
            if (merged.Contains(keep) || merged.Contains(merge))
            {
                continue;
            }

            var other = groups[merge].Offers.Values.First();
            groups[keep].Offers[other.StoreId] = other;
            groups[keep] = (groups[keep].Offers, MatchKind.Name);
            merged.Add(keep);
            merged.Add(merge);
            removed.Add(merge);
        }

        return groups
            .Where((_, index) => !removed.Contains(index))
            .Select(g => new ProductMatch(g.Offers, g.Kind))
            .ToList();
    }

    private static double? SameProductByName(Offer a, HashSet<string> wordsA, Offer b, HashSet<string> wordsB)
    {
        if (string.Equals(a.StoreId, b.StoreId, StringComparison.OrdinalIgnoreCase)
            || a.Size is null || a.Size != b.Size
            || !SameBrand(a, b))
        {
            return null;
        }

        var shared = wordsA.Count(wordsB.Contains);
        var union = wordsA.Count + wordsB.Count - shared;
        if (shared < 2 || union == 0)
        {
            return null;
        }

        var score = (double)shared / union;
        return score >= NameThreshold ? score : null;
    }

    private static bool SameBrand(Offer a, Offer b)
    {
        var brandA = Join(a.Brand);
        var brandB = Join(b.Brand);
        if (brandA.Length > 0 && brandB.Length > 0)
        {
            return brandA == brandB;
        }

        // One store left the brand out: the other's brand must start the title.
        var known = brandA.Length > 0 ? brandA : brandB;
        var title = Join(brandA.Length > 0 ? b.Title : a.Title);
        return known.Length == 0 || title.StartsWith(known, StringComparison.Ordinal);
    }

    /// <summary>Name words without the brand and without anything holding a digit (sizes, counts).</summary>
    private static HashSet<string> NameWords(Offer offer)
    {
        var brand = OfferSearch.Words(offer.Brand ?? string.Empty);
        return [.. OfferSearch.Words(offer.Title)
            .Where(w => !w.Any(char.IsDigit) && !brand.Contains(w) && !IgnoredWords.Contains(w))];
    }

    private static string Join(string? text) => string.Concat(OfferSearch.Words(text ?? string.Empty));

    // Words that describe a size or pack, not the product, once the numbers are gone.
    private static readonly HashSet<string> IgnoredWords = new(StringComparer.Ordinal)
    {
        "g", "kg", "ml", "l", "litre", "litres", "liter", "liters", "pack", "pk", "of", "x", "s", "and",
    };
}
