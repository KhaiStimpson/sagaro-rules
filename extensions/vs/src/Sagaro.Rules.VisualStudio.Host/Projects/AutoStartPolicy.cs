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

    public static bool ShouldStart(AutoStartMode mode, string? solutionDirectory, IDirectoryProbe probe) => mode switch
    {
        AutoStartMode.Always => true,
        AutoStartMode.OnDemand => false,
        _ => FindRulesFolderAbove(solutionDirectory, probe) is not null || HasRulesFolderBelow(solutionDirectory, probe, SearchDepth),
    };

    /// <summary>
    /// The nearest <c>.sagaro</c> folder at or above <paramref name="startDirectory"/> (the repo layer), stopping at the
    /// repo root (a folder with <c>.git</c>) so an unrelated folder higher up doesn't count.
    /// </summary>
    public static string? FindRulesFolderAbove(string? startDirectory, IDirectoryProbe probe)
    {
        string? directory = startDirectory;
        while (!string.IsNullOrEmpty(directory))
        {
            string candidate = Path.Combine(directory, RulesFolderName);
            if (probe.DirectoryExists(candidate))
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
