/*
 * WebContentService.cs
 * Fetches and extracts main content from web pages, with optional LLM summarization.
 */

using System.Text.RegularExpressions;
using HtmlAgilityPack;
using Azure;
using Azure.AI.OpenAI;
using OpenAI;
using OpenAI.Chat;
using System.ClientModel;

namespace AiLabShowcase.Services;

public class WebContentResult
{
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";
    public string? Summary { get; set; }
    public int OriginalLength { get; set; }
    public bool WasTruncated { get; set; }
}

public class SummaryModelSettings
{
    public string Provider { get; set; } = "AzureOpenAI";
    public string Endpoint { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string DeploymentName { get; set; } = "gpt-4o-mini";
}

public class WebContentService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<WebContentService> _logger;
    private readonly ChatClient? _summaryClient;
    private readonly SummaryModelSettings _settings;

    private const int MaxContentLength = 15000; // ~4K tokens
    private const int MaxSummaryTokens = 500;

    public WebContentService(
        HttpClient httpClient,
        IConfiguration config,
        ILogger<WebContentService> logger)
    {
        _httpClient = httpClient;
        _httpClient.DefaultRequestHeaders.Add("User-Agent", 
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
        _httpClient.Timeout = TimeSpan.FromSeconds(15);
        _logger = logger;

        _settings = config.GetSection("SummaryModel").Get<SummaryModelSettings>()
            ?? new SummaryModelSettings();

        if (!string.IsNullOrEmpty(_settings.Endpoint) && !string.IsNullOrEmpty(_settings.ApiKey))
        {
            _summaryClient = CreateChatClient(_settings);
            _logger.LogInformation("📝 Summary model: {Model}", _settings.DeploymentName);
        }
    }

    private ChatClient CreateChatClient(SummaryModelSettings settings)
    {
        if (settings.Provider.Equals("AzureOpenAI", StringComparison.OrdinalIgnoreCase))
        {
            var client = new AzureOpenAIClient(
                new Uri(settings.Endpoint),
                new AzureKeyCredential(settings.ApiKey));
            return client.GetChatClient(settings.DeploymentName);
        }
        else
        {
            var options = new OpenAIClientOptions();
            if (!string.IsNullOrEmpty(settings.Endpoint))
                options.Endpoint = new Uri(settings.Endpoint);

            var client = new OpenAIClient(
                new ApiKeyCredential(settings.ApiKey),
                options);
            return client.GetChatClient(settings.DeploymentName);
        }
    }

    /// <summary>
    /// Fetch webpage and extract main content.
    /// </summary>
    public async Task<WebContentResult> FetchAsync(string url, bool summarize = true)
    {
        _logger.LogInformation("🌐 Fetching: {Url}", url);

        try
        {
            var html = await _httpClient.GetStringAsync(url);
            var doc = new HtmlDocument();
            doc.LoadHtml(html);

            // Get title
            var title = doc.DocumentNode.SelectSingleNode("//title")?.InnerText?.Trim() ?? "";
            title = System.Net.WebUtility.HtmlDecode(title);

            // Extract main content
            var content = ExtractMainContent(doc);
            var originalLength = content.Length;

            // Truncate if too long
            var wasTruncated = false;
            if (content.Length > MaxContentLength)
            {
                content = content.Substring(0, MaxContentLength) + "\n\n[Content truncated...]";
                wasTruncated = true;
            }

            var result = new WebContentResult
            {
                Url = url,
                Title = title,
                Content = content,
                OriginalLength = originalLength,
                WasTruncated = wasTruncated
            };

            // Summarize if requested and client available
            if (summarize && _summaryClient != null && content.Length > 500)
            {
                result.Summary = await SummarizeAsync(content, title);
            }

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to fetch {Url}", url);
            return new WebContentResult
            {
                Url = url,
                Content = $"Error fetching page: {ex.Message}"
            };
        }
    }

    private string ExtractMainContent(HtmlDocument doc)
    {
        // Remove script, style, nav, footer, header, ads
        var nodesToRemove = doc.DocumentNode.SelectNodes(
            "//script|//style|//nav|//footer|//header|//aside|//noscript|" +
            "//*[contains(@class, 'nav')]|//*[contains(@class, 'footer')]|" +
            "//*[contains(@class, 'header')]|//*[contains(@class, 'sidebar')]|" +
            "//*[contains(@class, 'ad')]|//*[contains(@class, 'comment')]|" +
            "//*[contains(@id, 'nav')]|//*[contains(@id, 'footer')]|" +
            "//*[contains(@id, 'header')]|//*[contains(@id, 'sidebar')]");

        if (nodesToRemove != null)
        {
            foreach (var node in nodesToRemove.ToList())
            {
                node.Remove();
            }
        }

        // Try to find main content area
        var mainContent = doc.DocumentNode.SelectSingleNode(
            "//article|//main|//*[@role='main']|" +
            "//*[contains(@class, 'article')]|//*[contains(@class, 'content')]|" +
            "//*[contains(@class, 'post')]|//*[contains(@id, 'content')]");

        var contentNode = mainContent ?? doc.DocumentNode.SelectSingleNode("//body") ?? doc.DocumentNode;

        // Get text content
        var text = contentNode.InnerText;

        // Clean up whitespace
        text = Regex.Replace(text, @"[\t]+", " ");
        text = Regex.Replace(text, @"\n{3,}", "\n\n");
        text = Regex.Replace(text, @" {2,}", " ");
        text = text.Trim();

        return text;
    }

    private async Task<string> SummarizeAsync(string content, string title)
    {
        try
        {
            var prompt = $@"Summarize the following web page content in Traditional Chinese.
Focus on the key information and main points.
Output a concise summary (2-3 paragraphs max).

Title: {title}

Content:
{content}";

            var messages = new List<ChatMessage>
            {
                new SystemChatMessage("You are a concise summarizer. Output only the summary in Traditional Chinese."),
                new UserChatMessage(prompt)
            };

            var response = await _summaryClient!.CompleteChatAsync(messages);
            return response.Value.Content[0].Text;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Summarization failed, returning truncated content");
            return null!;
        }
    }
}
