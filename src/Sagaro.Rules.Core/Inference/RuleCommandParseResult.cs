namespace Sagaro.Rules.Core.Inference;

/// <summary>The command, a parse error, or neither when the comment has no <c>/rule</c> line.</summary>
public sealed class RuleCommandParseResult
{
    private RuleCommandParseResult(string? arguments, RuleCommand? command, string? error)
    {
        Arguments = arguments;
        Command = command;
        Error = error;
    }

    /// <summary>The comment has a <c>/rule</c> line (valid or not).</summary>
    public bool IsCommand => Arguments is not null;

    /// <summary>The text after <c>/rule</c>; null when the comment has no such line.</summary>
    public string? Arguments { get; }

    public RuleCommand? Command { get; }

    /// <summary>What's wrong with the <c>/rule</c> line, phrased so the bot can reply with it.</summary>
    public string? Error { get; }

    internal static RuleCommandParseResult None { get; } = new(null, null, null);

    internal static RuleCommandParseResult Success(string arguments, RuleCommand command) => new(arguments, command, null);

    internal static RuleCommandParseResult Failure(string arguments, string error) => new(arguments, null, error);
}
