using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RandCheck.Api.Tests;

public class HealthEndpointTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Health_returns_ok()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Unit_price_works_for_a_grocery_title()
    {
        using var client = factory.CreateClient();

        var body = await client.GetStringAsync(new Uri("/api/unit-price?title=Clover%20Milk%202L&price=40", UriKind.Relative));

        Assert.Contains("\"unitPrice\":20", body, StringComparison.Ordinal);
    }
}
