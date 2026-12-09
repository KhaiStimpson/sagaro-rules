namespace Sagaro.Rules.Core.Inference;

/// <summary>One merged review suggestion: the code a reviewer commented on and what they suggested instead.</summary>
public sealed class ReviewSuggestion
{
    public ReviewSuggestion(string before, string after, string reviewer, int pullRequest, string file)
    {
        Before = before;
        After = after;
        Reviewer = reviewer;
        PullRequest = pullRequest;
        File = file;
    }

    /// <summary>The commented lines (or a smaller snippet).</summary>
    public string Before { get; }

    /// <summary>The suggestion block's body.</summary>
    public string After { get; }

    /// <summary>The reviewer's login.</summary>
    public string Reviewer { get; }

    public int PullRequest { get; }

    public string File { get; }
}
