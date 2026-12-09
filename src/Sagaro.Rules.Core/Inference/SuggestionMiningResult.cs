namespace Sagaro.Rules.Core.Inference;

public sealed class SuggestionMiningResult
{
    public SuggestionMiningResult(IReadOnlyList<SuggestionCluster> clusters, IReadOnlyList<RejectedSuggestion> rejected)
    {
        Clusters = clusters;
        Rejected = rejected;
    }

    /// <summary>Most-suggested first.</summary>
    public IReadOnlyList<SuggestionCluster> Clusters { get; }

    public IReadOnlyList<RejectedSuggestion> Rejected { get; }
}
