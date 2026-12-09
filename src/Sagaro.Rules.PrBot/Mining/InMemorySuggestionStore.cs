namespace Sagaro.Rules.PrBot.Mining;

public sealed class InMemorySuggestionStore : ISuggestionStore
{
    private readonly Lock _gate = new();
    private readonly List<StoredSuggestion> _suggestions = [];
    private readonly HashSet<(string Repository, string Key)> _proposed = [];

    public Task AddAsync(IReadOnlyList<StoredSuggestion> suggestions, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            SuggestionStoreRules.AddNew(_suggestions, suggestions);
            return Task.CompletedTask;
        }
    }

    public Task<IReadOnlyList<StoredSuggestion>> ListAsync(string repository, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(SuggestionStoreRules.Of(_suggestions, repository));
        }
    }

    public Task<bool> WasProposedAsync(string repository, string clusterKey, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return Task.FromResult(_proposed.Contains((repository.ToUpperInvariant(), clusterKey)));
        }
    }

    public Task MarkProposedAsync(string repository, string clusterKey, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _proposed.Add((repository.ToUpperInvariant(), clusterKey));
            return Task.CompletedTask;
        }
    }
}
