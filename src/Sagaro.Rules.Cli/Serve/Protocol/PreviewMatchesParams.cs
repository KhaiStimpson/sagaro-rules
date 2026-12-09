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
