namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>← generalizeSelection: the ban rule for the selected code, plus a replace-with-wrapper rule when a wrapper exists.</summary>
internal sealed class GeneralizeSelectionResult
{
    /// <summary>The first alternative (the ban rule); null when the selection isn't code a rule can match.</summary>
    public RuleDraftDto? Draft { get; set; }

    /// <summary>How the selected API reads, e.g. <c>string.IsNullOrWhiteSpace(...)</c>.</summary>
    public string Display { get; set; } = "";

    public List<DraftOption> Alternatives { get; set; } = [];

    public List<ProtocolError> Errors { get; set; } = [];
}
