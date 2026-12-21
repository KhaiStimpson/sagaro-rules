namespace Sagaro.Rules.Cli.Workspace;

/// <summary>The solution or project to load, or why there isn't one.</summary>
internal sealed record TargetResolution(string? Path, string? Error)
{
    public static TargetResolution Found(string path) => new(path, null);

    public static TargetResolution Failure(string error) => new(null, error);
}
