namespace Sagaro.Rules.Cli.Workspace;

/// <summary>The solution or project to load, or why there isn't one.</summary>
internal sealed class TargetResolution
{
    private TargetResolution(string? path, string? error)
    {
        Path = path;
        Error = error;
    }

    public string? Path { get; }

    public string? Error { get; }

    public static TargetResolution Found(string path) => new(path, null);

    public static TargetResolution Failure(string error) => new(null, error);
}
