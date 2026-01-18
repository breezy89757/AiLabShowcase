/*
 * PromptLabService.cs
 * Service for running prompt A/B experiments with parallel execution
 */

using System.Diagnostics;
using System.Text;
using System.Text.Json;
using AiLabShowcase.Models;
using Azure;
using Azure.AI.OpenAI;
using OpenAI;
using OpenAI.Chat;
using System.ClientModel;

namespace AiLabShowcase.Services;

public class PromptLabModelConfig
{
    public string Name { get; set; } = "";
    public string Provider { get; set; } = "AzureOpenAI";
    public string Endpoint { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string DeploymentName { get; set; } = "";
}

public class PromptLabService
{
    private readonly ILogger<PromptLabService> _logger;
    private readonly List<PromptLabModelConfig> _models = new();
    private readonly PromptEvaluationService _evaluationService;
    private ChatClient? _chatClient;
    private string _currentModel = "";

    public PromptLabService(
        IConfiguration config, 
        ILogger<PromptLabService> logger,
        PromptEvaluationService evaluationService)
    {
        _logger = logger;
        _evaluationService = evaluationService;
        
        var modelsSection = config.GetSection("PromptLab:Models");
        _models = modelsSection.Get<List<PromptLabModelConfig>>() ?? new List<PromptLabModelConfig>();

        if (_models.Count > 0)
        {
            SelectModel(_models[0].Name);
        }
        
        _logger.LogInformation("🧪 PromptLab loaded {Count} models", _models.Count);
    }

    public IReadOnlyList<string> AvailableModels => _models.Select(m => m.Name).ToList();
    public string CurrentModel => _currentModel;

