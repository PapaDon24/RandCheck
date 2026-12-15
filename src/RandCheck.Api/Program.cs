using Amazon.DynamoDBv2;
using RandCheck.Api;
using RandCheck.Core.Models;
using RandCheck.Core.Normalisation;
using RandCheck.Core.Search;
using RandCheck.Core.Storage;
using RandCheck.Storage;

var builder = WebApplication.CreateBuilder(args);

// Runs as a normal web app locally; inside AWS Lambda it handles API Gateway HTTP API events.
builder.Services.AddAWSLambdaHosting(LambdaEventSource.HttpApi);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IOfferCatalog>(services =>
{
    var tableName = builder.Configuration["TABLE_NAME"];
    IOfferCatalog source = string.IsNullOrEmpty(tableName)
        ? new EmptyOfferCatalog()
        : new DynamoOfferCatalog(new AmazonDynamoDBClient(), tableName);
    return new CachedOfferCatalog(source, services.GetRequiredService<TimeProvider>(), TimeSpan.FromMinutes(10));
});

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// /api/search?q=canola oil&limit=20
app.MapGet("/api/search", async (string? q, int? limit, IOfferCatalog catalog, CancellationToken cancellationToken) =>
{
    var offers = await catalog.GetLatestAsync(cancellationToken).ConfigureAwait(false);
    var results = OfferSearch.Search(offers, q, Math.Clamp(limit ?? 20, 1, 50));
    return Results.Ok(new { query = q ?? string.Empty, count = results.Count, results = results.Select(ToResult) });
});

// How much has been collected, per store, and when it was last checked.
app.MapGet("/api/stats", async (IOfferCatalog catalog, CancellationToken cancellationToken) =>
{
    var offers = await catalog.GetLatestAsync(cancellationToken).ConfigureAwait(false);
    return Results.Ok(new
    {
        offers = offers.Count,
        stores = offers.GroupBy(o => o.StoreId).ToDictionary(g => g.Key, g => new
        {
            offers = g.Count(),
            lastCheckedAt = g.Max(o => o.CheckedAt),
        }),
    });
});

// Works out a unit price from any title: /api/unit-price?title=Clover Milk 2L&price=39.99
app.MapGet("/api/unit-price", (string title, decimal price) =>
{
    var size = PackSizeParser.Parse(title);
    return size is null
        ? Results.BadRequest(new { error = "No pack size found in the title." })
        : Results.Ok(new { size.Quantity, unit = size.Unit.ToString(), unitPrice = size.UnitPrice(price), label = size.UnitPriceLabel });
});

await app.RunAsync().ConfigureAwait(false);

static object ToResult(Offer o) => new
{
    id = o.Id,
    store = o.StoreId,
    title = o.Title,
    brand = o.Brand,
    priceZar = o.PriceZar,
    unitPriceZar = o.Size?.UnitPrice(o.PriceZar),
    unitPriceLabel = o.Size?.UnitPriceLabel,
    inStock = o.InStock,
    url = o.Url,
    checkedAt = o.CheckedAt,
};

/// <summary>Exposed so integration tests can start the API in memory.</summary>
public partial class Program;
