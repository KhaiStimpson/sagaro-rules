namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>0-based line and character (UTF-16), LSP style.</summary>
internal sealed class PositionDto
{
    public int Line { get; set; }

    public int Character { get; set; }
}
