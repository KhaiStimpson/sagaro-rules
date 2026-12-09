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
        if (CommandArguments(body) is not { } arguments)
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

        RuleCommandParseResult parsed = RuleCommandParser.Parse(body);
        if (parsed.Command is not { } command)
        {
            return new CommentCommand(CommentCommandKind.Invalid, null, null, suggestion, parsed.Error);
        }

        return new CommentCommand(suggestion is null ? CommentCommandKind.Ban : CommentCommandKind.Replace, command.Severity, command.Message, suggestion, null);
    }

    /// <summary>The text after the first <c>/rule</c> outside code fences, or null when there is none.</summary>
    private static string? CommandArguments(string body)
    {
        string? fence = null;
        foreach (string line in body.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            string trimmed = line.Trim();
            if (fence is null && (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal)))
            {
                fence = trimmed[..3];
                continue;
            }

            if (fence is not null)
            {
                if (trimmed.StartsWith(fence, StringComparison.Ordinal) && trimmed.All(c => c == fence[0]))
                {
                    fence = null;
                }

                continue;
            }

            if (trimmed.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
                && (trimmed.Length == Prefix.Length || char.IsWhiteSpace(trimmed[Prefix.Length])))
            {
                return trimmed[Prefix.Length..].Trim();
            }
        }

        return null;
    }
}
