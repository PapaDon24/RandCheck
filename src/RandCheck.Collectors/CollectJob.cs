using System.Text.Json.Serialization;

namespace RandCheck.Collectors;

/// <summary>What kind of page a <see cref="CollectJob"/> points at.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CollectJobKind>))]
public enum CollectJobKind
{
    /// <summary>A category page listing products.</summary>
    Listing,

    /// <summary>A single product page.</summary>
    Product,
}

/// <summary>
/// One page to collect. The nightly schedule queues one listing job per category; each listing
/// job queues its products and the next listing page until <see cref="MaxPages"/> is reached.
/// </summary>
public sealed record CollectJob(string Store, Uri Url, CollectJobKind Kind, int Page = 1, int MaxPages = 5);
