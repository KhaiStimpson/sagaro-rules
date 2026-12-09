namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>A problem with a pattern, template or draft. Message is shown to users as-is.</summary>
internal sealed class ProtocolError
{
    public string Message { get; set; } = "";

    /// <summary>The draft field it is in (match, replace, message, scope.include, examples.bad, ...).</summary>
    public string? Field { get; set; }

    public TextSpanDto? Span { get; set; }
}
