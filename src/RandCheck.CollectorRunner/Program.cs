// Tries a store adapter against the live website and prints what it collects.
// Usage: dotnet run --project src/RandCheck.CollectorRunner -- makro <category-url> [max-products]
// It waits at least 10 seconds between requests and obeys robots.txt, so keep max-products small.
using System.Globalization;
using System.Text.Json;
using RandCheck.Collectors;
using RandCheck.Collectors.Stores.Game;
using RandCheck.Collectors.Stores.Makro;
using RandCheck.Collectors.Stores.PickNPay;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: <store> <category-url> [max-products]   stores: makro, game, pnp");
    return 1;
}

var adapter = args[0] switch
{
    "makro" => (IStoreAdapter)new MakroAdapter(),
    "game" => new GameAdapter(),
    "pnp" => new PickNPayAdapter(),
    _ => throw new ArgumentException($"Unknown store '{args[0]}'."),
};
var max = args.Length > 2 ? int.Parse(args[2], CultureInfo.InvariantCulture) : 5;

using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
using var fetcher = new PoliteFetcher(http, new FetcherOptions());
var json = new JsonSerializerOptions { WriteIndented = true };

var listingUrl = new Uri(args[1]);
var listingJob = new CollectJob(args[0], listingUrl, CollectJobKind.Listing);
var listing = adapter.ParseListing(listingUrl, await fetcher.FetchAsync(adapter.RequestFor(listingJob)).ConfigureAwait(false));
Console.Error.WriteLine($"Found {listing.ProductUrls.Count} products; next page: {listing.NextPage?.ToString() ?? "none"}");

foreach (var url in listing.ProductUrls.Take(max))
{
    var page = await fetcher.FetchAsync(adapter.RequestFor(new CollectJob(args[0], url, CollectJobKind.Product))).ConfigureAwait(false);
    var offer = adapter.ParseProduct(url, page, DateTimeOffset.UtcNow);
    Console.WriteLine(offer is null ? $"No price found: {url}" : JsonSerializer.Serialize(offer, json));
}

return 0;
