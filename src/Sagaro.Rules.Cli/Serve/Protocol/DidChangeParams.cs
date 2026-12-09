namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>sagaro/didChange (client → server): an unsaved buffer's text, or null when it is closed or saved.</summary>
internal sealed class DidChangeParams
{
    public string Path { get; set; } = "";

    public string? Text { get; set; }
}
