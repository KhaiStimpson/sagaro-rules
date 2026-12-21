namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>A problem with a pattern, template or draft. Message is shown to users as-is.</summary>
internal sealed class ProtocolError
{
    public string Message { get; set; } = "";

    /// <summary>The draft field it is in (match, replace, message, scope.include, examples.bad, ...).</summary>
    public string? Field { get; set; }

    public TextSpanDto? Span { get; set; }
}

/// <summary>A range of positions.</summary>
internal sealed class RangeDto
{
    public PositionDto Start { get; set; } = new();

    public PositionDto End { get; set; } = new();
}

/// <summary>0-based line and character (UTF-16), LSP style.</summary>
internal sealed class PositionDto
{
    public int Line { get; set; }

    public int Character { get; set; }
}

/// <summary>The JSON-RPC error codes serve answers with.</summary>
internal static class ErrorCodes
{
    public const int InvalidRequest = -32600;

    public const int InvalidParams = -32602;

    /// <summary>A draft that isn't valid (<c>data.errors</c> holds ProtocolError[]).</summary>
    public const int InvalidDraft = -32001;

    /// <summary>A request made before <c>initialize</c>, or when the workspace failed to load.</summary>
    public const int WorkspaceNotLoaded = -32002;
}
