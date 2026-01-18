namespace AiLabShowcase.Models;

public class ReportResult
{
    public string PlanMarkdown { get; set; } = string.Empty;
    public List<string> Queries { get; set; } = new();
    public string ReportMarkdown { get; set; } = string.Empty;
    public List<SearchResult> Sources { get; set; } = new();
    public List<KnowledgeDocument> LocalKnowledge { get; set; } = new();
}
