namespace Sagaro.Rules.Core.Authoring;

/// <summary>A rule that hasn't been given an id or written to disk yet.</summary>
public sealed class RuleDraft
{
    public string Title { get; set; } = "";

    public string? Message { get; set; }

    public string Severity { get; set; } = "warning";

    public string Match { get; set; } = "";

    public string? Replace { get; set; }

    public IList<string> Usings { get; } = new List<string>();

    /// <summary>Where the draft came from (written as a comment), e.g. <c>Code.cs: string.IsNullOrWhiteSpace(a)</c>.</summary>
    public string? CreatedFrom { get; set; }
}
