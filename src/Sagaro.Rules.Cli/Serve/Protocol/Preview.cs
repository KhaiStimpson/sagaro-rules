namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>→ previewMatches: a pattern, or a whole rule draft (then scope applies), run over the solution.</summary>
internal sealed class PreviewMatchesParams
{
    public string? Pattern { get; set; }

    public RuleDraftDto? Rule { get; set; }

    /// <summary>With Pattern: the replacement template.</summary>
    public string? Replace { get; set; }

    /// <summary>Matches returned (the counts are always complete); default 500.</summary>
    public int? MaxResults { get; set; }

    /// <summary>Project (assembly) names or csproj paths to limit the preview to.</summary>
    public List<string>? Projects { get; set; }

    /// <summary>Preview as a project rule of this csproj (scope globs are then relative to its folder).</summary>
    public string? ProjectPath { get; set; }
}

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

/// <summary>One match.</summary>
internal sealed class PreviewMatch
{
    public string Path { get; set; } = "";

    /// <summary>The project's assembly name.</summary>
    public string Project { get; set; } = "";

    public RangeDto Range { get; set; } = new();

    /// <summary>The matched code.</summary>
    public string Text { get; set; } = "";

    /// <summary>The whole first line, for context.</summary>
    public string LineText { get; set; } = "";

    /// <summary>The code that replaces it, for a replace rule.</summary>
    public string? Replacement { get; set; }

    /// <summary>Placeholder name → bound code.</summary>
    public Dictionary<string, string>? Bindings { get; set; }
}
