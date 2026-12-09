namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>Shared code inference had to choose for.</summary>
internal sealed class AmbiguityDto
{
    public string Message { get; set; } = "";

    public List<AmbiguityOption> Options { get; set; } = [];
}
