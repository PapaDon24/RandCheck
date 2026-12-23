using RandCheck.Core.Storage;

namespace RandCheck.Collectors;

/// <summary>Runs one <see cref="CollectJob"/>: fetches the page, saves any offer, and returns follow-up jobs.</summary>
public sealed class CollectorWorker(
    IPageFetcher fetcher,
    IOfferStore store,
    IEnumerable<IStoreAdapter> adapters,
    TimeProvider? clock = null)
{
    private readonly Dictionary<string, IStoreAdapter> _adapters = adapters.ToDictionary(a => a.StoreId, StringComparer.OrdinalIgnoreCase);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<CollectResult> RunAsync(CollectJob job, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (!_adapters.TryGetValue(job.Store, out var adapter))
        {
            return CollectResult.Skipped($"No adapter for store '{job.Store}'.");
        }

        string html;
        try
        {
            html = await fetcher.FetchAsync(adapter.RequestFor(job), cancellationToken).ConfigureAwait(false);
        }
        catch (DisallowedByRobotsException)
        {
            return CollectResult.Skipped($"robots.txt does not allow {job.Url}.");
        }
        catch (OutsideVisitTimeException)
        {
            // The rest of tonight's pages for this store are dropped; tomorrow's run starts again.
            return CollectResult.Skipped($"Outside the store's allowed visit hours: {job.Url}.");
        }
        catch (BlockedByStoreException blocked)
        {
            // Not retried and no follow-up jobs: a blocked store is paused until it allows us.
            return CollectResult.Skipped($"BLOCKED: {blocked.Message}. Not retrying.");
        }

        if (job.Kind == CollectJobKind.Listing)
        {
            var listing = adapter.ParseListing(job.Url, html);
            var followUps = listing.ProductUrls
                .Select(url => new CollectJob(job.Store, url, CollectJobKind.Product))
                .ToList();

            if (listing.NextPage is { } next && job.Page < job.MaxPages)
            {
                followUps.Add(job with { Url = next, Page = job.Page + 1 });
            }

            return new CollectResult(followUps, Saved: false, Note: $"Listing page {job.Page}: {listing.ProductUrls.Count} products.");
        }

        var offer = adapter.ParseProduct(job.Url, html, _clock.GetUtcNow());
        if (offer is null)
        {
            return CollectResult.Skipped($"No price found on {job.Url}.");
        }

        await store.SaveAsync(offer, cancellationToken).ConfigureAwait(false);
        return new CollectResult([], Saved: true, Note: $"Saved {offer.Id} at R{offer.PriceZar}.");
    }
}

/// <summary>The outcome of one job: jobs to queue next, whether an offer was saved, and a log line.</summary>
public sealed record CollectResult(IReadOnlyList<CollectJob> FollowUps, bool Saved, string Note)
{
    public static CollectResult Skipped(string note) => new([], false, note);
}