    public void SelectModel(string modelName)
    {
        var model = _models.FirstOrDefault(m => m.Name == modelName);
        if (model == null) return;

        try
        {
            var client = new AzureOpenAIClient(new Uri(model.Endpoint), new AzureKeyCredential(model.ApiKey));
            _chatClient = client.GetChatClient(model.DeploymentName);
            _currentModel = model.Name;
            _logger.LogInformation("🔄 Switched to model: {Model}", modelName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to switch to model: {Model}", modelName);
        }
    }

    /// <summary>
    /// 執行智慧優化迴圈
    /// </summary>
    public async Task<OptimizationResult> RunSmartOptimizationAsync(
        OptimizationTestCase testCase,
        SmartOptimizationConfig config,
        IProgress<string>? progress = null)
    {
        var swResult = Stopwatch.StartNew();
        var result = new OptimizationResult
        {
            TestCaseId = testCase.Id,
            ModelName = _currentModel
        };

        var currentPrompt = testCase.SystemPrompt;
        var previousOptimizations = new StringBuilder();

        for (int roundNum = 1; roundNum <= config.MaxRounds; roundNum++)
        {
            progress?.Report($"🔄 第 {roundNum} 輪優化中...");
            
            // 1. 執行測試
            var responses = await ExecuteTestRoundAsync(testCase, currentPrompt);
            
            // 2. 評估結果 & 生成優化
            progress?.Report($"📊 第 {roundNum} 輪評估中...");
            var round = await _evaluationService.EvaluateAndOptimizeAsync(
                testCase, 
                currentPrompt,
                responses, 
                roundNum, 
                previousOptimizations.ToString());
            
            // 3. 統計成本
            round.TotalPromptTokens = responses.Sum(r => r.PromptTokens);
            round.TotalCompletionTokens = responses.Sum(r => r.CompletionTokens);
            round.EstimatedCostUsd = CostCalculatorService.CalculateCost(_currentModel, round.TotalPromptTokens, round.TotalCompletionTokens);
            
            result.Rounds.Add(round);
            
            // 記錄優化歷程供下一輪參考
            previousOptimizations.AppendLine($"- Round {roundNum}: Strategy={round.OptimizationStrategy}, Score={round.StabilityScore + round.CorrectnessScore}, Cost=${round.EstimatedCostUsd:F5}");

            progress?.Report($"✅ 第 {roundNum} 輪完成：穩定性 {round.StabilityScore}, 正確性 {round.CorrectnessScore}");

            // 檢查是否達標
            if (config.StopOnTarget && 
                round.StabilityScore >= config.TargetScore && 
                round.CorrectnessScore >= config.TargetScore)
            {
                result.ReachedTarget = true;
                progress?.Report($"🏆 已達到目標分數！優化提前結束。");
                break;
            }

            // 更新 Prompt 用於下一輪
            if (!string.IsNullOrEmpty(round.OptimizedPrompt))
            {
                currentPrompt = round.OptimizedPrompt;
            }
        }

        swResult.Stop();
        result.TotalDurationMs = swResult.ElapsedMilliseconds;
        
        return result;
    }

    private async Task<List<ExecutionResponse>> ExecuteTestRoundAsync(OptimizationTestCase testCase, string systemPrompt)
    {
        var tasks = Enumerable.Range(1, testCase.ExecutionCount)
            .Select(async i =>
            {
                var sw = Stopwatch.StartNew();
                try
                {
                    // 使用 SendMessageWithUsageAsync 取得 Token 資訊
                    var (content, usage) = await SendMessageWithUsageAsync(testCase.Question, systemPrompt);
                    sw.Stop();
                    return new ExecutionResponse
                    {
                        ExecutionIndex = i,
                        Content = content,
                        ExecutionTimeMs = sw.ElapsedMilliseconds,
                        IsSuccess = true,
                        PromptTokens = usage.InputTokens,
                        CompletionTokens = usage.OutputTokens
                    };
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    return new ExecutionResponse
                    {
                        ExecutionIndex = i,
                        ErrorMessage = ex.Message,
                        ExecutionTimeMs = sw.ElapsedMilliseconds,
                        IsSuccess = false
                    };
                }
            });

        return (await Task.WhenAll(tasks)).ToList();
    }
    
    // Helper to get usage
    private async Task<(string Content, (int InputTokens, int OutputTokens) Usage)> SendMessageWithUsageAsync(string userMessage, string systemMessage)
    {
        if (_chatClient == null) throw new InvalidOperationException("Model not selected");
        
        var messages = new List<ChatMessage>
        {
            new SystemChatMessage(systemMessage),
            new UserChatMessage(userMessage)
        };

        var response = await _chatClient.CompleteChatAsync(messages);
        var content = response.Value.Content.FirstOrDefault()?.Text ?? string.Empty;
        
        // 取得 Token Usage (OpenAI SDK 支援)
        var usage = (response.Value.Usage.InputTokenCount, response.Value.Usage.OutputTokenCount);
        
        return (content, usage);
    }

    /// <summary>
    /// Run an A/B experiment comparing multiple prompt variants
    /// </summary>
    public async Task<LabExperimentResult> RunExperimentAsync(
        List<PromptVariant> variants,
        LabTestCase testCase,
        IProgress<string>? progress = null)
    {
        var sw = Stopwatch.StartNew();
        var result = new LabExperimentResult { TestCase = testCase };

        progress?.Report($"🧪 開始實驗：{variants.Count} 個版本 x {testCase.ExecutionsPerVariant} 次執行");

        // Run all variants in parallel
        var variantTasks = variants.Select(async variant =>
        {
            progress?.Report($"▶️ 測試 [{variant.Name}]...");
            var variantResult = await RunVariantAsync(variant, testCase, progress);
            return variantResult;
        });

        var variantResults = await Task.WhenAll(variantTasks);
        result.VariantResults = variantResults.ToList();

        sw.Stop();
        result.TotalDurationMs = sw.ElapsedMilliseconds;

        progress?.Report($"✅ 實驗完成！耗時 {result.TotalDurationMs}ms");

        return result;
    }

    private async Task<VariantResult> RunVariantAsync(
        PromptVariant variant,
        LabTestCase testCase,
        IProgress<string>? progress)
    {
        var result = new VariantResult
        {
            VariantId = variant.Id,
            VariantName = variant.Name
        };

        // Run executions in parallel
        var executionTasks = Enumerable.Range(1, testCase.ExecutionsPerVariant)
            .Select(async index =>
            {
                var sw = Stopwatch.StartNew();
                
                try
                {
                    var response = await SendMessageAsync(
                        testCase.Question,
                        variant.SystemPrompt);

                    sw.Stop();

                    // Evaluate correctness
                    var evalResult = await EvaluateResponseAsync(
                        response, 
                        testCase.ExpectedOutput);

                    return new LabExecution
                    {
                        Index = index,
                        Response = response,
                        IsCorrect = evalResult.isCorrect,
                        LatencyMs = sw.ElapsedMilliseconds,
                        EvaluationReason = evalResult.reason
                    };
                }
                catch (Exception ex)
                {
                    sw.Stop();
                    _logger.LogError(ex, "Execution {Index} failed for variant {Variant}", index, variant.Name);
                    
                    return new LabExecution
                    {
                        Index = index,
                        Response = $"Error: {ex.Message}",
                        IsCorrect = false,
                        LatencyMs = sw.ElapsedMilliseconds,
                        EvaluationReason = "執行失敗"
                    };
                }
            });

        var executions = await Task.WhenAll(executionTasks);
        result.Executions = executions.OrderBy(e => e.Index).ToList();

        progress?.Report($"  📊 [{variant.Name}] 完成：{result.AccuracyPercent}% 準確率");

        return result;
    }

    /// <summary>
    /// Use LLM to evaluate if response matches expected output
    /// </summary>
    private async Task<(bool isCorrect, string reason)> EvaluateResponseAsync(
        string response, 
        string expectedOutput)
    {
        // For JSON validation, try parsing first
        if (expectedOutput.ToLower().Contains("json"))
        {
            try
            {
                JsonDocument.Parse(response.Trim());
                return (true, "Valid JSON format");
            }
            catch
            {
                return (false, "Invalid JSON format");
            }
        }

        // For other cases, use LLM to evaluate
        var evaluationPrompt = $@"Evaluate if the RESPONSE matches the EXPECTED criteria.
Output ONLY a JSON object: {{""correct"": true/false, ""reason"": ""brief explanation""}}

EXPECTED: {expectedOutput}

RESPONSE: {response}";

        try
        {
            var evalResponse = await SendMessageAsync(
                evaluationPrompt,
                "You are an evaluation assistant. Output only JSON.");

            // Parse evaluation result
            var jsonStart = evalResponse.IndexOf('{');
            var jsonEnd = evalResponse.LastIndexOf('}');
            if (jsonStart >= 0 && jsonEnd > jsonStart)
            {
                var json = evalResponse.Substring(jsonStart, jsonEnd - jsonStart + 1);
                using var doc = JsonDocument.Parse(json);
                var isCorrect = doc.RootElement.GetProperty("correct").GetBoolean();
                var reason = doc.RootElement.GetProperty("reason").GetString() ?? "";
                return (isCorrect, reason);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Evaluation parsing failed");
        }

        // Fallback: simple string contains check
        var containsExpected = response.Contains(expectedOutput, StringComparison.OrdinalIgnoreCase);
        return (containsExpected, containsExpected ? "Contains expected text" : "Does not contain expected text");
    }

    private async Task<string> SendMessageAsync(string userMessage, string systemPrompt)
    {
        if (_chatClient == null) 
            throw new InvalidOperationException("PromptLab client not initialized. Check PromptLab config in appsettings.json");

        var messages = new List<ChatMessage>
        {
            new SystemChatMessage(systemPrompt),
            new UserChatMessage(userMessage)
        };

        var response = await _chatClient.CompleteChatAsync(messages);
        return response.Value.Content[0].Text;
    }
}
