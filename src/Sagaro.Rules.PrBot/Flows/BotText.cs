using System.Globalization;
using System.Text;
using Sagaro.Rules.Core.Inference;
using Sagaro.Rules.PrBot.GitHub;
using Sagaro.Rules.PrBot.Mining;

namespace Sagaro.Rules.PrBot.Flows;

/// <summary>
/// Everything the bot writes on GitHub, in Sagaro's voice: the plain answer first, the evidence one click away. Logins
/// are always in backticks so nobody gets notified.
/// </summary>
public static class BotText
{
    public const string Commands =
        "I understand `/rule warn \"message\"`, `/rule error \"message\"`, `/rule info \"message\"` and `/rule replace` with a suggestion block.";

    public static string Help(string? error) => error is null ? Commands : $"{error} {Commands}";

    public static string ReplaceNeedsSuggestion() =>
        "`/rule replace` needs a suggestion block to take the replacement from. Add one with the code you want instead, "
        + "or use `/rule warn \"message\"` to flag the code without a fix.";

    public static string NothingToBan(int startLine, int endLine) =>
        $"I couldn't find a call, member access or `new` on {Lines(startLine, endLine)} to flag. Comment on the line with the code the rule should catch.";

    public static string CouldNotRead(string path, string error) => $"I couldn't read `{path}` at this commit: {error}";

    public static string CouldNotInfer(string error) => $"I couldn't make a rule from this suggestion: {error}";

    public static string Failed(string error) => $"I didn't open a rule PR. {error}";

    public static string AlreadyExists(ExistingRule existing) =>
        $"**{existing.Id}** already covers this (`{existing.Path}`, match `{existing.Match}`), so I didn't open a PR.";

    public static string BanOpened(ProposedRule rule, PullRequestInfo pull, CodeSelection selection, string severity)
    {
        StringBuilder sb = new();
        sb.Append(CultureInfo.InvariantCulture, $"Opened #{pull.Number}: **{rule.Id}** flags `{selection.Code}` as {Article(severity)} {severity}. ");
        sb.Append(CultureInfo.InvariantCulture, $"I picked `{selection.Code}` because {selection.Reason}");
        sb.Append(selection.Alternatives.Count == 0 ? "." : $"; also on that line: {Joined(selection.Alternatives)}.");
        if (selection.SyntaxOnly)
        {
            sb.Append(" Its types are declared elsewhere in the repo, so the pattern matches by name only: check it before merging.");
        }

        return sb.ToString();
    }

    public static string ReplaceOpened(ProposedRule rule, PullRequestInfo pull, string match, string replace) =>
        $"Opened #{pull.Number}: **{rule.Id}** replaces `{match}` with `{replace}`, with a code fix.";

    public static string BanBody(ProposedRule rule, ReviewComment comment, CodeSelection selection, string severity, string message, string lineText)
    {
        StringBuilder sb = new();
        sb.Append(CultureInfo.InvariantCulture, $"**{rule.Id} flags `{selection.Match}`** as {Article(severity)} {severity}: \"{message}\"\n\n");
        sb.Append(CultureInfo.InvariantCulture, $"From [a review comment]({comment.HtmlUrl}) on #{comment.PullRequestNumber}, `{comment.Path}` {Lines(StartLine(comment), EndLine(comment))}:\n\n");
        AppendCode(sb, lineText);
        sb.Append("| | |\n|---|---|\n");
        sb.Append(CultureInfo.InvariantCulture, $"| Rule file | `{rule.Path}` |\n");
        sb.Append(CultureInfo.InvariantCulture, $"| Pattern | `{selection.Match}` |\n");
        sb.Append(CultureInfo.InvariantCulture, $"| Severity | {severity} |\n");
        sb.Append(CultureInfo.InvariantCulture, $"| Picked | `{selection.Code}`, because {selection.Reason}");
        sb.Append(selection.Alternatives.Count == 0 ? " |\n\n" : $" (also on that line: {Joined(selection.Alternatives)}) |\n\n");
        if (selection.SyntaxOnly)
        {
            sb.Append("> The types on that line are declared elsewhere in the repo, so this pattern matches by name only. Check it before merging.\n\n");
        }

        sb.Append("Merging this PR turns the rule on for every project in the repo. Too broad? Edit the pattern or add a `scope` first.\n\n");
        sb.Append(CultureInfo.InvariantCulture, $"---\nCreated by Sagaro Rules from a review comment by `{comment.User.Login}`.\n");
        return sb.ToString();
    }

