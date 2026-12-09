namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>A place in a file.</summary>
internal sealed class EvidenceDto
{
    public string Path { get; set; } = "";

    public RangeDto Range { get; set; } = new();

    public string? Text { get; set; }
}
