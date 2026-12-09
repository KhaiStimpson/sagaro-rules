namespace Sagaro.Rules.Core.Discovery;

/// <summary>The numbers and places behind a suggestion: "the evidence one click away".</summary>
public sealed class SuggestionEvidence(int count, int total, string summary, IReadOnlyList<SuggestionLocation> locations)
{
    /// <summary>How many places the suggested rule would flag (or, for nullability, how many attributes are missing).</summary>
    public int Count { get; } = count;

    /// <summary>What <see cref="Count"/> is out of, e.g. every use of either form for an inconsistency.</summary>
    public int Total { get; } = total;

    /// <summary>One line, e.g. <c>88% of 16 uses are string.Empty</c>.</summary>
    public string Summary { get; } = summary;

    /// <summary>The places, in file then line order; capped by <see cref="DiscoveryOptions.MaxEvidenceLocations"/>.</summary>
    public IReadOnlyList<SuggestionLocation> Locations { get; } = locations;

    public int FileCount => Locations.Select(l => l.FilePath).Distinct(StringComparer.OrdinalIgnoreCase).Count();
}
