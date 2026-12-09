namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>sagaro/progress (server → client).</summary>
internal sealed class ProgressParams
{
    /// <summary>load | warmUp | preview | discover.</summary>
    public string Stage { get; set; } = "";

    public string Message { get; set; } = "";

    public int? Done { get; set; }

    public int? Total { get; set; }
}
