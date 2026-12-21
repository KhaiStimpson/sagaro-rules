namespace Sagaro.Rules.Core.Inference;

/// <summary>A reviewer's <c>/rule warn "message"</c> command.</summary>
public sealed class RuleCommand(string severity, string message)
{
    /// <summary><c>error</c>, <c>warning</c> or <c>info</c>, as written in a rule file.</summary>
    public string Severity { get; } = severity;

    public string Message { get; } = message;
}
