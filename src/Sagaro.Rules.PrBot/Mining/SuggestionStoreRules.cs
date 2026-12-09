namespace Sagaro.Rules.PrBot.Mining;

/// <summary>The behaviour both stores share: de-duplicate by repo + comment id, list a repo oldest first.</summary>
internal static class SuggestionStoreRules
{
    public static void AddNew(List<StoredSuggestion> existing, IEnumerable<StoredSuggestion> added)
    {
        foreach (StoredSuggestion suggestion in added)
        {
            if (!existing.Any(s => s.CommentId == suggestion.CommentId && SameRepo(s.Repository, suggestion.Repository)))
            {
                existing.Add(suggestion);
            }
        }
    }

    public static IReadOnlyList<StoredSuggestion> Of(IEnumerable<StoredSuggestion> all, string repository) =>
        [.. all.Where(s => SameRepo(s.Repository, repository)).OrderBy(s => s.CreatedAt).ThenBy(s => s.CommentId)];

    private static bool SameRepo(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
