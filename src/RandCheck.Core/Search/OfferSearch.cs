using System.Globalization;
using System.Text;
using RandCheck.Core.Models;

namespace RandCheck.Core.Search;

/// <summary>
/// Simple keyword search over offers. Every word in the query must start a word in the
/// title or brand ("bisc" finds "Biscuit"). Results with more whole-word matches come
/// first, then the cheapest.
/// </summary>
public static class OfferSearch
{
    public static IReadOnlyList<Offer> Search(IEnumerable<Offer> offers, string? query, int limit = 20)
    {
        ArgumentNullException.ThrowIfNull(offers);

        var terms = Words(query ?? string.Empty);
        if (terms.Count == 0 || limit <= 0)
        {
            return [];
        }

        return offers
            .Select(offer => (offer, score: Score(offer, terms)))
            .Where(x => x.score >= 0)
            .OrderByDescending(x => x.score)
            .ThenByDescending(x => x.offer.InStock)
            .ThenBy(x => x.offer.PriceZar)
            .Take(limit)
            .Select(x => x.offer)
            .ToList();
    }

    /// <summary>-1 when a term is missing; otherwise the number of terms that match a whole word.</summary>
    private static int Score(Offer offer, IReadOnlyList<string> terms)
    {
        var words = Words($"{offer.Brand} {offer.Title}");
        var score = 0;
        foreach (var term in terms)
        {
            if (words.Contains(term))
            {
                score++;
            }
            else if (!words.Any(w => w.StartsWith(term, StringComparison.Ordinal)))
            {
                return -1;
            }
        }

        return score;
    }

    /// <summary>Lower-case words with accents and punctuation removed: "Crème-Soda 2L" → ["creme", "soda", "2l"].</summary>
    internal static List<string> Words(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            builder.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        return [.. builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct()];
    }
}
