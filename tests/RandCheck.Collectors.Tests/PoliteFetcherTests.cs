using System.Net;

namespace RandCheck.Collectors.Tests;

public class PoliteFetcherTests
{
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Ok(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static readonly FetcherOptions NoDelay = new() { MinDelay = TimeSpan.Zero };

    [Fact]
    public async Task Refuses_a_url_that_robots_txt_disallows()
    {
        using var handler = new FakeHandler(r => r.RequestUri!.AbsolutePath == "/robots.txt"
            ? Ok("User-agent: *\nDisallow: /checkout\n")
            : Ok("page"));
        using var http = new HttpClient(handler);
        using var fetcher = new PoliteFetcher(http, NoDelay);

        await Assert.ThrowsAsync<DisallowedByRobotsException>(
            () => fetcher.GetStringAsync(new Uri("https://shop.example/checkout/pay")));
        Assert.DoesNotContain(handler.Requests, r => r.RequestUri!.AbsolutePath.StartsWith("/checkout", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Sends_an_honest_user_agent_and_reads_robots_txt_once_per_host()
    {
        using var handler = new FakeHandler(r => r.RequestUri!.AbsolutePath == "/robots.txt" ? Ok("User-agent: *\nAllow: /\n") : Ok("page"));
        using var http = new HttpClient(handler);
        using var fetcher = new PoliteFetcher(http, NoDelay);

        await fetcher.GetStringAsync(new Uri("https://shop.example/p/1"));
        await fetcher.GetStringAsync(new Uri("https://shop.example/p/2"));

        Assert.Single(handler.Requests, r => r.RequestUri!.AbsolutePath == "/robots.txt");
        Assert.All(handler.Requests, r => Assert.Contains("RandCheckBot", r.Headers.UserAgent.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Missing_robots_txt_means_everything_is_allowed()
    {
        using var handler = new FakeHandler(r => r.RequestUri!.AbsolutePath == "/robots.txt" ? new HttpResponseMessage(HttpStatusCode.NotFound) : Ok("page"));
        using var http = new HttpClient(handler);
        using var fetcher = new PoliteFetcher(http, NoDelay);

        Assert.Equal("page", await fetcher.GetStringAsync(new Uri("https://shop.example/p/1")));
    }

    [Fact]
    public async Task A_robots_txt_server_error_means_stay_away()
    {
        using var handler = new FakeHandler(r => r.RequestUri!.AbsolutePath == "/robots.txt" ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) : Ok("page"));
        using var http = new HttpClient(handler);
        using var fetcher = new PoliteFetcher(http, NoDelay);

        await Assert.ThrowsAsync<DisallowedByRobotsException>(() => fetcher.GetStringAsync(new Uri("https://shop.example/p/1")));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.PreconditionFailed)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task Bot_protection_refusals_raise_blocked(HttpStatusCode status)
    {
        using var handler = new FakeHandler(r => r.RequestUri!.AbsolutePath == "/robots.txt" ? Ok("User-agent: *\nAllow: /\n") : new HttpResponseMessage(status));
        using var http = new HttpClient(handler);
        using var fetcher = new PoliteFetcher(http, NoDelay);

        var blocked = await Assert.ThrowsAsync<BlockedByStoreException>(() => fetcher.GetStringAsync(new Uri("https://shop.example/p/1")));
        Assert.Equal(status, blocked.Status);
    }
}
