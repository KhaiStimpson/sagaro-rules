namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>A placeholder and the code it stands for, with where it is in before and after.</summary>
internal sealed class InferredPlaceholder
{
    public string Name { get; set; } = "";

    public string? Type { get; set; }

    public string Text { get; set; } = "";

    public List<TextSpanDto> Before { get; set; } = [];

    public List<TextSpanDto> After { get; set; } = [];
}
