using System.Text;
using System.Text.Json;
using AiLabShowcase.Models;

namespace AiLabShowcase.Services;

public class ReportAgentService
{
    private readonly AgentFrameworkClient _agentClient;
    private readonly WebSearchService _searchService;
    private readonly IKnowledgeStore _knowledgeStore;
    private readonly ILogger<ReportAgentService> _logger;

    public ReportAgentService(
        AgentFrameworkClient agentClient,
        WebSearchService searchService,
        IKnowledgeStore knowledgeStore,
        ILogger<ReportAgentService> logger)
    {
        _agentClient = agentClient;
        _searchService = searchService;
        _knowledgeStore = knowledgeStore;
        _logger = logger;
    }

    public async Task<ReportResult> RunAsync(AgentRequest request, IProgress<AgentLog>? progress, CancellationToken cancellationToken = default)
    {
        void Log(string stage, string message)
        {
            progress?.Report(new AgentLog(DateTime.Now, stage, message));
        }

        Log("Plan", "正在建立研究計畫與查詢策略...");
        var plan = await GeneratePlanAsync(request, cancellationToken);

        if (!string.IsNullOrWhiteSpace(request.LocalNotes))
        {
            await _knowledgeStore.AddAsync(new KnowledgeDocument
            {
                Title = $"本地備註：{request.Topic}",
                Content = request.LocalNotes
            }, cancellationToken);
        }

        Log("Search", $"開始搜尋 {plan.Queries.Count} 組查詢...");
        var sources = new List<SearchResult>();

        foreach (var query in plan.Queries)
        {
            Log("Search", $"🔎 {query}");
            var results = await _searchService.SearchAsync(query, 4, cancellationToken);
            sources.AddRange(results);
        }

        var distinctSources = sources
            .GroupBy(r => r.Url)
            .Select(g => g.First())
            .ToList();

        Log("RAG", "檢索本地知識庫..." );
        var localKnowledge = await _knowledgeStore.SearchAsync(request.Topic, 5, cancellationToken);

        Log("Synthesize", "產出報告草稿..." );
        var report = await SynthesizeAsync(request, plan, distinctSources, localKnowledge, cancellationToken);

        return new ReportResult
        {
            PlanMarkdown = plan.PlanMarkdown,
            Queries = plan.Queries,
            ReportMarkdown = report,
            Sources = distinctSources,
            LocalKnowledge = localKnowledge.ToList()
        };
    }

    private async Task<PlanResult> GeneratePlanAsync(AgentRequest request, CancellationToken cancellationToken)
    {
        var audience = string.IsNullOrWhiteSpace(request.Audience) ? "投研/管理層" : request.Audience;
        var timeframe = string.IsNullOrWhiteSpace(request.Timeframe) ? "近 3-6 個月" : request.Timeframe;

        var prompt = $@"
使用者主題：{request.Topic}
    受眾：{audience}
    時間範圍：{timeframe}

請建立研究計畫與查詢清單，輸出 JSON：
{{
    ""plan"": [""步驟 1"", ""步驟 2""],
    ""queries"": [""查詢 1"", ""查詢 2"", ""查詢 3""]
}}
規則：
- 使用繁體中文
- 查詢要覆蓋：市場規模/需求、供應鏈/產能、競品/風險
- queries 3~5 個
";

        var instructions = "你是資深投研助理，擅長拆解研究問題並產出高品質查詢。";

        var raw = await _agentClient.RunAsync(instructions, prompt, request.UseAzureCliCredential, cancellationToken);
        var json = ExtractJson(raw);

        try
        {
            var payload = JsonSerializer.Deserialize<PlanPayload>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            }) ?? new PlanPayload();

            var planMarkdown = payload.Plan.Count == 0
                ? "- 盤點產業背景與需求動能\n- 蒐集供應鏈/產能變化\n- 分析競品/風險與展望"
                : string.Join("\n", payload.Plan.Select(step => $"- {step}"));

            return new PlanResult
            {
                PlanMarkdown = planMarkdown,
                Queries = payload.Queries.Count == 0
                    ? new List<string> { request.Topic, $"{request.Topic} 需求 成長", $"{request.Topic} 供應鏈 產能", $"{request.Topic} 競品 風險" }
                    : payload.Queries
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse plan JSON. Falling back.");
            return new PlanResult
            {
                PlanMarkdown = "- 盤點產業背景與需求動能\n- 蒐集供應鏈/產能變化\n- 分析競品/風險與展望",
                Queries = new List<string> { request.Topic, $"{request.Topic} 需求 成長", $"{request.Topic} 供應鏈 產能" }
            };
        }
    }

    private async Task<string> SynthesizeAsync(
        AgentRequest request,
        PlanResult plan,
        IReadOnlyList<SearchResult> sources,
        IReadOnlyList<KnowledgeDocument> localKnowledge,
        CancellationToken cancellationToken)
    {
        var audience = string.IsNullOrWhiteSpace(request.Audience) ? "投研/管理層" : request.Audience;
        var timeframe = string.IsNullOrWhiteSpace(request.Timeframe) ? "近 3-6 個月" : request.Timeframe;

        var sourceBlock = new StringBuilder();
        for (var i = 0; i < sources.Count; i++)
        {
            sourceBlock.AppendLine($"[{i + 1}] {sources[i].Title}");
            sourceBlock.AppendLine($"{sources[i].Snippet}");
            sourceBlock.AppendLine($"{sources[i].Url}\n");
        }

        var localBlock = new StringBuilder();
        foreach (var doc in localKnowledge)
        {
            localBlock.AppendLine($"- {doc.Title}\n{doc.Content}\n");
        }

        var prompt = $@"
你是一位資深產業研究分析師，請根據資料撰寫報告。

主題：{request.Topic}
受眾：{audience}
時間範圍：{timeframe}

請輸出 Markdown，格式如下：
# 產業報告摘要：{request.Topic}

## 一、關鍵結論
- 條列 3~5 點，需明確、有數據或趨勢描述

## 二、需求與旺季判斷
- 說明目前是否為旺季、轉折期或淡季，提供時間點

## 三、供應鏈/產能與競品動態
- 條列重點與風險

## 四、投資與策略意涵
- 條列可能的機會與風險

## 五、引用來源
- 使用 [1] [2] 格式標記引用來源（最多 6 筆）

資料來源：
{sourceBlock}

本地知識（如有）：
{localBlock}

規則：
- 僅能使用資料來源或本地知識所提供的資訊
- 所有數據或關鍵主張必須有 [n] 引用
- 使用繁體中文（台灣）
";

        var instructions = "你是嚴謹的產業研究分析師，重視可追溯證據。";
        return await _agentClient.RunAsync(instructions, prompt, request.UseAzureCliCredential, cancellationToken);
    }

    private static string ExtractJson(string content)
    {
        var start = content.IndexOf("{");
        var end = content.LastIndexOf("}");
        if (start >= 0 && end > start)
        {
            return content.Substring(start, end - start + 1);
        }

        return content;
    }

    private class PlanPayload
    {
        public List<string> Plan { get; set; } = new();
        public List<string> Queries { get; set; } = new();
    }

    private class PlanResult
    {
        public string PlanMarkdown { get; set; } = string.Empty;
        public List<string> Queries { get; set; } = new();
    }
}
