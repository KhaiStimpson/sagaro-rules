namespace Sagaro.Rules.Core.Discovery;

/// <summary>One entry in <c>.sagaro/dismissed.yaml</c>: a suggestion nobody wants, by its fingerprint.</summary>
public sealed class DismissedSuggestion(string id, string title)
{
    public string Id { get; } = id;

    /// <summary>For humans reading the file; matching uses only <see cref="Id"/>.</summary>
    public string Title { get; } = title;

    public string? DismissedBy { get; set; }

    public string? Reason { get; set; }

    public static DismissedSuggestion From(Suggestion suggestion, string? dismissedBy = null, string? reason = null) =>
        new(suggestion.Id, suggestion.Title) { DismissedBy = dismissedBy, Reason = reason };
}
