using RandCheck.Core.Normalisation;

var builder = WebApplication.CreateBuilder(args);

// Runs as a normal web app locally; inside AWS Lambda it handles API Gateway HTTP API events.
builder.Services.AddAWSLambdaHosting(LambdaEventSource.HttpApi);

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

// Small demo endpoint until search arrives in phase 1: /api/unit-price?title=Clover Milk 2L&price=39.99
app.MapGet("/api/unit-price", (string title, decimal price) =>
{
    var size = PackSizeParser.Parse(title);
    return size is null
        ? Results.BadRequest(new { error = "No pack size found in the title." })
        : Results.Ok(new { size.Quantity, unit = size.Unit.ToString(), unitPrice = size.UnitPrice(price), label = size.UnitPriceLabel });
});

await app.RunAsync().ConfigureAwait(false);

/// <summary>Exposed so integration tests can start the API in memory.</summary>
public partial class Program;
