/*
 * PromptLabModels.cs
 * Models for Prompt Lab A/B testing experiments
 */

namespace AiLabShowcase.Models;

/// <summary>
/// A prompt variant to test
/// </summary>
public class PromptVariant
{
    public string Id { get; set; } = Guid.NewGuid().ToString()[..8];
    public string Name { get; set; } = "";
    public string SystemPrompt { get; set; } = "";
    public bool IsBaseline { get; set; }
}

/// <summary>
/// A test case with question and expected output
/// </summary>
public class LabTestCase
{
    public string Question { get; set; } = "";
    public string ExpectedOutput { get; set; } = "";
    public int ExecutionsPerVariant { get; set; } = 5;
    public float Temperature { get; set; } = 0.7f;
}

/// <summary>
/// Result of a single execution
/// </summary>
public class LabExecution
{
    public int Index { get; set; }
    public string Response { get; set; } = "";
    public bool IsCorrect { get; set; }
    public long LatencyMs { get; set; }
    public string? EvaluationReason { get; set; }
}

/// <summary>
/// Result for one prompt variant
/// </summary>
public class VariantResult
{
    public string VariantId { get; set; } = "";
    public string VariantName { get; set; } = "";
    public List<LabExecution> Executions { get; set; } = new();
    
    public int TotalExecutions => Executions.Count;
    public int CorrectCount => Executions.Count(e => e.IsCorrect);
    public double AccuracyPercent => TotalExecutions > 0 
        ? Math.Round((double)CorrectCount / TotalExecutions * 100, 1) 
        : 0;
    public double AvgLatencyMs => Executions.Count > 0 
        ? Math.Round(Executions.Average(e => e.LatencyMs), 0) 
        : 0;
}

/// <summary>
/// Complete experiment result
/// </summary>
public class LabExperimentResult
{
    public DateTime RunAt { get; set; } = DateTime.Now;
    public LabTestCase TestCase { get; set; } = new();
    public List<VariantResult> VariantResults { get; set; } = new();
    public long TotalDurationMs { get; set; }
    
    public VariantResult? BestVariant => VariantResults
        .OrderByDescending(v => v.AccuracyPercent)
        .ThenBy(v => v.AvgLatencyMs)
        .FirstOrDefault();
}
