namespace Sagaro.Rules.Core.Inference;

public sealed class SuggestionMiningResult(IReadOnlyList<SuggestionCluster> clusters, IReadOnlyList<RejectedSuggestion> rejected)
{
    /// <summary>Most-suggested first.</summary>
    public IReadOnlyList<SuggestionCluster> Clusters { get; } = clusters;

    public IReadOnlyList<RejectedSuggestion> Rejected { get; } = rejected;
}
