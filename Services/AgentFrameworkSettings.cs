namespace AiLabShowcase.Services;

public class AgentFrameworkSettings
{
    public string Endpoint { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string DeploymentName { get; set; } = "gpt-4o-mini";
    public bool UseAzureCliCredential { get; set; } = false;
}

public class SearchSettings
{
    public string Provider { get; set; } = "Bing";
    public string ApiKey { get; set; } = string.Empty;
    public string SearchEngineId { get; set; } = string.Empty;
    public string Market { get; set; } = "zh-TW";
}