    public static string ReplaceBody(ProposedRule rule, ReviewComment comment, InferredRule inferred)
    {
        StringBuilder sb = new();
        sb.Append(CultureInfo.InvariantCulture, $"**{rule.Id} replaces `{inferred.Draft.Match}` with `{inferred.Draft.Replace}`** ({inferred.Draft.Severity}, with a code fix).\n\n");
        sb.Append(CultureInfo.InvariantCulture, $"From [a review comment]({comment.HtmlUrl}) on #{comment.PullRequestNumber}, `{comment.Path}` {Lines(StartLine(comment), EndLine(comment))}. ");
        sb.Append("The suggestion is the rule's example:\n\n");
        AppendExamples(sb, inferred);
        AppendRuleTable(sb, rule, inferred);
        sb.Append(CultureInfo.InvariantCulture, $"---\nCreated by Sagaro Rules from a review comment by `{comment.User.Login}`.\n");
        return sb.ToString();
    }

    public static string MinedBody(ProposedRule rule, SuggestionCluster cluster, IReadOnlyList<StoredSuggestion> evidence, InferredRule inferred)
    {
        StringBuilder sb = new();
        sb.Append(CultureInfo.InvariantCulture, $"**This fix was suggested {Times(cluster.Count)} by {Plural(cluster.Reviewers.Count, "reviewer")}**, ");
        sb.Append(CultureInfo.InvariantCulture, $"so {rule.Id} makes it a rule: `{inferred.Draft.Match}` becomes `{inferred.Draft.Replace}`, with a code fix.\n\n");
        sb.Append("Evidence:\n\n");
        foreach (StoredSuggestion item in evidence)
        {
            sb.Append(CultureInfo.InvariantCulture, $"- [#{item.PullRequest} `{item.Path}` {Lines(item.StartLine, item.EndLine)}]({item.CommentUrl}) by `{item.Reviewer}`\n");
        }

        sb.Append("\nThe first suggestion is the rule's example:\n\n");
        AppendExamples(sb, inferred);
        AppendRuleTable(sb, rule, inferred);
        sb.Append("---\nCreated by Sagaro Rules from review suggestions on merged pull requests.\n");
        return sb.ToString();
    }

    public static int StartLine(ReviewComment comment) => comment.StartLine ?? comment.Line ?? comment.OriginalStartLine ?? comment.OriginalLine ?? 1;

    public static int EndLine(ReviewComment comment) => comment.Line ?? comment.OriginalLine ?? StartLine(comment);

    private static void AppendExamples(StringBuilder sb, InferredRule inferred)
    {
        sb.Append("Before (flagged):\n\n");
        AppendCode(sb, inferred.Before);
        sb.Append("After (the fix):\n\n");
        AppendCode(sb, inferred.After);
    }

    private static void AppendRuleTable(StringBuilder sb, ProposedRule rule, InferredRule inferred)
    {
        sb.Append("| | |\n|---|---|\n");
        sb.Append(CultureInfo.InvariantCulture, $"| Rule file | `{rule.Path}` |\n");
        sb.Append(CultureInfo.InvariantCulture, $"| Match | `{inferred.Draft.Match}` |\n");
        sb.Append(CultureInfo.InvariantCulture, $"| Replace | `{inferred.Draft.Replace}` |\n");
        if (inferred.Draft.Usings.Count > 0)
        {
            sb.Append(CultureInfo.InvariantCulture, $"| Usings | {string.Join(", ", inferred.Draft.Usings.Select(u => $"`{u}`"))} |\n");
        }

        sb.Append(CultureInfo.InvariantCulture, $"| Severity | {inferred.Draft.Severity} |\n\n");
        foreach (string note in inferred.Notes)
        {
            sb.Append(CultureInfo.InvariantCulture, $"> {note}\n");
        }

        if (inferred.Notes.Count > 0)
        {
            sb.Append('\n');
        }

        if (!inferred.HadContext)
        {
            sb.Append("> I couldn't bind this code to types, so placeholders are untyped. Check the pattern before merging.\n\n");
        }

        sb.Append("Merging this PR turns the rule on for every project in the repo; the examples run as its tests.\n\n");
    }

    private static void AppendCode(StringBuilder sb, string code) => sb.Append("```csharp\n").Append(code.TrimEnd()).Append("\n```\n\n");

    private static string Lines(int start, int end) =>
        start == end ? $"line {start.ToString(CultureInfo.InvariantCulture)}" : $"lines {start.ToString(CultureInfo.InvariantCulture)}-{end.ToString(CultureInfo.InvariantCulture)}";

    private static string Joined(IEnumerable<string> code) => string.Join(", ", code.Select(c => $"`{c}`"));

    private static string Article(string severity) => severity.StartsWith('e') || severity.StartsWith('i') ? "an" : "a";

    private static string Times(int count) => count == 1 ? "once" : $"{count.ToString(CultureInfo.InvariantCulture)} times";

    private static string Plural(int count, string noun) => $"{count.ToString(CultureInfo.InvariantCulture)} {noun}{(count == 1 ? "" : "s")}";
}
