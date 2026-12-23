using System.Net;

namespace RandCheck.Collectors;

/// <summary>Settings for <see cref="PoliteFetcher"/>.</summary>
public sealed record FetcherOptions
{
    /// <summary>The product token checked against robots.txt groups.</summary>
    public string BotName { get; init; } = "RandCheckBot";

    /// <summary>Full User-Agent header, naming the project and where to read about it.</summary>
    public string UserAgent { get; init; } = "RandCheckBot/0.1 (+https://github.com/PapaDon24/RandCheck)";

    /// <summary>Minimum wait between two requests to the same host. A longer robots.txt Crawl-delay wins.</summary>
    public TimeSpan MinDelay { get; init; } = TimeSpan.FromSeconds(10);
}

/// <summary>Thrown when robots.txt does not allow a URL. The URL must not be fetched.</summary>
public sealed class DisallowedByRobotsException(Uri url)
    : Exception($"robots.txt does not allow {url}")
{
    public Uri Url { get; } = url;
}

/// <summary>Thrown outside the hours a site's robots.txt allows bots ("Visit-time"). The URL must not be fetched now.</summary>
public sealed class OutsideVisitTimeException(Uri url)
    : Exception($"robots.txt does not allow visits to {url.Host} at this time")
{
    public Uri Url { get; } = url;
}

/// <summary>
/// Thrown when the store's bot protection refuses us (403, 412 or 429). Such a request must not
/// be retried: we stop and ask the store instead of getting around the block.
/// </summary>
public sealed class BlockedByStoreException(Uri url, HttpStatusCode status)
    : Exception($"{url.Host} refused {url} with {(int)status} {status}")
{
    public Uri Url { get; } = url;

    public HttpStatusCode Status { get; } = status;
}

/// <summary>
/// Fetches pages politely: obeys each site's robots.txt, waits between requests to the same
/// host, and identifies itself honestly. Never logs in and never retries around blocks.
/// </summary>
public sealed class PoliteFetcher(HttpClient http, FetcherOptions options, TimeProvider? clock = null) : IPageFetcher, IDisposable
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Dictionary<string, RobotsTxt> _robots = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _lastRequest = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>Fetches the page as text, or throws <see cref="DisallowedByRobotsException"/>.</summary>
    public Task<string> GetStringAsync(Uri url, CancellationToken cancellationToken = default) =>
        FetchAsync(new PageRequest(url), cancellationToken);

    /// <summary>Fetches the request as text, or throws <see cref="DisallowedByRobotsException"/>.</summary>
    public async Task<string> FetchAsync(PageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var url = request.Url;

        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var robots = await GetRobotsAsync(url, cancellationToken).ConfigureAwait(false);
            if (!robots.IsAllowed(url))
            {
                throw new DisallowedByRobotsException(url);
            }

            if (!robots.IsVisitTime(_clock.GetUtcNow()))
            {
                throw new OutsideVisitTimeException(url);
            }

            var delay = robots.CrawlDelay is { } crawl && crawl > options.MinDelay ? crawl : options.MinDelay;
            await WaitForTurnAsync(url.Host, delay, cancellationToken).ConfigureAwait(false);

            using var response = await SendAsync(url, cancellationToken, request.JsonBody, request.Accept).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.PreconditionFailed or HttpStatusCode.TooManyRequests)
            {
                throw new BlockedByStoreException(url, response.StatusCode);
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<RobotsTxt> GetRobotsAsync(Uri url, CancellationToken cancellationToken)
    {
        if (_robots.TryGetValue(url.Host, out var cached))
        {
            return cached;
        }

        var robotsUrl = new Uri(url, "/robots.txt");
        await WaitForTurnAsync(url.Host, options.MinDelay, cancellationToken).ConfigureAwait(false);
        using var response = await SendAsync(robotsUrl, cancellationToken).ConfigureAwait(false);

        // Per the robots.txt standard: 4xx means no rules (allow all); a server error means stay away.
        var robots = response.StatusCode switch
        {
            HttpStatusCode.OK => RobotsTxt.Parse(
                await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false),
                options.BotName),
            >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError => RobotsTxt.AllowAll,
            _ => RobotsTxt.Parse("User-agent: *\nDisallow: /", options.BotName),
        };

        _robots[url.Host] = robots;
        return robots;
    }

    private async Task WaitForTurnAsync(string host, TimeSpan delay, CancellationToken cancellationToken)
    {
        if (_lastRequest.TryGetValue(host, out var last))
        {
            var wait = last + delay - _clock.GetUtcNow();
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, _clock, cancellationToken).ConfigureAwait(false);
            }
        }

        _lastRequest[host] = _clock.GetUtcNow();
    }

    private async Task<HttpResponseMessage> SendAsync(Uri url, CancellationToken cancellationToken, string? jsonBody = null, string accept = PageRequest.Html)
    {
        using var request = new HttpRequestMessage(jsonBody is null ? HttpMethod.Get : HttpMethod.Post, url);
        request.Headers.UserAgent.ParseAdd(options.UserAgent);
        request.Headers.Accept.ParseAdd(accept);
        if (jsonBody is not null)
        {
            request.Content = new StringContent(jsonBody, System.Text.Encoding.UTF8, "application/json");
        }

        return await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    public void Dispose() => _lock.Dispose();
}
