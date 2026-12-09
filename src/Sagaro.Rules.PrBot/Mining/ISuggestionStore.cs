namespace Sagaro.Rules.PrBot.Mining;

/// <summary>Merged review suggestions per repo, and which clusters already got a rule PR.</summary>
public interface ISuggestionStore
{
    /// <summary>Adds suggestions; one the store already has (same repo and comment id) is kept as it was.</summary>
    Task AddAsync(IReadOnlyList<StoredSuggestion> suggestions, CancellationToken cancellationToken);

    /// <summary>A repo's suggestions, oldest first.</summary>
    Task<IReadOnlyList<StoredSuggestion>> ListAsync(string repository, CancellationToken cancellationToken);

    Task<bool> WasProposedAsync(string repository, string clusterKey, CancellationToken cancellationToken);

    Task MarkProposedAsync(string repository, string clusterKey, CancellationToken cancellationToken);
}
