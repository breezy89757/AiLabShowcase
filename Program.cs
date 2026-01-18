using AiLabShowcase.Components;
using AiLabShowcase.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Agent Framework Settings (for Plan Agent)
builder.Services.AddOptions<AgentFrameworkSettings>()
    .Bind(builder.Configuration.GetSection("AgentFramework"));
builder.Services.AddOptions<SearchSettings>()
    .Bind(builder.Configuration.GetSection("Search"));
builder.Services.PostConfigure<SearchSettings>(options =>
{
    var googleSection = builder.Configuration.GetSection("GoogleSearch");
    var googleApiKey = googleSection["ApiKey"];
    var googleSearchEngineId = googleSection["SearchEngineId"];

    if (!string.IsNullOrWhiteSpace(googleApiKey) || !string.IsNullOrWhiteSpace(googleSearchEngineId))
    {
        if (string.IsNullOrWhiteSpace(options.ApiKey))
        {
            options.ApiKey = googleApiKey ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(options.SearchEngineId))
        {
            options.SearchEngineId = googleSearchEngineId ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(options.Provider) || options.Provider.Equals("Bing", StringComparison.OrdinalIgnoreCase))
        {
            options.Provider = "Google";
        }
    }
});

// Register services
builder.Services.AddHttpClient<WebSearchService>();
builder.Services.AddSingleton<IKnowledgeStore, InMemoryKnowledgeStore>();
builder.Services.AddScoped<AgentFrameworkClient>();
builder.Services.AddScoped<ReportAgentService>();
builder.Services.AddSingleton<MarkdownService>();

// LLM Chat Service (for Chat and Research pages)
builder.Services.AddScoped<LlmChatService>();

// Agentic Tool Calling
builder.Services.AddScoped<ToolExecutor>();
builder.Services.AddScoped<AgenticChatService>();
builder.Services.AddHttpClient<StockDataService>();
builder.Services.AddHttpClient<WebContentService>();

// Prompt Lab
// Prompt Lab
builder.Services.AddScoped<PromptEvaluationService>();
builder.Services.AddScoped<PromptLabService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
