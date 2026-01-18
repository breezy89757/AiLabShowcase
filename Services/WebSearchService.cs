using System.Text.Json;
using AiLabShowcase.Models;
using Microsoft.Extensions.Options;

namespace AiLabShowcase.Services;

public class WebSearchService
{
    private readonly HttpClient _httpClient;
    private readonly SearchSettings _settings;
    private readonly ILogger<WebSearchService> _logger;

    public WebSearchService(HttpClient httpClient, IOptions<SearchSettings> settings, ILogger<WebSearchService> logger)
    {
        _httpClient = httpClient;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<SearchResult>> SearchAsync(string query, int count = 5, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_settings.ApiKey))
        {
            _logger.LogWarning("Search API key missing. Returning mock data.");
            return CreateMockResults(query, count);
        }

        if (string.Equals(_settings.Provider, "Google", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(_settings.SearchEngineId))
            {
                _logger.LogWarning("SearchEngineId missing for Google search. Returning mock data.");
                return CreateMockResults(query, count);
            }

            return await SearchWithGoogleAsync(query, count, cancellationToken);
        }

        if (!string.Equals(_settings.Provider, "Bing", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Unsupported search provider: {Provider}. Returning mock data.", _settings.Provider);
            return CreateMockResults(query, count);
        }

        var requestUri = $"https://api.bing.microsoft.com/v7.0/search?q={Uri.EscapeDataString(query)}&count={count}&mkt={_settings.Market}";
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        request.Headers.Add("Ocp-Apim-Subscription-Key", _settings.ApiKey);

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();

            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            if (!doc.RootElement.TryGetProperty("webPages", out var webPages) ||
                !webPages.TryGetProperty("value", out var values))
            {
                return Array.Empty<SearchResult>();
            }

            var results = new List<SearchResult>();
            foreach (var item in values.EnumerateArray())
            {
                results.Add(new SearchResult
                {
                    Title = item.GetProperty("name").GetString() ?? string.Empty,
                    Url = item.GetProperty("url").GetString() ?? string.Empty,
                    Snippet = item.GetProperty("snippet").GetString() ?? string.Empty,
                    Source = "Bing"
                });
            }

            return results;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Search failed. Returning mock data.");
            return CreateMockResults(query, count);
        }
    }

    private async Task<IReadOnlyList<SearchResult>> SearchWithGoogleAsync(string query, int count, CancellationToken cancellationToken)
    {
        try
        {
            var requestUri = $"https://www.googleapis.com/customsearch/v1?key={_settings.ApiKey}&cx={_settings.SearchEngineId}&q={Uri.EscapeDataString(query)}&num={Math.Min(count, 10)}";
            using var response = await _httpClient.GetAsync(requestUri, cancellationToken);
            response.EnsureSuccessStatusCode();

            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            if (!doc.RootElement.TryGetProperty("items", out var items))
            {
                return Array.Empty<SearchResult>();
            }

            var results = new List<SearchResult>();
            foreach (var item in items.EnumerateArray())
            {
                results.Add(new SearchResult
                {
                    Title = item.GetProperty("title").GetString() ?? string.Empty,
                    Url = item.GetProperty("link").GetString() ?? string.Empty,
                    Snippet = item.GetProperty("snippet").GetString() ?? string.Empty,
                    Source = "Google"
                });
            }

            return results;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Google Search API failed. Returning mock data.");
            return CreateMockResults(query, count);
        }
    }

    private static IReadOnlyList<SearchResult> CreateMockResults(string query, int count)
    {
        var results = new List<SearchResult>
        {
            new SearchResult
            {
                Title = $"{query} | 最新產業觀測",
                Url = "https://example.com/industry-brief",
                Snippet = $"針對 {query} 的最新趨勢、出貨與需求指標整理。",
                Source = "Mock"
            },
            new SearchResult
            {
                Title = $"{query} | 供需與價格趨勢",
                Url = "https://example.com/supply-demand",
                Snippet = $"分析 {query} 在供應鏈中的價格與庫存變化。",
                Source = "Mock"
            }
        };

        while (results.Count < count)
        {
            results.Add(new SearchResult
            {
                Title = $"{query} | 深度報告 {results.Count + 1}",
                Url = $"https://example.com/report-{results.Count + 1}",
                Snippet = $"{query} 相關的市場規模、競品動態與風險摘要。",
                Source = "Mock"
            });
        }

        return results.Take(count).ToList();
    }
}
