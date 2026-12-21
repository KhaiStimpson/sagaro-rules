namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>→ discover.</summary>
internal sealed class DiscoverParams
{
    public bool? IncludeDismissed { get; set; }

    /// <summary>unusedWrapper | inconsistency | layerLeak | knownFootgun.</summary>
    public List<string>? Kinds { get; set; }
}

/// <summary>← discover.</summary>
internal sealed class DiscoverResult
{
    public List<SuggestionDto> Suggestions { get; set; } = [];
}

/// <summary>A rule the codebase already implies.</summary>
internal sealed class SuggestionDto
{
    public string Id { get; set; } = "";

    public string Kind { get; set; } = "";

    public string Title { get; set; } = "";

    public string Explanation { get; set; } = "";

    public int Count { get; set; }

    public List<EvidenceDto> Evidence { get; set; } = [];

    public RuleDraftDto Draft { get; set; } = new();

    public bool? Dismissed { get; set; }
}

/// <summary>A place in a file.</summary>
internal sealed class EvidenceDto
{
    public string Path { get; set; } = "";

    public RangeDto Range { get; set; } = new();

    public string? Text { get; set; }
}

/// <summary>→ dismissSuggestion (← <see cref="DismissSuggestionResult"/>).</summary>
internal sealed class DismissSuggestionParams
{
    public string Id { get; set; } = "";

    public string? Reason { get; set; }
}

/// <summary>← dismissSuggestion.</summary>
internal sealed class DismissSuggestionResult
{
    /// <summary>
    /// csproj files to touch when this dismissal created <c>.sagaro/dismissed.yaml</c>: until the projects re-evaluate, the
    /// analyzer doesn't see the new file. Empty when the file already existed.
    /// </summary>
    public List<string> ProjectsToReload { get; set; } = [];
}
