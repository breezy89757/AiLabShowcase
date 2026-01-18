/*
 * LlmChatService.cs
 * A multi-provider LLM chat service with conversation history support.
 * Supports Azure OpenAI and OpenAI-compatible APIs (LiteLLM).
 */

using Azure;
using Azure.AI.OpenAI;
using OpenAI;
using OpenAI.Chat;
using System.ClientModel;

namespace AiLabShowcase.Services;

/// <summary>
/// Configuration for the LLM provider.
/// </summary>
public class LlmProviderSettings
{
    public string Provider { get; set; } = "AzureOpenAI";
    public string? Endpoint { get; set; }
    public string? ApiKey { get; set; }
    public string DeploymentName { get; set; } = "gpt-4o";
    public PricingSettings Pricing { get; set; } = new PricingSettings();
}

public class PricingSettings
{
    public decimal InputPer1K { get; set; } = 0.005m;
    public decimal OutputPer1K { get; set; } = 0.015m;
}

/// <summary>
/// Represents a message in the conversation history.
/// </summary>
public class ConversationMessage
{
    public string Role { get; set; } = "user";
    public string Content { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.Now;
}

/// <summary>
/// A multi-provider LLM chat service with conversation history.
/// </summary>
public class LlmChatService
{
    private ChatClient? _chatClient;
    private readonly ILogger<LlmChatService> _logger;
    private readonly LlmProviderSettings _settings;
    
    private readonly List<ConversationMessage> _history = new();
    private string _systemPrompt = "You are a helpful assistant.";

    private int _totalInputTokens = 0;
    private int _totalOutputTokens = 0;
    private decimal _totalCost = 0;
    private int _totalRequests = 0;
    private TimeSpan _totalDuration = TimeSpan.Zero;

    public int TotalInputTokens => _totalInputTokens;
    public int TotalOutputTokens => _totalOutputTokens;
    public decimal TotalCost => _totalCost;
    public string? LastUsedModel { get; private set; }
    
    public TimeSpan AverageLatency => _totalRequests > 0 
        ? _totalDuration / _totalRequests 
        : TimeSpan.Zero;

    public LlmChatService(IConfiguration config, ILogger<LlmChatService> logger)
    {
        _logger = logger;

        _settings = config.GetSection("LlmProvider").Get<LlmProviderSettings>() 
            ?? new LlmProviderSettings();
            
        try 
        {
            _chatClient = CreateChatClient(_settings);
            _logger.LogInformation("☁️ LLM Initialized: {Deployment} ({Provider})", _settings.DeploymentName, _settings.Provider);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Failed to init LLM: {Message}", ex.Message);
        }
    }

    private ChatClient CreateChatClient(LlmProviderSettings settings)
    {
        if (settings.Provider.Equals("AzureOpenAI", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrEmpty(settings.Endpoint) || string.IsNullOrEmpty(settings.ApiKey))
                throw new InvalidOperationException("Missing Endpoint/ApiKey for Azure OpenAI.");

            var client = new AzureOpenAIClient(new Uri(settings.Endpoint), new AzureKeyCredential(settings.ApiKey));
            return client.GetChatClient(settings.DeploymentName);
        }
        else
        {
            var options = new OpenAIClientOptions();
            if (!string.IsNullOrEmpty(settings.Endpoint))
                 options.Endpoint = new Uri(settings.Endpoint);

            var apiKey = string.IsNullOrEmpty(settings.ApiKey) ? "dummy" : settings.ApiKey;
            
            var client = new OpenAIClient(new ApiKeyCredential(apiKey), options);
            return client.GetChatClient(settings.DeploymentName);
        }
    }

    public string SystemPrompt => _systemPrompt;
    public void SetSystemPrompt(string systemPrompt) => _systemPrompt = systemPrompt;
    public IReadOnlyList<ConversationMessage> History => _history.AsReadOnly();
    public void ClearHistory()
    {
        _history.Clear();
        _totalInputTokens = 0;
        _totalOutputTokens = 0;
        _totalCost = 0;
        _totalRequests = 0;
        _totalDuration = TimeSpan.Zero;
    }

    public async Task<string> SendMessageAsync(string userMessage)
    {
        if (_chatClient == null) throw new InvalidOperationException("Chat client is not initialized.");

        try
        {
            _history.Add(new ConversationMessage { Role = "user", Content = userMessage });

            var messages = new List<ChatMessage> { new SystemChatMessage(_systemPrompt) };
            foreach (var msg in _history)
            {
                if (msg.Role == "user") messages.Add(new UserChatMessage(msg.Content));
                else if (msg.Role == "assistant") messages.Add(new AssistantChatMessage(msg.Content));
            }

            var sw = System.Diagnostics.Stopwatch.StartNew();
            var response = await _chatClient.CompleteChatAsync(messages);
            sw.Stop();
            
            var assistantMessage = response.Value.Content[0].Text;
            TrackUsage(response.Value.Usage, response.Value.Model, sw.Elapsed);

            _history.Add(new ConversationMessage { Role = "assistant", Content = assistantMessage });
            return assistantMessage;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Chat failed.");
            throw;
        }
    }

    public async Task<string> SendSingleMessageAsync(string prompt, string systemPrompt)
    {
        if (_chatClient == null) throw new InvalidOperationException("Chat client is not initialized.");

        var messages = new List<ChatMessage>
        {
            new SystemChatMessage(systemPrompt),
            new UserChatMessage(prompt)
        };

        var response = await _chatClient.CompleteChatAsync(messages);
        TrackUsage(response.Value.Usage, response.Value.Model, TimeSpan.Zero);
        
        return response.Value.Content[0].Text;
    }
    
    private readonly object _usageLock = new();

    private void TrackUsage(ChatTokenUsage usage, string? actualModelName, TimeSpan duration)
    {
        if (usage == null) return;
        
        lock (_usageLock)
        {
            LastUsedModel = actualModelName;
            int input = usage.InputTokenCount;
            int output = usage.OutputTokenCount;
            
            _totalInputTokens += input;
            _totalOutputTokens += output;
            _totalRequests++;
            _totalDuration += duration;
            
            var pricing = GetPricing(actualModelName);
            _totalCost += (input / 1000m) * pricing.Input + (output / 1000m) * pricing.Output;
        }
        
        _logger.LogInformation("🤖 {Model}: In={In}, Out={Out}, Time={Time}s", 
            actualModelName, usage.InputTokenCount, usage.OutputTokenCount, duration.TotalSeconds.ToString("0.0"));
    }

    private static readonly Dictionary<string, (decimal Input, decimal Output)> _pricingTable = new()
    {
        { "gpt-4o", (0.005m, 0.015m) },
        { "gpt-4o-mini", (0.00015m, 0.0006m) },
        { "gpt-4-turbo", (0.01m, 0.03m) },
        { "gpt-3.5-turbo", (0.0005m, 0.0015m) }
    };

    private (decimal Input, decimal Output) GetPricing(string? modelName)
    {
        if (string.IsNullOrEmpty(modelName)) 
            return (_settings.Pricing.InputPer1K, _settings.Pricing.OutputPer1K);

        modelName = modelName.ToLowerInvariant();

        foreach (var key in _pricingTable.Keys)
        {
            if (modelName.Contains(key))
            {
                return _pricingTable[key];
            }
        }

        return (_settings.Pricing.InputPer1K, _settings.Pricing.OutputPer1K);
    }
}
