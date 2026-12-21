namespace Sagaro.Rules.Core.Inference;

/// <summary>One merged review suggestion: the code a reviewer commented on and what they suggested instead.</summary>
public sealed class ReviewSuggestion(string before, string after, string reviewer, int pullRequest, string file)
{
    /// <summary>The commented lines (or a smaller snippet).</summary>
    public string Before { get; } = before;

    /// <summary>The suggestion block's body.</summary>
    public string After { get; } = after;

    /// <summary>The reviewer's login.</summary>
    public string Reviewer { get; } = reviewer;

    public int PullRequest { get; } = pullRequest;

    public string File { get; } = file;
}
