using RandCheck.Core.Models;

namespace RandCheck.Core.Storage;

/// <summary>Reads the latest copy of every collected offer.</summary>
public interface IOfferCatalog
{
    Task<IReadOnlyList<Offer>> GetLatestAsync(CancellationToken cancellationToken = default);
}
