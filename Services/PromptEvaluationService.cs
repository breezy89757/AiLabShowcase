/*
 * PromptEvaluationService.cs
 * AI-powered evaluation service for prompt optimization
 * Integrates Prompt Repetition research findings
 */

using System.Text;
using System.Text.Json;
using AiLabShowcase.Models;
using Azure;
using Azure.AI.OpenAI;
using OpenAI.Chat;

namespace AiLabShowcase.Services;

public class PromptEvaluationService
{
    private readonly ChatClient? _evaluatorClient;
    private readonly ILogger<PromptEvaluationService> _logger;
    
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public PromptEvaluationService(IConfiguration config, ILogger<PromptEvaluationService> logger)
    {
        _logger = logger;
        
        // 使用較強模型作為評估器
        var settings = config.GetSection("LlmProvider");
        var endpoint = settings["Endpoint"];
        var apiKey = settings["ApiKey"];
        var deploymentName = settings["DeploymentName"];

        try
        {
            if (!string.IsNullOrEmpty(endpoint) && !string.IsNullOrEmpty(apiKey))
            {
                var client = new AzureOpenAIClient(new Uri(endpoint), new AzureKeyCredential(apiKey));
                _evaluatorClient = client.GetChatClient(deploymentName ?? "gpt-4o");
                _logger.LogInformation("📊 Evaluator using: {Model}", deploymentName);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Evaluator init failed");
        }
    }

    /// <summary>
    /// 評估多次執行結果，返回優化建議
    /// </summary>
    public async Task<OptimizationRound> EvaluateAndOptimizeAsync(
        OptimizationTestCase testCase,
        string actualSystemPrompt,
        List<ExecutionResponse> responses,
        int roundNumber,
        string? previousOptimizations = null,
        CancellationToken ct = default)
    {
        var round = new OptimizationRound
        {
            RoundNumber = roundNumber,
            SystemPrompt = actualSystemPrompt,
            Responses = responses
        };

        if (_evaluatorClient == null)
        {
            round.EvaluationReport = "評估器未初始化";
            round.StabilityScore = 50;
            round.CorrectnessScore = 50;
            return round;
        }

        var evaluationPrompt = BuildEvaluationPrompt(testCase, responses, previousOptimizations);

        try
        {
            var messages = new List<ChatMessage>
            {
                new SystemChatMessage(GetEvaluatorSystemPrompt()),
                new UserChatMessage(evaluationPrompt)
            };

            var response = await _evaluatorClient.CompleteChatAsync(messages, cancellationToken: ct);
            var content = response.Value.Content.FirstOrDefault()?.Text ?? string.Empty;

            ParseEvaluationResult(content, round);

            _logger.LogInformation("Round {Round}: Stability={Stability}, Correctness={Correctness}",
                roundNumber, round.StabilityScore, round.CorrectnessScore);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Evaluation failed for round {Round}", roundNumber);
            round.EvaluationReport = $"評估失敗: {ex.Message}";
            round.StabilityScore = 0;
            round.CorrectnessScore = 0;
        }

        return round;
    }

    private static string GetEvaluatorSystemPrompt()
    {
        return """
            你是一個專業的 Prompt 工程師和評估專家。你的任務是分析多次 LLM 執行的結果並提供精確的優化建議。

            ## 評估標準

            ### 穩定性評分 (0-100)
            - 100: 所有回答完全一致
            - 80-99: 核心內容一致，僅有微小表述差異
            - 60-79: 主要結論相同，但格式或細節有明顯差異
            - 40-59: 回答方向一致，但內容差異較大
            - 0-39: 回答不一致，存在矛盾

            ### 正確性評分 (0-100)
            - 100: 完全符合預期答案
            - 80-99: 符合預期，可能有額外的正確補充
            - 60-79: 大致正確，但有小錯誤或遺漏
            - 40-59: 部分正確，有明顯錯誤
            - 0-39: 錯誤或不相關

            ## 優化策略

            當生成優化後的 Prompt 時，請遵循以下原則：

            1. **具體化**：將模糊的指令改為具體要求
            2. **結構化**：加入格式要求，如「請以 X 格式回答」
            3. **約束化**：明確限制回答長度、風格或範圍
            4. **範例化**：如果適合，可加入簡短範例
            5. **🔄 重複強化 (Prompt Repetition)**：
               - 這是 Google Research 2025 年論文證實的技術
               - 對於關鍵指令，將其重複 2-3 次可顯著提升準確率
               - 例如：「Output JSON. Output JSON. No other text.」
               - 原理：Decoder-only 模型的因果注意力機制限制，重複可模擬雙向注意力
               - 適用場景：格式控制、語言限制、關鍵約束
            6. **保守修改**：只修改有問題的部分，不要大幅改動

            ## 回覆格式

            請以 JSON 格式回覆：
            {
                "stabilityScore": 85,
                "correctnessScore": 90,
                "evaluationReport": "詳細分析每次回答的差異和問題...",
                "suggestions": ["具體建議1", "具體建議2"],
                "optimizationStrategy": "本輪使用的主要優化策略描述",
                "optimizedPrompt": "完整的優化後 System Prompt"
            }

            重要：optimizedPrompt 必須是可以直接使用的完整 Prompt，不要使用 [原本的內容] 這類佔位符。
            如果評分已經很高(>=85)，optimizedPrompt 可以維持原狀或只做微調。
            """;
    }

    private static string BuildEvaluationPrompt(
        OptimizationTestCase testCase,
        List<ExecutionResponse> responses,
        string? previousOptimizations)
    {
        var sb = new StringBuilder();
        sb.AppendLine("## 測試案例資訊");
        sb.AppendLine();
        sb.AppendLine("### System Prompt");
        sb.AppendLine("```");
        sb.AppendLine(testCase.SystemPrompt);
        sb.AppendLine("```");
        sb.AppendLine();
        sb.AppendLine("### 問題");
        sb.AppendLine(testCase.Question);
        sb.AppendLine();
        sb.AppendLine("### 預期答案");
        sb.AppendLine(testCase.ExpectedAnswer);
        sb.AppendLine();

        if (!string.IsNullOrEmpty(previousOptimizations))
        {
            sb.AppendLine("### 前幾輪的優化嘗試");
            sb.AppendLine(previousOptimizations);
            sb.AppendLine("請避免重複使用無效的優化策略，嘗試新的方向。");
            sb.AppendLine();
        }

        sb.AppendLine("## 執行結果");
        sb.AppendLine();

        foreach (var response in responses)
        {
            sb.AppendLine($"### 第 {response.ExecutionIndex} 次執行 ({response.ExecutionTimeMs}ms)");
            if (response.IsSuccess)
            {
                sb.AppendLine("```");
                sb.AppendLine(response.Content);
                sb.AppendLine("```");
            }
            else
            {
                sb.AppendLine($"**執行失敗**: {response.ErrorMessage}");
            }
            sb.AppendLine();
        }

        sb.AppendLine("請分析以上執行結果，給出穩定性評分、正確性評分、詳細評估報告和優化建議。");
        sb.AppendLine("如果需要強化關鍵指令的遵守程度，考慮使用 Prompt Repetition 策略。");

        return sb.ToString();
    }

    private static void ParseEvaluationResult(string content, OptimizationRound round)
    {
        try
        {
            var jsonStart = content.IndexOf('{');
            var jsonEnd = content.LastIndexOf('}');

            if (jsonStart >= 0 && jsonEnd > jsonStart)
            {
                var json = content[jsonStart..(jsonEnd + 1)];
                var parsed = JsonSerializer.Deserialize<EvaluationResponse>(json, JsonOptions);

                if (parsed != null)
                {
                    round.StabilityScore = parsed.StabilityScore;
                    round.CorrectnessScore = parsed.CorrectnessScore;
                    round.EvaluationReport = parsed.EvaluationReport ?? string.Empty;
                    round.Suggestions = parsed.Suggestions ?? [];
                    round.OptimizationStrategy = parsed.OptimizationStrategy ?? string.Empty;
                    round.OptimizedPrompt = parsed.OptimizedPrompt;
                    return;
                }
            }
        }
        catch
        {
            // 解析失敗，使用原始內容
        }

        // Fallback
        round.EvaluationReport = content;
        round.StabilityScore = 50;
        round.CorrectnessScore = 50;
        round.Suggestions = ["無法解析評估結果，請查看詳細報告"];
    }

    private class EvaluationResponse
    {
        public int StabilityScore { get; set; }
        public int CorrectnessScore { get; set; }
        public string? EvaluationReport { get; set; }
        public List<string>? Suggestions { get; set; }
        public string? OptimizationStrategy { get; set; }
        public string? OptimizedPrompt { get; set; }
    }
}
