using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.PrBot.Flows;

/// <summary>
/// What a review comment asks for. <see cref="Severity"/> and <see cref="Message"/> are set for <see cref="CommentCommandKind.Ban"/>
/// and, when the reviewer gave them, for <see cref="CommentCommandKind.Replace"/>; <see cref="Suggestion"/> is the first
/// <c>```suggestion</c> block.
/// </summary>
public sealed record CommentCommand(CommentCommandKind Kind, string? Severity, string? Message, string? Suggestion, string? Error)
{
    private const string Prefix = "/rule";

    public static CommentCommand Parse(string body)
    {
        IReadOnlyList<string> suggestions = SuggestionBlocks.Extract(body);
        string? suggestion = suggestions.Count > 0 ? suggestions[0] : null;
        RuleCommandParseResult parsed = RuleCommandParser.Parse(body);
        if (parsed.Arguments is not { } arguments)
        {
            return new CommentCommand(CommentCommandKind.None, null, null, suggestion, null);
        }

        string word = arguments.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        if (string.Equals(word, "replace", StringComparison.OrdinalIgnoreCase))
        {
            string rest = arguments[word.Length..].Trim();
            string? message = rest.Length == 0 ? null : RuleCommandParser.Parse($"{Prefix} warn {rest}").Command?.Message;
            return suggestion is null
                ? new CommentCommand(CommentCommandKind.ReplaceWithoutSuggestion, null, null, null, null)
                : new CommentCommand(CommentCommandKind.Replace, null, message, suggestion, null);
        }

        if (parsed.Command is not { } command)
        {
            return new CommentCommand(CommentCommandKind.Invalid, null, null, suggestion, parsed.Error);
        }

        return new CommentCommand(suggestion is null ? CommentCommandKind.Ban : CommentCommandKind.Replace, command.Severity, command.Message, suggestion, null);
    }
}

public enum CommentCommandKind
{
    /// <summary>No <c>/rule</c> line: the bot stays quiet (suggestions are mined after merge).</summary>
    None,

    /// <summary><c>/rule warn|error|info "message"</c> without a suggestion block: ban the code under the comment.</summary>
    Ban,

    /// <summary><c>/rule replace</c> (or a severity command) with a suggestion block: a replace rule.</summary>
    Replace,

    /// <summary><c>/rule replace</c> but no suggestion block to take the replacement from.</summary>
    ReplaceWithoutSuggestion,

    /// <summary>A <c>/rule</c> line the bot doesn't understand.</summary>
    Invalid,
}
