/*
 * PromptOptimizationModels.cs
 * Models for prompt optimization testing and evaluation
 */

namespace AiLabShowcase.Models;

/// <summary>
/// 優化測試案例
/// </summary>
public class OptimizationTestCase
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string SystemPrompt { get; set; } = string.Empty;
    public string Question { get; set; } = string.Empty;
    public string ExpectedAnswer { get; set; } = string.Empty;
    public int ExecutionCount { get; set; } = 5;
    public float Temperature { get; set; } = 0.7f;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// 單次執行回應
/// </summary>
public class ExecutionResponse
{
    public int ExecutionIndex { get; set; }
    public string Content { get; set; } = string.Empty;
    public long ExecutionTimeMs { get; set; }
    public bool IsSuccess { get; set; }
    public string? ErrorMessage { get; set; }
    
    // Token Tracking
    public int PromptTokens { get; set; }
    public int CompletionTokens { get; set; }
    public int TotalTokens => PromptTokens + CompletionTokens;
}

/// <summary>
/// 單輪優化結果
/// </summary>
public class OptimizationRound
{
    public int RoundNumber { get; set; }
    public string SystemPrompt { get; set; } = string.Empty;
    public List<ExecutionResponse> Responses { get; set; } = [];
    
    /// <summary>穩定性評分 (0-100)</summary>
    public int StabilityScore { get; set; }
    
    /// <summary>正確性評分 (0-100)</summary>
    public int CorrectnessScore { get; set; }
    
    /// <summary>評估報告</summary>
    public string EvaluationReport { get; set; } = string.Empty;
    
    /// <summary>優化建議</summary>
    public List<string> Suggestions { get; set; } = [];
    
    /// <summary>本輪使用的優化策略</summary>
    public string OptimizationStrategy { get; set; } = string.Empty;
    
    /// <summary>AI 生成的優化後 Prompt</summary>
    public string? OptimizedPrompt { get; set; }
    
    public long TotalDurationMs { get; set; }
    public DateTime ExecutedAt { get; set; } = DateTime.UtcNow;
    
    // Cost Tracking (Sum of all executions in this round)
    public int TotalPromptTokens { get; set; }
    public int TotalCompletionTokens { get; set; }
    public decimal EstimatedCostUsd { get; set; }
}

/// <summary>
/// 完整優化結果
/// </summary>
public class OptimizationResult
{
    public string TestCaseId { get; set; } = string.Empty;
    public string ModelName { get; set; } = string.Empty;
    public List<OptimizationRound> Rounds { get; set; } = [];
    
    /// <summary>最佳輪次</summary>
    public int BestRound => Rounds.Count > 0 
        ? Rounds.OrderByDescending(r => r.StabilityScore + r.CorrectnessScore).First().RoundNumber 
        : 0;
    
    /// <summary>最終穩定性</summary>
    public int FinalStabilityScore => Rounds.Count > 0 ? Rounds.Last().StabilityScore : 0;
    
    /// <summary>最終正確性</summary>
    public int FinalCorrectnessScore => Rounds.Count > 0 ? Rounds.Last().CorrectnessScore : 0;
    
    /// <summary>是否達到目標</summary>
    public bool ReachedTarget { get; set; }
    
    /// <summary>總耗時</summary>
    public long TotalDurationMs { get; set; }
    
    public DateTime CompletedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// 智慧優化配置
/// </summary>
public class SmartOptimizationConfig
{
    /// <summary>最大優化輪數</summary>
    public int MaxRounds { get; set; } = 5;
    
    /// <summary>目標分數 (穩定性和正確性都需達到)</summary>
    public int TargetScore { get; set; } = 85;
    
    /// <summary>達標即停</summary>
    public bool StopOnTarget { get; set; } = true;
}
