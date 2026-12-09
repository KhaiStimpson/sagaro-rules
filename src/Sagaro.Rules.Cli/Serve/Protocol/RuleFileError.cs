namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>A problem in a rule file.</summary>
internal sealed class RuleFileError
{
    public string Path { get; set; } = "";

    public string Message { get; set; } = "";

    /// <summary>1-based.</summary>
    public int? Line { get; set; }

    /// <summary>error | warning.</summary>
    public string? Severity { get; set; }
}
