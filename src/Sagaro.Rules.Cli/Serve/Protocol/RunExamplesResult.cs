namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>← runExamples.</summary>
internal sealed class RunExamplesResult
{
    /// <summary>passed | failed | skipped.</summary>
    public string Status { get; set; } = "";

    public List<string> Reasons { get; set; } = [];

    public string Project { get; set; } = "";

    /// <summary>Problems in the draft itself.</summary>
    public List<ProtocolError> Errors { get; set; } = [];
}
