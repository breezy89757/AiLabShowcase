/*
 * ToolExecutor.cs
 * Executes tools selected by the LLM during agentic conversations.
 */

using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AiLabShowcase.Services;

/// <summary>
/// Executes tools that the LLM decides to call.
/// </summary>
public class ToolExecutor
{
    private readonly WebSearchService _searchService;
    private readonly IKnowledgeStore _knowledgeStore;
    private readonly StockDataService _stockService;
    private readonly WebContentService _webContentService;
    private readonly ILogger<ToolExecutor> _logger;

    public ToolExecutor(
        WebSearchService searchService,
        IKnowledgeStore knowledgeStore,
        StockDataService stockService,
        WebContentService webContentService,
        ILogger<ToolExecutor> logger)
    {
        _searchService = searchService;
        _knowledgeStore = knowledgeStore;
        _stockService = stockService;
        _webContentService = webContentService;
        _logger = logger;
    }

    /// <summary>
    /// Execute a single tool call and return the result.
    /// </summary>
    public async Task<ToolResult> ExecuteAsync(ToolCall toolCall)
    {
        _logger.LogInformation("🔧 Executing tool: {ToolName}", toolCall.Name);

        try
        {
            var args = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(toolCall.Arguments)
                       ?? new Dictionary<string, JsonElement>();

            var content = toolCall.Name switch
            {
                "web_search" => await ExecuteWebSearchAsync(args),
                "knowledge_lookup" => await ExecuteKnowledgeLookupAsync(args),
                "calculate" => ExecuteCalculate(args),
                "get_current_datetime" => ExecuteGetDateTime(args),
                "stock_data" => await ExecuteStockDataAsync(args),
                "fetch_webpage" => await ExecuteFetchWebpageAsync(args),
                _ => $"Unknown tool: {toolCall.Name}"
            };

            return new ToolResult
            {
                ToolCallId = toolCall.Id,
                Name = toolCall.Name,
                Content = content,
                Success = true
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Tool execution failed: {ToolName}", toolCall.Name);
            return new ToolResult
            {
                ToolCallId = toolCall.Id,
                Name = toolCall.Name,
                Content = $"Error: {ex.Message}",
                Success = false
            };
        }
    }

    /// <summary>
    /// Execute multiple tool calls in parallel.
    /// </summary>
    public async Task<List<ToolResult>> ExecuteAllAsync(IEnumerable<ToolCall> toolCalls)
    {
        var tasks = toolCalls.Select(ExecuteAsync);
        var results = await Task.WhenAll(tasks);
        return results.ToList();
    }

    private async Task<string> ExecuteWebSearchAsync(Dictionary<string, JsonElement> args)
    {
        var query = args.GetValueOrDefault("query").GetString() ?? "";
        var numResults = args.TryGetValue("num_results", out var n) ? n.GetInt32() : 5;

        if (string.IsNullOrWhiteSpace(query))
            return "Error: query is required";

        var results = await _searchService.SearchAsync(query, numResults);

        if (!results.Any())
            return "No search results found.";

        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Search results for: \"{query}\"\n");

        foreach (var (result, index) in results.Select((r, i) => (r, i + 1)))
        {
            sb.AppendLine($"[{index}] {result.Title}");
            sb.AppendLine($"    {result.Snippet}");
            sb.AppendLine($"    URL: {result.Url}\n");
        }

        return sb.ToString();
    }

    private async Task<string> ExecuteKnowledgeLookupAsync(Dictionary<string, JsonElement> args)
    {
        var query = args.GetValueOrDefault("query").GetString() ?? "";

        if (string.IsNullOrWhiteSpace(query))
            return "Error: query is required";

        var docs = await _knowledgeStore.SearchAsync(query, 3);

        if (!docs.Any())
            return "No relevant documents found in knowledge base.";

        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Knowledge base results for: \"{query}\"\n");

        foreach (var doc in docs)
        {
            sb.AppendLine($"📄 {doc.Title}");
            sb.AppendLine($"   {doc.Content}\n");
        }

