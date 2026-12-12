namespace RandCheck.Collectors;

/// <summary>Fetches a web page as text. <see cref="PoliteFetcher"/> is the real implementation.</summary>
public interface IPageFetcher
{
    /// <summary>Fetches the page, or throws <see cref="DisallowedByRobotsException"/> if robots.txt forbids it.</summary>
    Task<string> GetStringAsync(Uri url, CancellationToken cancellationToken = default);
}
