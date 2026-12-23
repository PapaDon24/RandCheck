namespace RandCheck.Collectors;

/// <summary>
/// What to fetch for a page: a plain GET, or a POST with a JSON body for stores whose
/// listings come from a JSON API (Game). <see cref="Url"/> is the address actually requested.
/// </summary>
public sealed record PageRequest(Uri Url, string? JsonBody = null, string Accept = PageRequest.Html)
{
    public const string Html = "text/html,application/xhtml+xml";
    public const string Json = "application/json";
}

/// <summary>Fetches a web page as text. <see cref="PoliteFetcher"/> is the real implementation.</summary>
public interface IPageFetcher
{
    /// <summary>Fetches the request, or throws <see cref="DisallowedByRobotsException"/> if robots.txt forbids it.</summary>
    Task<string> FetchAsync(PageRequest request, CancellationToken cancellationToken = default);

    /// <summary>Fetches a page with a plain GET.</summary>
    Task<string> GetStringAsync(Uri url, CancellationToken cancellationToken = default) =>
        FetchAsync(new PageRequest(url), cancellationToken);
}
