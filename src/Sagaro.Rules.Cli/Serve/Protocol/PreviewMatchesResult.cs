namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>← previewMatches.</summary>
internal sealed class PreviewMatchesResult
{
    public int TotalMatches { get; set; }

    public int FileCount { get; set; }

    public int ProjectCount { get; set; }

    /// <summary>True when Matches holds fewer than TotalMatches.</summary>
    public bool Truncated { get; set; }

    public int SolutionVersion { get; set; }

    public long ElapsedMs { get; set; }

    /// <summary>Why the pattern or rule can't run; empty when it ran.</summary>
    public List<ProtocolError> Errors { get; set; } = [];

    public List<PreviewMatch> Matches { get; set; } = [];
}
