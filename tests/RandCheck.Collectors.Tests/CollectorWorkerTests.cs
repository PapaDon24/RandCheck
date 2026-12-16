using System.Text.Json;
using RandCheck.Collectors.Stores.Makro;
using RandCheck.Core.Models;
using RandCheck.Core.Storage;

namespace RandCheck.Collectors.Tests;

public class CollectorWorkerTests
{
    private sealed class FakeFetcher(Func<Uri, string> respond) : IPageFetcher
    {
        public Task<string> FetchAsync(PageRequest request, CancellationToken cancellationToken = default) => Task.FromResult(respond(request.Url));
    }

    private sealed class MemoryStore : IOfferStore
    {
        public List<Offer> Saved { get; } = [];

        public Task SaveAsync(Offer offer, CancellationToken cancellationToken = default)
        {
            Saved.Add(offer);
            return Task.CompletedTask;
        }
    }

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private static readonly Uri Listing = new("https://www.makro.co.za/grocery/snacks-beverages/biscuits/pr?sid=73z,ujs,eb9");

    [Fact]
    public async Task A_listing_job_queues_its_products_and_the_next_page()
    {
        var store = new MemoryStore();
        var worker = new CollectorWorker(new FakeFetcher(_ => Fixture.Read("Makro/listing-biscuits-page1.html")), store, [new MakroAdapter()]);

        var result = await worker.RunAsync(new CollectJob("makro", Listing, CollectJobKind.Listing, Page: 1, MaxPages: 3));

        Assert.Contains(result.FollowUps, j => j.Kind == CollectJobKind.Listing && j.Page == 2);
        Assert.True(result.FollowUps.Count(j => j.Kind == CollectJobKind.Product) >= 30);
        Assert.Empty(store.Saved);
    }

    [Fact]
    public async Task A_listing_job_stops_at_max_pages()
    {
        var worker = new CollectorWorker(new FakeFetcher(_ => Fixture.Read("Makro/listing-biscuits-page1.html")), new MemoryStore(), [new MakroAdapter()]);

        var result = await worker.RunAsync(new CollectJob("makro", Listing, CollectJobKind.Listing, Page: 3, MaxPages: 3));

        Assert.DoesNotContain(result.FollowUps, j => j.Kind == CollectJobKind.Listing);
    }

    [Fact]
    public async Task A_product_job_saves_the_offer()
    {
        var store = new MemoryStore();
        var worker = new CollectorWorker(new FakeFetcher(_ => Fixture.Read("Makro/product-canola-oil.html")), store, [new MakroAdapter()]);
        var url = new Uri("https://www.makro.co.za/b-well-pure-canola-oil/p/itm60ccd5ad5fe1f?pid=EDOHFZTSVH6ZAZSS");

        var result = await worker.RunAsync(new CollectJob("makro", url, CollectJobKind.Product));

        Assert.True(result.Saved);
        Assert.Empty(result.FollowUps);
        Assert.Equal(67.95m, Assert.Single(store.Saved).PriceZar);
    }

    [Fact]
    public async Task A_page_blocked_by_robots_txt_is_skipped_not_failed()
    {
        var worker = new CollectorWorker(new FakeFetcher(u => throw new DisallowedByRobotsException(u)), new MemoryStore(), [new MakroAdapter()]);

        var result = await worker.RunAsync(new CollectJob("makro", Listing, CollectJobKind.Listing));

        Assert.False(result.Saved);
        Assert.Empty(result.FollowUps);
        Assert.Contains("robots.txt", result.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Jobs_read_the_json_the_nightly_schedule_sends()
    {
        var json = """{"store":"makro","url":"https://www.makro.co.za/grocery/staples/pr?sid=73z,bpe","kind":"Listing","page":1,"maxPages":5}""";

        var job = JsonSerializer.Deserialize<CollectJob>(json, WebJson);

        Assert.Equal(new CollectJob("makro", new Uri("https://www.makro.co.za/grocery/staples/pr?sid=73z,bpe"), CollectJobKind.Listing, 1, 5), job);
    }

    [Fact]
    public async Task Sends_the_request_the_adapter_asks_for()
    {
        PageRequest? sent = null;
        var fetcher = new RecordingFetcher(r => sent = r, Fixture.Read("Game/listing-pantry-page2.json"));
        var worker = new CollectorWorker(fetcher, new MemoryStore(), [new Stores.Game.GameAdapter()]);
        var pantry = new Uri("https://www.game.co.za/Groceries-Beverages/Pantry/l/c/G2064");

        var result = await worker.RunAsync(new CollectJob("game", pantry, CollectJobKind.Listing));

        Assert.NotNull(sent?.JsonBody);
        Assert.Contains("/category/G2064/search", sent!.Url.ToString(), StringComparison.Ordinal);
        Assert.Equal(3, result.FollowUps.Count(j => j.Kind == CollectJobKind.Product));
    }

    private sealed class RecordingFetcher(Action<PageRequest> record, string body) : IPageFetcher
    {
        public Task<string> FetchAsync(PageRequest request, CancellationToken cancellationToken = default)
        {
            record(request);
            return Task.FromResult(body);
        }
    }

    [Fact]
    public async Task A_blocked_page_is_skipped_without_retry_or_follow_ups()
    {
        var url = new Uri("https://www.makro.co.za/x/p/itm1?pid=X");
        var worker = new CollectorWorker(new BlockingFetcher(), new MemoryStore(), [new MakroAdapter()]);

        var result = await worker.RunAsync(new CollectJob("makro", url, CollectJobKind.Product));

        Assert.False(result.Saved);
        Assert.Empty(result.FollowUps);
        Assert.StartsWith("BLOCKED", result.Note, StringComparison.Ordinal);
    }

    private sealed class BlockingFetcher : IPageFetcher
    {
        public Task<string> FetchAsync(PageRequest request, CancellationToken cancellationToken = default) =>
            throw new BlockedByStoreException(request.Url, System.Net.HttpStatusCode.PreconditionFailed);
    }
}
