using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.Cli.PrScan;

/// <summary>What pr-scan found: clusters of identical suggested fixes, largest first, and what couldn't be used.</summary>
internal sealed class PrScanResult(int comments, int withSuggestions, IReadOnlyList<SuggestionCluster> clusters, IReadOnlyList<string> skipped)
{
    public int Comments { get; } = comments;

    public int CommentsWithSuggestions { get; } = withSuggestions;

    public IReadOnlyList<SuggestionCluster> Clusters { get; } = clusters;

    public IReadOnlyList<string> Skipped { get; } = skipped;
}
