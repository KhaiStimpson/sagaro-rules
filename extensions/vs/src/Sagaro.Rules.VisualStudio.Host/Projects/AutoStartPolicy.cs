namespace Sagaro.Rules.VisualStudio.Host.Projects;

/// <summary>When the server starts by itself (Tools > Options > Sagaro Rules > Start the server).</summary>
public enum AutoStartMode
{
    /// <summary>When the opened solution uses a <c>.sagaro</c> folder (the default).</summary>
    WhenRulesFolderExists,

    /// <summary>Whenever a solution opens.</summary>
    Always,

    /// <summary>Only when a Sagaro Rules command or tool window needs it.</summary>
    OnDemand,
}

/// <summary>What to do when a solution has finished loading.</summary>
public enum SolutionStartAction
{
    /// <summary>Nothing is open (no solution file or folder).</summary>
    NoWorkspace,

    /// <summary>The server already runs for this workspace (the load event and the package's own check both fired).</summary>
    AlreadyRunning,

    /// <summary>The option says not to start for this solution; commands still start it.</summary>
    SkippedByPolicy,

    /// <summary>Start the server.</summary>
    Start,
}

/// <summary>Directory queries <see cref="AutoStartPolicy"/> makes (real disk, or a fake in tests).</summary>
public interface IDirectoryProbe
{
    bool DirectoryExists(string path);

    bool PathExists(string path);

    IEnumerable<string> GetDirectories(string path);
}

/// <summary>The real file system.</summary>
public sealed class DiskDirectoryProbe : IDirectoryProbe
{
    public bool DirectoryExists(string path) => Directory.Exists(path);

    public bool PathExists(string path) => Directory.Exists(path) || File.Exists(path);

    public IEnumerable<string> GetDirectories(string path)
    {
        try
        {
            return Directory.GetDirectories(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}

/// <summary>
/// Decides whether opening a solution starts the server. Loading a solution costs real memory (eShop: ~700 MB), so by
/// default only solutions that already use Sagaro Rules pay it; any command or the tool window starts it on demand.
/// </summary>
public static class AutoStartPolicy
{
    public const string RulesFolderName = ".sagaro";

    /// <summary>How deep below the solution folder project-layer <c>.sagaro</c> folders are looked for.</summary>
    public const int SearchDepth = 3;

    private static readonly HashSet<string> SkippedFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", "node_modules", ".git", ".vs", "packages", "artifacts",
    };

    /// <summary>
    /// The decision for a solution that has finished loading: <paramref name="workspace"/> is the .sln/.slnx (or the
    /// folder in Open Folder mode); <paramref name="runningWorkspace"/> is what the server runs for now, if anything.
    /// </summary>
    public static SolutionStartAction Decide(string? workspace, string? runningWorkspace, AutoStartMode mode, IDirectoryProbe probe)
    {
        if (string.IsNullOrEmpty(workspace))
        {
            return SolutionStartAction.NoWorkspace;
        }

        if (runningWorkspace is not null && string.Equals(runningWorkspace, workspace, StringComparison.OrdinalIgnoreCase))
        {
            return SolutionStartAction.AlreadyRunning;
        }

        return ShouldStart(mode, WorkspaceFolder.Of(workspace, probe), probe) ? SolutionStartAction.Start : SolutionStartAction.SkippedByPolicy;
    }

    public static bool ShouldStart(AutoStartMode mode, string? solutionDirectory, IDirectoryProbe probe) => mode switch
    {
        AutoStartMode.Always => true,
        AutoStartMode.OnDemand => false,
        _ => FindRulesFolderAbove(solutionDirectory, probe) is not null || HasRulesFolderBelow(solutionDirectory, probe, SearchDepth),
    };

    /// <summary>
    /// The nearest <c>.sagaro</c> folder at or above <paramref name="startDirectory"/> (the repo layer), stopping at the
    /// repo root (a folder with <c>.git</c>) so an unrelated folder higher up doesn't count. The user store
    /// (<c>~/.sagaro</c>) is never a repo's, as in Core's <c>SagaroRoot</c>.
    /// </summary>
    public static string? FindRulesFolderAbove(string? startDirectory, IDirectoryProbe probe)
    {
        string? directory = startDirectory;
        while (!string.IsNullOrEmpty(directory))
        {
            string candidate = Path.Combine(directory, RulesFolderName);
            if (probe.DirectoryExists(candidate) && !IsUserStore(candidate))
            {
                return candidate;
            }

            if (probe.PathExists(Path.Combine(directory, ".git")))
            {
                return null;
            }

            directory = Path.GetDirectoryName(directory);
        }

        return null;
    }

    private static bool IsUserStore(string folder) =>
        IsSame(folder, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), RulesFolderName))
        || (Environment.GetEnvironmentVariable("SAGARO_HOME") is { Length: > 0 } home && IsSame(folder, home));

    private static bool IsSame(string left, string right) =>
        string.Equals(Path.GetFullPath(left).TrimEnd('\\', '/'), Path.GetFullPath(right).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>A project-layer <c>.sagaro</c> folder within <paramref name="depth"/> levels below the solution folder.</summary>
    public static bool HasRulesFolderBelow(string? directory, IDirectoryProbe probe, int depth)
    {
        if (string.IsNullOrEmpty(directory) || depth <= 0)
        {
            return false;
        }

        foreach (string child in probe.GetDirectories(directory!))
        {
            string name = Path.GetFileName(child);
            if (string.Equals(name, RulesFolderName, StringComparison.OrdinalIgnoreCase))
            {
                if (IsUserStore(child))
                {
                    continue;
                }

                return true;
            }

            if (!SkippedFolders.Contains(name) && HasRulesFolderBelow(child, probe, depth - 1))
            {
                return true;
            }
        }

        return false;
    }
}
