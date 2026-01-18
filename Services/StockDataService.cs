/*
 * StockDataService.cs
 * Fetches stock market data from Yahoo Finance API (free, no API key needed).
 */

using System.Text.Json;
using System.Text.Json.Serialization;

namespace AiLabShowcase.Services;

public class StockQuote
{
    public string Symbol { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
    public decimal Change { get; set; }
    public decimal ChangePercent { get; set; }
    public decimal? MarketCap { get; set; }
    public decimal? PeRatio { get; set; }
    public decimal? EPS { get; set; }
    public decimal? DividendYield { get; set; }
    public decimal? High52Week { get; set; }
    public decimal? Low52Week { get; set; }
    public long? Volume { get; set; }
    public string Currency { get; set; } = "USD";
    public DateTime Timestamp { get; set; }
}

public class StockDataService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<StockDataService> _logger;

    public StockDataService(HttpClient httpClient, ILogger<StockDataService> logger)
    {
        _httpClient = httpClient;
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0");
        _logger = logger;
    }

    /// <summary>
    /// Get stock quote from Yahoo Finance.
    /// </summary>
    public async Task<StockQuote?> GetQuoteAsync(string symbol)
    {
        try
        {
            // Yahoo Finance API endpoint
            var url = $"https://query1.finance.yahoo.com/v7/finance/quote?symbols={symbol}";
            
            var response = await _httpClient.GetStringAsync(url);
            var json = JsonDocument.Parse(response);
            
            var result = json.RootElement
                .GetProperty("quoteResponse")
                .GetProperty("result");

            if (result.GetArrayLength() == 0)
            {
                _logger.LogWarning("No data found for symbol: {Symbol}", symbol);
                return null;
            }

            var quote = result[0];
            
            return new StockQuote
            {
                Symbol = GetStringOrDefault(quote, "symbol"),
                Name = GetStringOrDefault(quote, "shortName") ?? GetStringOrDefault(quote, "longName") ?? symbol,
                Price = GetDecimalOrDefault(quote, "regularMarketPrice"),
                Change = GetDecimalOrDefault(quote, "regularMarketChange"),
                ChangePercent = GetDecimalOrDefault(quote, "regularMarketChangePercent"),
                MarketCap = GetNullableDecimal(quote, "marketCap"),
                PeRatio = GetNullableDecimal(quote, "trailingPE"),
                EPS = GetNullableDecimal(quote, "epsTrailingTwelveMonths"),
                DividendYield = GetNullableDecimal(quote, "dividendYield"),
                High52Week = GetNullableDecimal(quote, "fiftyTwoWeekHigh"),
                Low52Week = GetNullableDecimal(quote, "fiftyTwoWeekLow"),
                Volume = GetNullableLong(quote, "regularMarketVolume"),
                Currency = GetStringOrDefault(quote, "currency") ?? "USD",
                Timestamp = DateTime.Now
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to fetch stock data for {Symbol}", symbol);
            return null;
        }
    }

    /// <summary>
    /// Get multiple stock quotes.
    /// </summary>
    public async Task<List<StockQuote>> GetQuotesAsync(params string[] symbols)
    {
        var symbolList = string.Join(",", symbols);
        var results = new List<StockQuote>();

        try
        {
            var url = $"https://query1.finance.yahoo.com/v7/finance/quote?symbols={symbolList}";
            var response = await _httpClient.GetStringAsync(url);
            var json = JsonDocument.Parse(response);

            var resultArray = json.RootElement
                .GetProperty("quoteResponse")
                .GetProperty("result");

            foreach (var quote in resultArray.EnumerateArray())
            {
                results.Add(new StockQuote
                {
                    Symbol = GetStringOrDefault(quote, "symbol"),
                    Name = GetStringOrDefault(quote, "shortName") ?? GetStringOrDefault(quote, "longName") ?? "",
                    Price = GetDecimalOrDefault(quote, "regularMarketPrice"),
                    Change = GetDecimalOrDefault(quote, "regularMarketChange"),
                    ChangePercent = GetDecimalOrDefault(quote, "regularMarketChangePercent"),
                    MarketCap = GetNullableDecimal(quote, "marketCap"),
                    Currency = GetStringOrDefault(quote, "currency") ?? "USD",
                    Timestamp = DateTime.Now
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to fetch multiple stock quotes");
        }

        return results;
    }

    private static string? GetStringOrDefault(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;
    }

    private static decimal GetDecimalOrDefault(JsonElement element, string propertyName)
    {
        if (element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.Number)
            return prop.GetDecimal();
        return 0;
    }

    private static decimal? GetNullableDecimal(JsonElement element, string propertyName)
    {
        if (element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.Number)
            return prop.GetDecimal();
        return null;
    }

    private static long? GetNullableLong(JsonElement element, string propertyName)
    {
        if (element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.Number)
            return prop.GetInt64();
        return null;
    }
}
