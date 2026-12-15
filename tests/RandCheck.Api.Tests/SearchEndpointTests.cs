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

    private static readonly Offer GameOil = Oil with
    {
        Id = "game:1",
        StoreId = "game",
        StoreProductId = "1",
        Title = "B-WELL CANOLA OIL 2L",
        Brand = "B-WELL",
        PriceZar = 64.99m,
    };

    private static readonly Offer GameRice = GameOil with
    {
        Id = "game:2",
        StoreProductId = "2",
        Title = "TASTIC RICE 2KG",
        Brand = "TASTIC",
        Size = new PackSize(2000m, SizeUnit.Gram),
        PriceZar = 42.99m,
    };

    private HttpClient Client() => factory
        .WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IOfferCatalog>(new FakeCatalog(Oil, GameOil, GameRice))))
        .CreateClient();

    [Fact]
    public async Task Search_returns_matching_offers_with_unit_price()
    {
        using var client = Client();

        var json = await client.GetFromJsonAsync<JsonElement>(new Uri("/api/search?q=pure%20canola", UriKind.Relative));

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

        Assert.Equal(3, json.GetProperty("offers").GetInt32());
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

    [Fact]
    public async Task Compare_puts_the_same_product_side_by_side()
    {
        using var client = Client();

        var json = await client.GetFromJsonAsync<JsonElement>(new Uri("/api/compare?q=canola", UriKind.Relative));

        var product = Assert.Single(json.GetProperty("products").EnumerateArray());
        Assert.Equal("game", product.GetProperty("cheapestStore").GetString());
        Assert.Equal(67.95m, product.GetProperty("offers").GetProperty("makro").GetProperty("priceZar").GetDecimal());
        Assert.Equal(64.99m, product.GetProperty("offers").GetProperty("game").GetProperty("priceZar").GetDecimal());
    }

    [Fact]
    public async Task Compare_leaves_a_store_empty_when_it_does_not_have_the_product()
    {
        using var client = Client();

        var json = await client.GetFromJsonAsync<JsonElement>(new Uri("/api/compare?q=rice", UriKind.Relative));

        var product = Assert.Single(json.GetProperty("products").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, product.GetProperty("offers").GetProperty("makro").ValueKind);
        Assert.Equal("OneStore", product.GetProperty("matchedBy").GetString());
    }
}
