namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>→ dismissSuggestion (← <see cref="DismissSuggestionResult"/>).</summary>
internal sealed class DismissSuggestionParams
{
    public string Id { get; set; } = "";

    public string? Reason { get; set; }
}
