using RandCheck.Core.Models;

namespace RandCheck.Core.Storage;

/// <summary>Saves collected offers and their daily price history.</summary>
public interface IOfferStore
{
    /// <summary>Saves the offer as the latest version and records today's price.</summary>
    Task SaveAsync(Offer offer, CancellationToken cancellationToken = default);
}
