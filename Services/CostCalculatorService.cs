/*
 * CostCalculatorService.cs
 * Helper service to calculate token costs
 */

namespace AiLabShowcase.Services;

public static class CostCalculatorService
{
    // Rates per 1M tokens (USD)
    // Ref: https://openai.com/api/pricing/
    private static readonly Dictionary<string, (decimal Input, decimal Output)> Pricing = new()
    {
        // gpt-4o-mini
        { "gpt-4o-mini", (0.15m, 0.60m) },
        
        // gpt-4o
        { "gpt-4o", (2.50m, 10.00m) },
        
        // gpt-3.5-turbo
        { "gpt-3.5-turbo", (0.50m, 1.50m) },
        
        // Default fallback (assume mini pricing)
        { "default", (0.15m, 0.60m) }
    };

    public static decimal CalculateCost(string modelName, int promptTokens, int completionTokens)
    {
        var key = Pricing.Keys.FirstOrDefault(k => modelName.Contains(k, StringComparison.OrdinalIgnoreCase)) ?? "default";
        var rates = Pricing[key];

        var inputCost = (promptTokens / 1_000_000m) * rates.Input;
        var outputCost = (completionTokens / 1_000_000m) * rates.Output;

        return inputCost + outputCost;
    }

    /// <summary>
    /// 計算有效成本 (Effective Cost)
    /// </summary>
    /// <param name="unitCost">單次執行成本</param>
    /// <param name="successRate">成功率 (0-1.0)</param>
    /// <returns>達成一次成功所需的期望成本</returns>
    public static decimal CalculateEffectiveCost(decimal unitCost, double successRate)
    {
        if (successRate <= 0.01) return unitCost * 100; // Avoid division by zero, penalty for low success
        return unitCost / (decimal)successRate;
    }
}
