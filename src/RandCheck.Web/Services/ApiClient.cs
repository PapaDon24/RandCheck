using System.Net.Http.Json;

namespace RandCheck.Web.Services;

/// <summary>One search result as the API returns it.</summary>
public sealed record SearchResult(
    string Id,
    string Store,
    string Title,
    string? Brand,
    decimal PriceZar,
    decimal? UnitPriceZar,
    string? UnitPriceLabel,
    bool InStock,
    Uri Url,
    DateTimeOffset CheckedAt);

public sealed record SearchResponse(string Query, int Count, IReadOnlyList<SearchResult> Results);

/// <summary>One product with its offer at each store; a store maps to null when it doesn't have it.</summary>
public sealed record ComparedProduct(
    string Title,
    string MatchedBy,
    string? CheapestStore,
    IReadOnlyDictionary<string, SearchResult?> Offers);

public sealed record CompareResponse(string Query, IReadOnlyList<string> Stores, int Count, IReadOnlyList<ComparedProduct> Products);

/// <summary>
/// Calls the RandCheck API. The API address comes from config.json, which the deploy writes
/// next to the site; when it is missing (running locally) the local API on port 5000 is used.
/// </summary>
public sealed class ApiClient(HttpClient siteHttp)
{
    private static readonly Uri LocalApi = new("http://localhost:5000/");
    private Uri? _apiBase;

    public async Task<SearchResponse> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        var api = await GetApiBaseAsync(cancellationToken).ConfigureAwait(false);
        var url = new Uri(api, $"api/search?q={Uri.EscapeDataString(query)}&limit=30");
        return await siteHttp.GetFromJsonAsync<SearchResponse>(url, cancellationToken).ConfigureAwait(false)
            ?? new SearchResponse(query, 0, []);
    }

    public async Task<CompareResponse> CompareAsync(string query, CancellationToken cancellationToken = default)
    {
        var api = await GetApiBaseAsync(cancellationToken).ConfigureAwait(false);
        var url = new Uri(api, $"api/compare?q={Uri.EscapeDataString(query)}&limit=20");
        return await siteHttp.GetFromJsonAsync<CompareResponse>(url, cancellationToken).ConfigureAwait(false)
            ?? new CompareResponse(query, [], 0, []);
    }

    private async Task<Uri> GetApiBaseAsync(CancellationToken cancellationToken)
    {
        if (_apiBase is not null)
        {
            return _apiBase;
        }

        try
        {
            var config = await siteHttp.GetFromJsonAsync<SiteConfig>(new Uri("config.json", UriKind.Relative), cancellationToken).ConfigureAwait(false);
            _apiBase = string.IsNullOrWhiteSpace(config?.ApiBaseUrl) ? LocalApi : new Uri(config.ApiBaseUrl);
        }
        catch (HttpRequestException)
        {
            _apiBase = LocalApi;
        }

        return _apiBase;
    }

    private sealed record SiteConfig(string? ApiBaseUrl);
}
