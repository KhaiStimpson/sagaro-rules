namespace Sagaro.Rules.Core.Inference;

/// <summary>The command, a parse error, or neither when the comment has no <c>/rule</c> line.</summary>
public sealed class RuleCommandParseResult
{
    private RuleCommandParseResult(bool isCommand, RuleCommand? command, string? error)
    {
        IsCommand = isCommand;
        Command = command;
        Error = error;
    }

    /// <summary>The comment has a <c>/rule</c> line (valid or not).</summary>
    public bool IsCommand { get; }

    public RuleCommand? Command { get; }

    /// <summary>What's wrong with the <c>/rule</c> line, phrased so the bot can reply with it.</summary>
    public string? Error { get; }

    internal static RuleCommandParseResult None { get; } = new(false, null, null);

    internal static RuleCommandParseResult Success(RuleCommand command) => new(true, command, null);

    internal static RuleCommandParseResult Failure(string error) => new(true, null, error);
}
