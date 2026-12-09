namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>A position in a document.</summary>
internal sealed class InferenceContextDto
{
    public string Path { get; set; } = "";

    public PositionDto Position { get; set; } = new();
}
