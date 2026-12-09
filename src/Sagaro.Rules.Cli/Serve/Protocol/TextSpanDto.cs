namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>A 0-based [Start, Start + Length) range inside a text the client sent.</summary>
internal sealed class TextSpanDto
{
    public int Start { get; set; }

    public int Length { get; set; }
}
