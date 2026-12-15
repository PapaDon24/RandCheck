using Amazon.DynamoDBv2;
using Amazon.Runtime;
using Microsoft.AspNetCore.Diagnostics;
using RandCheck.Api;
using RandCheck.Core.Matching;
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

// Unhandled errors are logged (CloudWatch in AWS) and answered with a short code, never a stack
// trace: the AWS error code (e.g. AccessDeniedException) or the exception type name.
app.UseExceptionHandler(errors => errors.Run(async context =>
{
    var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var code = error switch
    {
        AmazonServiceException aws when !string.IsNullOrEmpty(aws.ErrorCode) => aws.ErrorCode,
        null => "Unknown",
        _ => error.GetType().Name,
    };
    ApiLog.RequestFailed(app.Logger, error, context.Request.Path, code);
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new { error = code }).ConfigureAwait(false);
}));

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// /api/search?q=canola oil&limit=20
app.MapGet("/api/search", async (string? q, int? limit, IOfferCatalog catalog, CancellationToken cancellationToken) =>
{
    var offers = await catalog.GetLatestAsync(cancellationToken).ConfigureAwait(false);
    var results = OfferSearch.Search(offers, q, Math.Clamp(limit ?? 20, 1, 50));
    return Results.Ok(new { query = q ?? string.Empty, count = results.Count, results = results.Select(ToResult) });
});

// Same product at each store, side by side: /api/compare?q=pasta sauce&limit=20
app.MapGet("/api/compare", async (string? q, int? limit, IOfferCatalog catalog, CancellationToken cancellationToken) =>
{
    var offers = await catalog.GetLatestAsync(cancellationToken).ConfigureAwait(false);
    var hits = OfferSearch.Search(offers, q, 200);

    // A match by barcode may have a different name at the other store, so bring those offers in too.
    var barcodes = hits.Select(o => o.ProductId).OfType<string>().ToHashSet(StringComparer.Ordinal);
    var candidates = hits.Concat(offers.Where(o => o.ProductId is { } id && barcodes.Contains(id)));

    var matches = ProductMatcher.Match(candidates).Take(Math.Clamp(limit ?? 20, 1, 50)).ToList();
    var stores = offers.Select(o => o.StoreId).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToList();
    return Results.Ok(new
    {
        query = q ?? string.Empty,
        stores,
        count = matches.Count,
        products = matches.Select(m => new
        {
            title = m.Offers.Values.First().Title,
            matchedBy = m.MatchedBy.ToString(),
            cheapestStore = m.CheapestStore,
            offers = stores.ToDictionary(s => s, s => m.Offers.TryGetValue(s, out var o) ? ToResult(o) : null),
        }),
    });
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

internal static partial class ApiLog
{
    [LoggerMessage(Level = LogLevel.Error, Message = "Request {Path} failed with {Code}")]
    public static partial void RequestFailed(ILogger logger, Exception? error, string path, string code);
}

/// <summary>Exposed so integration tests can start the API in memory.</summary>
public partial class Program;
