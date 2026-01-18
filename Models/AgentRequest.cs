namespace AiLabShowcase.Models;

public record AgentRequest(
    string Topic,
    string? Audience,
    string? Timeframe,
    string? LocalNotes,
    bool UseAzureCliCredential
);
