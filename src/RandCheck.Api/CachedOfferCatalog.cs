using RandCheck.Core.Models;
using RandCheck.Core.Storage;

namespace RandCheck.Api;

/// <summary>
/// Keeps the offer list in memory for a few minutes. Prices change once a night, and reading
/// the whole index on every search would use up the table's small free-tier read capacity.
/// </summary>
internal sealed class CachedOfferCatalog(IOfferCatalog inner, TimeProvider clock, TimeSpan lifetime) : IOfferCatalog, IDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IReadOnlyList<Offer>? _offers;
    private DateTimeOffset _loadedAt;

    public async Task<IReadOnlyList<Offer>> GetLatestAsync(CancellationToken cancellationToken = default)
    {
        if (_offers is { } fresh && clock.GetUtcNow() - _loadedAt < lifetime)
        {
            return fresh;
        }

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_offers is null || clock.GetUtcNow() - _loadedAt >= lifetime)
            {
                _offers = await inner.GetLatestAsync(cancellationToken).ConfigureAwait(false);
                _loadedAt = clock.GetUtcNow();
            }

            return _offers;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();
}

/// <summary>Used when no table is configured (local runs without AWS): no offers.</summary>
internal sealed class EmptyOfferCatalog : IOfferCatalog
{
    public Task<IReadOnlyList<Offer>> GetLatestAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Offer>>([]);
}
