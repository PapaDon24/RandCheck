using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Amazon.DynamoDBv2;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using RandCheck.Core.Models;
using RandCheck.Core.Storage;

namespace RandCheck.Api.Tests;

public class SearchEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private sealed class FakeCatalog(params Offer[] offers) : IOfferCatalog
    {
        public Task<IReadOnlyList<Offer>> GetLatestAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Offer>>(offers);
    }

    private sealed class FailingCatalog : IOfferCatalog
    {
        public Task<IReadOnlyList<Offer>> GetLatestAsync(CancellationToken cancellationToken = default) =>
            throw new AmazonDynamoDBException("not allowed") { ErrorCode = "AccessDeniedException" };
    }

    private static readonly Offer Oil = new(
        "makro:EDOH", "makro", "EDOH", null, "B Well Pure Canola Oil (2 L)", "B Well", null,
        new PackSize(2000m, SizeUnit.Millilitre), new Uri("https://www.makro.co.za/oil?pid=EDOH"),
        67.95m, true, new DateTimeOffset(2026, 12, 13, 1, 0, 0, TimeSpan.Zero));

    private HttpClient Client() => factory
        .WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IOfferCatalog>(new FakeCatalog(Oil))))
        .CreateClient();

    [Fact]
    public async Task Search_returns_matching_offers_with_unit_price()
    {
        using var client = Client();

        var json = await client.GetFromJsonAsync<JsonElement>(new Uri("/api/search?q=canola", UriKind.Relative));

        Assert.Equal(1, json.GetProperty("count").GetInt32());
        var first = json.GetProperty("results")[0];
        Assert.Equal(67.95m, first.GetProperty("priceZar").GetDecimal());
        Assert.Equal(33.98m, first.GetProperty("unitPriceZar").GetDecimal());
        Assert.Equal("per L", first.GetProperty("unitPriceLabel").GetString());
    }

    [Fact]
    public async Task Stats_count_offers_per_store()
    {
        using var client = Client();

        var json = await client.GetFromJsonAsync<JsonElement>(new Uri("/api/stats", UriKind.Relative));

        Assert.Equal(1, json.GetProperty("offers").GetInt32());
        Assert.Equal(1, json.GetProperty("stores").GetProperty("makro").GetProperty("offers").GetInt32());
    }

    [Fact]
    public async Task Storage_failure_returns_500_with_the_aws_error_code_only()
    {
        using var client = factory
            .WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IOfferCatalog>(new FailingCatalog())))
            .CreateClient();

        using var response = await client.GetAsync(new Uri("/api/stats", UriKind.Relative));
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("AccessDeniedException", json.GetProperty("error").GetString());
    }
}
