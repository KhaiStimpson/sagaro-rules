using System.Text;

namespace Sagaro.Rules.Core.Inference;

/// <summary>
/// Parses a reviewer's <c>/rule warn|error|info "message"</c> command from a review comment body. Tolerates extra
/// whitespace and curly quotes, and ignores lines inside code fences.
/// </summary>
public static class RuleCommandParser
{
    private const string Command = "/rule";

    public static RuleCommandParseResult Parse(string commentBody)
    {
        foreach (string line in SuggestionBlocks.LinesOutsideFences(commentBody))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith(Command, StringComparison.OrdinalIgnoreCase)
                && (trimmed.Length == Command.Length || char.IsWhiteSpace(trimmed[Command.Length])))
            {
                return ParseArguments(trimmed.Substring(Command.Length).Trim());
            }
        }

        return RuleCommandParseResult.None;
    }

    private static RuleCommandParseResult ParseArguments(string text)
    {
        int end = 0;
        while (end < text.Length && !char.IsWhiteSpace(text[end]) && !IsOpeningQuote(text[end]))
        {
            end++;
        }

        string word = text.Substring(0, end);
        if (word.Length == 0)
        {
            return RuleCommandParseResult.Failure(text, "Say how severe the rule is: /rule warn|error|info \"message\".");
        }

        string? severity = word.ToUpperInvariant() switch
        {
            "WARN" or "WARNING" => "warning",
            "ERROR" => "error",
            "INFO" => "info",
            _ => null,
        };
        if (severity is null)
        {
            return RuleCommandParseResult.Failure(text, $"'{word}' is not a severity; use warn, error or info.");
        }

        string rest = text.Substring(end).Trim();
        if (rest.Length == 0)
        {
            return RuleCommandParseResult.Failure(text, "Add the message in quotes: /rule " + word + " \"message\".");
        }

        string? message = IsOpeningQuote(rest[0]) ? Quoted(rest) : rest;
        if (message is null)
        {
            return RuleCommandParseResult.Failure(text, "The message has no closing quote.");
        }

        message = message.Trim();
        return message.Length == 0
            ? RuleCommandParseResult.Failure(text, "The message is empty.")
            : RuleCommandParseResult.Success(text, new RuleCommand(severity, message));
    }

    /// <summary>The text between the opening quote and its closing quote (straight or curly), with <c>\"</c> unescaped.</summary>
    private static string? Quoted(string text)
    {
        bool single = text[0] is '\'' or '‘' or '’';
        StringBuilder message = new();
        for (int i = 1; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\' && i + 1 < text.Length && (text[i + 1] is '"' or '\'' or '\\'))
            {
                message.Append(text[++i]);
            }
            else if (single ? c is '\'' or '‘' or '’' : c is '"' or '“' or '”')
            {
                return message.ToString();
            }
            else
            {
                message.Append(c);
            }
        }

        return null;
    }

    private static bool IsOpeningQuote(char c) => c is '"' or '\'' or '“' or '”' or '‘' or '’';
}
