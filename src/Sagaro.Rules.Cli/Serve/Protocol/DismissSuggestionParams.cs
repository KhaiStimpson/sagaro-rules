namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>→ dismissSuggestion (← null).</summary>
internal sealed class DismissSuggestionParams
{
    public string Id { get; set; } = "";

    public string? Reason { get; set; }
}
