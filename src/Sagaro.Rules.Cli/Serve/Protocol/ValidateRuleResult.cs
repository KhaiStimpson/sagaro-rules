namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>← validateRule.</summary>
internal sealed class ValidateRuleResult
{
    /// <summary>No errors (warnings allowed).</summary>
    public bool Valid { get; set; }

    public List<ProtocolError> Errors { get; set; } = [];

    public List<ProtocolError> Warnings { get; set; } = [];

    /// <summary>The rule file the draft becomes.</summary>
    public string Content { get; set; } = "";
}
