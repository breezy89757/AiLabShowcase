/*
 * ToolDefinitions.cs
 * Defines available tools that the LLM can choose to use.
 * Uses Azure OpenAI Function Calling format.
 */

using System.Text.Json;
using System.Text.Json.Serialization;

namespace AiLabShowcase.Services;

/// <summary>
/// Represents a tool that the LLM can call.
/// </summary>
public class ToolDefinition
{
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public ToolParameters Parameters { get; set; } = new();
}

public class ToolParameters
{
    public string Type { get; set; } = "object";
    public Dictionary<string, ToolProperty> Properties { get; set; } = new();
    public List<string> Required { get; set; } = new();
}

public class ToolProperty
{
    public string Type { get; set; } = "string";
    public string Description { get; set; } = "";

    [JsonPropertyName("enum")]
    public List<string>? EnumValues { get; set; }
}

/// <summary>
/// Represents a tool call request from the LLM.
/// </summary>
public class ToolCall
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Arguments { get; set; } = "{}";
}

/// <summary>
/// Represents the result of executing a tool.
/// </summary>
public class ToolResult
{
    public string ToolCallId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Content { get; set; } = "";
    public bool Success { get; set; } = true;
}

/// <summary>
/// Static registry of available tools.
/// </summary>
public static class ToolRegistry
{
    public static readonly List<ToolDefinition> AvailableTools = new()
    {
        new ToolDefinition
        {
            Name = "web_search",
            Description = "Search the web for current information on a topic. Use this when you need recent data, news, or information that may have changed since your training.",
            Parameters = new ToolParameters
            {
                Properties = new Dictionary<string, ToolProperty>
                {
                    ["query"] = new ToolProperty
                    {
                        Type = "string",
                        Description = "The search query to execute"
                    },
                    ["num_results"] = new ToolProperty
                    {
                        Type = "integer",
                        Description = "Number of results to return (1-10, default 5)"
                    }
                },
                Required = new List<string> { "query" }
            }
        },
        new ToolDefinition
        {
            Name = "knowledge_lookup",
            Description = "Search the local knowledge base for internal documents, policies, or company-specific information.",
            Parameters = new ToolParameters
            {
                Properties = new Dictionary<string, ToolProperty>
                {
                    ["query"] = new ToolProperty
                    {
                        Type = "string",
                        Description = "The search query for the knowledge base"
                    }
                },
                Required = new List<string> { "query" }
            }
        },
        new ToolDefinition
        {
            Name = "calculate",
            Description = "Perform mathematical calculations. Supports basic arithmetic and common functions.",
            Parameters = new ToolParameters
            {
                Properties = new Dictionary<string, ToolProperty>
                {
                    ["expression"] = new ToolProperty
                    {
                        Type = "string",
                        Description = "Mathematical expression to evaluate (e.g., '2 + 2 * 3', 'sqrt(16)', 'pow(2, 10)')"
                    }
                },
                Required = new List<string> { "expression" }
            }
        },
        new ToolDefinition
        {
            Name = "get_current_datetime",
            Description = "Get the current date and time. Use this when the user asks about today's date or current time.",
            Parameters = new ToolParameters
            {
                Properties = new Dictionary<string, ToolProperty>
                {
                    ["timezone"] = new ToolProperty
                    {
                        Type = "string",
                        Description = "Timezone (e.g., 'Asia/Taipei', 'UTC'). Default is local time."
                    }
                },
                Required = new List<string>()
            }
        },
        new ToolDefinition
        {
            Name = "stock_data",
            Description = "Get real-time stock market data including price, change, market cap, P/E ratio, and other financial metrics. Use this when the user asks about stock prices, company valuations, or financial data.",
            Parameters = new ToolParameters
            {
                Properties = new Dictionary<string, ToolProperty>
                {
                    ["symbol"] = new ToolProperty
                    {
                        Type = "string",
                        Description = "Stock ticker symbol (e.g., 'AAPL', 'TSMC', '2330.TW' for Taiwan stocks, 'NVDA')"
                    }
                },
                Required = new List<string> { "symbol" }
            }
        },
        new ToolDefinition
        {
            Name = "fetch_webpage",
            Description = "Fetch and extract the main content from a web page URL. Use this when you need to read the full content of a specific webpage, not just search snippets. The content will be automatically summarized if too long.",
            Parameters = new ToolParameters
            {
                Properties = new Dictionary<string, ToolProperty>
                {
                    ["url"] = new ToolProperty
                    {
                        Type = "string",
                        Description = "The full URL of the webpage to fetch (e.g., 'https://example.com/article')"
                    },
                    ["summarize"] = new ToolProperty
                    {
                        Type = "boolean",
                        Description = "Whether to summarize long content (default: true)"
                    }
                },
                Required = new List<string> { "url" }
            }
        }
    };

    /// <summary>
    /// Convert tools to Azure OpenAI ChatTool format for API calls.
    /// </summary>
    public static string ToJsonSchema()
    {
        var tools = AvailableTools.Select(t => new
        {
            type = "function",
            function = new
            {
                name = t.Name,
                description = t.Description,
                parameters = new
                {
                    type = "object",
                    properties = t.Parameters.Properties.ToDictionary(
                        p => p.Key,
                        p => new { type = p.Value.Type, description = p.Value.Description }
                    ),
                    required = t.Parameters.Required
                }
            }
        });

        return JsonSerializer.Serialize(tools, new JsonSerializerOptions { WriteIndented = true });
    }
}
