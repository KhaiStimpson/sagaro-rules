namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>One changed file.</summary>
internal sealed class FileChange
{
    public string Path { get; set; } = "";

    /// <summary>created | changed | deleted (LSP's 1 | 2 | 3 are accepted too).</summary>
    public string Type { get; set; } = "changed";
}
