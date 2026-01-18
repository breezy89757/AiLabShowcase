using Azure;
using Azure.AI.OpenAI;
using Azure.Identity;
using Microsoft.Agents.AI;
using Microsoft.Agents.AI.OpenAI;
using Microsoft.Extensions.Options;
using OpenAI.Chat;

namespace AiLabShowcase.Services;

public class AgentFrameworkClient
{
    private readonly AgentFrameworkSettings _settings;
    private readonly ILogger<AgentFrameworkClient> _logger;

    public AgentFrameworkClient(IOptions<AgentFrameworkSettings> settings, ILogger<AgentFrameworkClient> logger)
    {
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<string> RunAsync(string instructions, string prompt, bool? useAzureCliCredential = null, CancellationToken cancellationToken = default)
    {
        var agent = CreateAgent(instructions, useAzureCliCredential);
        try
        {
            var messages = new ChatMessage[] { new UserChatMessage(prompt) };
            var response = await agent.RunAsync(messages, thread: null, options: null, cancellationToken);
            return response.Content[0].Text;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Agent run failed.");
            throw;
        }
    }

    private AIAgent CreateAgent(string instructions, bool? useAzureCliCredential)
    {
        var client = CreateClient(useAzureCliCredential ?? _settings.UseAzureCliCredential);
        var chatClient = client.GetChatClient(_settings.DeploymentName);
        return chatClient.CreateAIAgent(
            instructions: instructions,
            name: "IndustryReportAgent",
            description: "Generates cited industry research reports.",
            tools: null,
            clientFactory: null,
            loggerFactory: null,
            services: null);
    }

    private AzureOpenAIClient CreateClient(bool useAzureCliCredential)
    {
        if (string.IsNullOrWhiteSpace(_settings.Endpoint))
        {
            throw new InvalidOperationException("Missing AgentFramework:Endpoint in appsettings.");
        }

        if (useAzureCliCredential)
        {
            return new AzureOpenAIClient(new Uri(_settings.Endpoint), new AzureCliCredential());
        }

        if (string.IsNullOrWhiteSpace(_settings.ApiKey))
        {
            throw new InvalidOperationException("Missing AgentFramework:ApiKey in appsettings.");
        }

        return new AzureOpenAIClient(new Uri(_settings.Endpoint), new AzureKeyCredential(_settings.ApiKey));
    }
}
