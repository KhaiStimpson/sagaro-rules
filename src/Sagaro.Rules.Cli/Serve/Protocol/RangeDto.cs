namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>A range of positions.</summary>
internal sealed class RangeDto
{
    public PositionDto Start { get; set; } = new();

    public PositionDto End { get; set; } = new();
}