        return sb.ToString();
    }

    private string ExecuteCalculate(Dictionary<string, JsonElement> args)
    {
        var expression = args.GetValueOrDefault("expression").GetString() ?? "";

        if (string.IsNullOrWhiteSpace(expression))
            return "Error: expression is required";

        try
        {
            // Handle common math functions
            expression = Regex.Replace(expression, @"sqrt\((\d+\.?\d*)\)", m =>
                Math.Sqrt(double.Parse(m.Groups[1].Value)).ToString());
            expression = Regex.Replace(expression, @"pow\((\d+\.?\d*),\s*(\d+\.?\d*)\)", m =>
                Math.Pow(double.Parse(m.Groups[1].Value), double.Parse(m.Groups[2].Value)).ToString());
            expression = Regex.Replace(expression, @"abs\((-?\d+\.?\d*)\)", m =>
                Math.Abs(double.Parse(m.Groups[1].Value)).ToString());

            // Use DataTable for basic arithmetic
            var table = new DataTable();
            var result = table.Compute(expression, null);
            return $"{expression} = {result}";
        }
        catch (Exception ex)
        {
            return $"Calculation error: {ex.Message}";
        }
    }

    private string ExecuteGetDateTime(Dictionary<string, JsonElement> args)
    {
        var timezone = args.TryGetValue("timezone", out var tz) ? tz.GetString() : null;

        try
        {
            DateTimeOffset now;
            string tzName;

            if (!string.IsNullOrEmpty(timezone))
            {
                var tzInfo = TimeZoneInfo.FindSystemTimeZoneById(timezone);
                now = TimeZoneInfo.ConvertTime(DateTimeOffset.Now, tzInfo);
                tzName = tzInfo.DisplayName;
            }
            else
            {
                now = DateTimeOffset.Now;
                tzName = TimeZoneInfo.Local.DisplayName;
            }

            return $"Current date/time: {now:yyyy-MM-dd HH:mm:ss} ({tzName})";
        }
        catch (TimeZoneNotFoundException)
        {
            var now = DateTimeOffset.Now;
            return $"Current date/time: {now:yyyy-MM-dd HH:mm:ss} (Local time - timezone '{timezone}' not found)";
        }
    }

    private async Task<string> ExecuteStockDataAsync(Dictionary<string, JsonElement> args)
    {
        var symbol = args.GetValueOrDefault("symbol").GetString() ?? "";

        if (string.IsNullOrWhiteSpace(symbol))
            return "Error: symbol is required";

        var quote = await _stockService.GetQuoteAsync(symbol);

        if (quote == null)
            return $"Could not find stock data for symbol: {symbol}";

        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"📈 Stock Data for {quote.Symbol} ({quote.Name})");
        sb.AppendLine($"━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━");
        sb.AppendLine($"Price: {quote.Currency} {quote.Price:N2}");
        sb.AppendLine($"Change: {quote.Change:+0.00;-0.00} ({quote.ChangePercent:+0.00;-0.00}%)");
        
        if (quote.MarketCap.HasValue)
            sb.AppendLine($"Market Cap: {FormatLargeNumber(quote.MarketCap.Value)}");
        if (quote.PeRatio.HasValue)
            sb.AppendLine($"P/E Ratio: {quote.PeRatio:N2}");
        if (quote.EPS.HasValue)
            sb.AppendLine($"EPS: {quote.EPS:N2}");
        if (quote.Volume.HasValue)
            sb.AppendLine($"Volume: {quote.Volume:N0}");
        if (quote.High52Week.HasValue && quote.Low52Week.HasValue)
            sb.AppendLine($"52-Week Range: {quote.Low52Week:N2} - {quote.High52Week:N2}");
        
        sb.AppendLine($"\nData as of: {quote.Timestamp:yyyy-MM-dd HH:mm}");

        return sb.ToString();
    }

    private static string FormatLargeNumber(decimal value)
    {
        return value switch
        {
            >= 1_000_000_000_000 => $"{value / 1_000_000_000_000:N2}T",
            >= 1_000_000_000 => $"{value / 1_000_000_000:N2}B",
            >= 1_000_000 => $"{value / 1_000_000:N2}M",
            _ => value.ToString("N0")
        };
    }

    private async Task<string> ExecuteFetchWebpageAsync(Dictionary<string, JsonElement> args)
    {
        var url = args.GetValueOrDefault("url").GetString() ?? "";
        var summarize = !args.TryGetValue("summarize", out var s) || s.GetBoolean();

        if (string.IsNullOrWhiteSpace(url))
            return "Error: url is required";

        if (!url.StartsWith("http://") && !url.StartsWith("https://"))
            url = "https://" + url;

        var result = await _webContentService.FetchAsync(url, summarize);

        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"📄 Web Page: {result.Title}");
        sb.AppendLine($"🔗 URL: {result.Url}");
        sb.AppendLine($"━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━");

        if (!string.IsNullOrEmpty(result.Summary))
        {
            sb.AppendLine("\n📝 Summary:");
            sb.AppendLine(result.Summary);
        }
        else
        {
            sb.AppendLine("\n📝 Content:");
            sb.AppendLine(result.Content);
        }

        if (result.WasTruncated)
        {
            sb.AppendLine($"\n⚠️ Original content was {result.OriginalLength:N0} chars, truncated for processing.");
        }

        return sb.ToString();
    }
}
