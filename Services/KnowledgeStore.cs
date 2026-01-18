using AiLabShowcase.Models;

namespace AiLabShowcase.Services;

public interface IKnowledgeStore
{
    Task AddAsync(KnowledgeDocument document, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<KnowledgeDocument>> SearchAsync(string query, int limit = 5, CancellationToken cancellationToken = default);
}

public class InMemoryKnowledgeStore : IKnowledgeStore
{
    private readonly List<KnowledgeDocument> _documents = new();

    public Task AddAsync(KnowledgeDocument document, CancellationToken cancellationToken = default)
    {
        _documents.Add(document);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<KnowledgeDocument>> SearchAsync(string query, int limit = 5, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query) || _documents.Count == 0)
        {
            return Task.FromResult<IReadOnlyList<KnowledgeDocument>>(Array.Empty<KnowledgeDocument>());
        }

        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var ranked = _documents
            .Select(doc => new
            {
                Doc = doc,
                Score = terms.Sum(term => doc.Content.Contains(term, StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            })
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Take(limit)
            .Select(x => x.Doc)
            .ToList();

        return Task.FromResult<IReadOnlyList<KnowledgeDocument>>(ranked);
    }
}
