/*
 * AgenticChatService.cs
 * Chat service with agentic tool calling capabilities.
 * LLM can autonomously decide which tools to use.
 */

using Azure;
using Azure.AI.OpenAI;
using OpenAI;
using OpenAI.Chat;
using System.ClientModel;
using System.Text.Json;

namespace AiLabShowcase.Services;

/// <summary>
/// Represents a step in the agentic reasoning process.
/// </summary>
public class AgentStep
{
    public string Type { get; set; } = ""; // "thinking", "tool_call", "tool_result", "response"
    public string Content { get; set; } = "";
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public List<ToolCall>? ToolCalls { get; set; }
    public List<ToolResult>? ToolResults { get; set; }
}

/// <summary>
/// Chat service with agentic tool calling.
/// </summary>
public class AgenticChatService
{
    private readonly ChatClient _chatClient;
    private readonly ToolExecutor _toolExecutor;
    private readonly ILogger<AgenticChatService> _logger;
    private readonly LlmProviderSettings _settings;

    private const int MaxToolIterations = 5;

    public AgenticChatService(
        IConfiguration config,
        ToolExecutor toolExecutor,
        ILogger<AgenticChatService> logger)
    {
        _toolExecutor = toolExecutor;
        _logger = logger;

        _settings = config.GetSection("LlmProvider").Get<LlmProviderSettings>()
            ?? new LlmProviderSettings();

        _chatClient = CreateChatClient(_settings);
        _logger.LogInformation("🤖 Agentic Chat initialized with {ToolCount} tools", ToolRegistry.AvailableTools.Count);
    }

    private ChatClient CreateChatClient(LlmProviderSettings settings)
    {
        if (settings.Provider.Equals("AzureOpenAI", StringComparison.OrdinalIgnoreCase))
        {
            var client = new AzureOpenAIClient(
                new Uri(settings.Endpoint!),
                new AzureKeyCredential(settings.ApiKey!));
            return client.GetChatClient(settings.DeploymentName);
        }
        else
        {
            var options = new OpenAIClientOptions();
            if (!string.IsNullOrEmpty(settings.Endpoint))
                options.Endpoint = new Uri(settings.Endpoint);

            var client = new OpenAIClient(
                new ApiKeyCredential(settings.ApiKey ?? "dummy"),
                options);
            return client.GetChatClient(settings.DeploymentName);
        }
    }

    /// <summary>
    /// Process a user message with agentic tool calling.
    /// Yields steps as they occur for streaming display.
    /// </summary>
    public async IAsyncEnumerable<AgentStep> ProcessAsync(string userMessage, string? systemPrompt = null)
    {
        var messages = new List<ChatMessage>
        {
            new SystemChatMessage(systemPrompt ?? GetDefaultSystemPrompt()),
            new UserChatMessage(userMessage)
        };

        var tools = CreateChatTools();
        var iteration = 0;

        while (iteration < MaxToolIterations)
        {
            iteration++;
            _logger.LogInformation("🔄 Iteration {Iteration}", iteration);

            // Call LLM with tools
            var options = new ChatCompletionOptions();
            foreach (var tool in tools)
            {
                options.Tools.Add(tool);
            }

            ChatCompletion? completion = null;
            string? errorMessage = null;
            
            try
            {
                completion = await _chatClient.CompleteChatAsync(messages, options);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Chat completion failed");
                errorMessage = ex.Message;
            }

            if (errorMessage != null)
            {
                yield return new AgentStep
                {
                    Type = "error",
                    Content = $"Error: {errorMessage}"
                };
                yield break;
            }

            // Check if LLM wants to call tools
            if (completion.FinishReason == ChatFinishReason.ToolCalls)
            {
                var toolCalls = completion.ToolCalls.Select(tc => new ToolCall
                {
                    Id = tc.Id,
                    Name = tc.FunctionName,
                    Arguments = tc.FunctionArguments.ToString()
                }).ToList();

                yield return new AgentStep
                {
                    Type = "tool_call",
                    Content = $"Calling {toolCalls.Count} tool(s): {string.Join(", ", toolCalls.Select(t => t.Name))}",
                    ToolCalls = toolCalls
                };

                // Execute tools
                var results = await _toolExecutor.ExecuteAllAsync(toolCalls);

                yield return new AgentStep
                {
                    Type = "tool_result",
                    Content = string.Join("\n---\n", results.Select(r => $"[{r.Name}]\n{r.Content}")),
                    ToolResults = results
                };

                // Add assistant message with tool calls
                var assistantMessage = new AssistantChatMessage(completion);
                messages.Add(assistantMessage);

                // Add tool results
                foreach (var result in results)
                {
                    var toolResultMessage = new ToolChatMessage(result.ToolCallId, result.Content);
                    messages.Add(toolResultMessage);
                }

                // Continue loop to let LLM process results
                continue;
            }

            // LLM finished - return final response
            var responseContent = completion.Content[0].Text;

            yield return new AgentStep
            {
                Type = "response",
                Content = responseContent
            };

            yield break;
        }

        // Max iterations reached
        yield return new AgentStep
        {
            Type = "response",
            Content = "達到最大工具呼叫次數，請重新嘗試。"
        };
    }

    private List<ChatTool> CreateChatTools()
    {
        return ToolRegistry.AvailableTools.Select(t =>
            ChatTool.CreateFunctionTool(
                t.Name,
                t.Description,
                BinaryData.FromObjectAsJson(new
                {
                    type = "object",
                    properties = t.Parameters.Properties.ToDictionary(
                        p => p.Key,
                        p => new { type = p.Value.Type, description = p.Value.Description }
                    ),
                    required = t.Parameters.Required
                })
            )
        ).ToList();
    }

    private string GetDefaultSystemPrompt()
    {
        return @"You are an intelligent AI assistant with access to tools.

Available tools:
- web_search: Search the internet for current information
- knowledge_lookup: Search internal knowledge base
- calculate: Perform mathematical calculations
- get_current_datetime: Get current date and time

IMPORTANT RULES:
1. Use tools when you need external information or calculations
2. Always explain your reasoning before using tools
3. Synthesize tool results into a clear, helpful response
4. If a tool fails, explain the issue and try an alternative approach
5. Respond in the same language as the user

Be helpful, accurate, and transparent about your capabilities.";
    }
}
