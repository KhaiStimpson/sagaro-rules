namespace Sagaro.Rules.Cli;

/// <summary>Paths as the CLI shows them: relative to the repo root with forward slashes, when under it.</summary>
internal static class RepoPath
{
    public static string Relative(string root, string path)
    {
        string relative = Path.GetRelativePath(root, path);
        return (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? path : relative).Replace('\\', '/');
    }
}
