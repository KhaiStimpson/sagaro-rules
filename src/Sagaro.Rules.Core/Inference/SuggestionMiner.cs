using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Inference;

/// <summary>
/// Repetition mining (design 8.4): normalize each review suggestion to a canonical rule and cluster the identical
/// ones, so "this fix was suggested 7 times by 3 reviewers" can become a rule.
/// </summary>
public static class SuggestionMiner
{
    public static SuggestionMiningResult Mine(IEnumerable<ReviewSuggestion> suggestions)
    {
        Dictionary<string, Bucket> buckets = new(StringComparer.Ordinal);
        List<Bucket> inOrder = [];
        List<RejectedSuggestion> rejected = [];
        foreach (ReviewSuggestion suggestion in suggestions)
        {
            SuggestionPairResult pair = SuggestionPairExtractor.FromSnippets(suggestion.Before, suggestion.After);
            if (pair.Status == SuggestionPairStatus.NoChange)
            {
                rejected.Add(new RejectedSuggestion(suggestion, pair.Error!));
                continue;
            }

            (string before, string after) = pair.Status == SuggestionPairStatus.Success ? (pair.Before, pair.After) : (suggestion.Before, suggestion.After);
            InferenceResult inferred = RuleInference.Infer(before, after);
            if (!inferred.IsSuccess)
            {
                rejected.Add(new RejectedSuggestion(suggestion, inferred.Error!));
                continue;
            }

            string key = inferred.CanonicalMatch + "\n=>\n" + inferred.CanonicalReplace;
            if (!buckets.TryGetValue(key, out Bucket? bucket))
            {
                bucket = new Bucket(inferred.CanonicalMatch!, inferred.CanonicalReplace!, inferred.Draft!);
                buckets[key] = bucket;
                inOrder.Add(bucket);
            }

            bucket.Members.Add(suggestion);
        }

        List<SuggestionCluster> clusters = [.. inOrder
            .Select(b => new SuggestionCluster(b.Match, b.Replace, b.Draft, b.Members))
            .OrderByDescending(c => c.Count)
            .ThenByDescending(c => c.Reviewers.Count)];
        return new SuggestionMiningResult(clusters, rejected);
    }

    private sealed class Bucket(string match, string replace, RuleDraft draft)
    {
        public string Match { get; } = match;

        public string Replace { get; } = replace;

        public RuleDraft Draft { get; } = draft;

        public List<ReviewSuggestion> Members { get; } = [];
    }
}
