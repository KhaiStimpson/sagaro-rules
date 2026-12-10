namespace Sagaro.Rules.Cli.Serve.Protocol;

/// <summary>← dismissSuggestion.</summary>
internal sealed class DismissSuggestionResult
{
    /// <summary>
    /// csproj files to touch when this dismissal created <c>.sagaro/dismissed.yaml</c>: until the projects re-evaluate, the
    /// analyzer doesn't see the new file. Empty when the file already existed.
    /// </summary>
    public List<string> ProjectsToReload { get; set; } = [];
}
