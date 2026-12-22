namespace Sagaro.Rules.Core.Rules;

/// <summary>
/// Finds the folder whose <c>.sagaro/</c> applies to every project (the repo root), with the same rule the package's
/// <c>buildTransitive</c> targets use (docs/packaging.md): the nearest folder that has a <c>.sagaro</c> folder,
/// never above the folder that holds <c>.git</c>, at most <see cref="MaxLevels"/> levels up. The user store
/// (<c>~/.sagaro</c>, docs/store.md) has the same folder name but is never a root: outside a git repo, every folder in the
/// user's home would find it and write its baselines there.
/// </summary>
public static class SagaroRoot
{
    public const int MaxLevels = 16;

    public const string FolderName = ".sagaro";

    /// <summary><c>&lt;root&gt;/.sagaro/rules</c>: the rule files of a repo root, or of a project folder.</summary>
    public static string RulesFolder(string root) => Path.Combine(root, FolderName, "rules");

    /// <summary>The root for a solution or working folder: <paramref name="startDirectory"/> itself, then its ancestors.</summary>
    public static string? Find(string startDirectory) => Find(startDirectory, StoreFolders());

    /// <summary>As <see cref="Find(string)"/>, with the store folders to skip.</summary>
    public static string? Find(string startDirectory, IReadOnlyList<string> storeFolders)
    {
        DirectoryInfo? dir = new(startDirectory);
        for (int level = 0; dir is not null && level <= MaxLevels; level++, dir = dir.Parent)
        {
            if (HasSagaro(dir.FullName, storeFolders))
            {
                return dir.FullName;
            }

            if (HasGit(dir.FullName))
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// The root a project gets from the package: walk up from the project's parent folder (a project next to <c>.git</c>
    /// never looks above itself); if nothing is found, a project folder with its own <c>.sagaro</c> is its own root.
    /// </summary>
    public static string? ForProject(string projectDirectory) => ForProject(projectDirectory, StoreFolders());

    /// <summary>As <see cref="ForProject(string)"/>, with the store folders to skip.</summary>
    public static string? ForProject(string projectDirectory, IReadOnlyList<string> storeFolders)
    {
        DirectoryInfo project = new(projectDirectory);
        if (!HasGit(project.FullName))
        {
            DirectoryInfo? dir = project.Parent;
            for (int level = 0; dir is not null && level < MaxLevels; level++, dir = dir.Parent)
            {
                if (HasSagaro(dir.FullName, storeFolders))
                {
                    return dir.FullName;
                }

                if (HasGit(dir.FullName))
                {
                    break;
                }
            }
        }

        return HasSagaro(project.FullName, storeFolders) ? project.FullName : null;
    }

    /// <summary>
    /// The folders that are a user store: <c>~/.sagaro</c>, even when it is switched off or <c>SAGARO_HOME</c> points
    /// elsewhere, and <c>SAGARO_HOME</c>.
    /// </summary>
    public static IReadOnlyList<string> StoreFolders()
    {
        string user = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), FolderName);
        return Environment.GetEnvironmentVariable("SAGARO_HOME") is { Length: > 0 } home ? [user, home] : [user];
    }

    private static bool HasSagaro(string directory, IReadOnlyList<string> storeFolders)
    {
        string folder = Path.Combine(directory, FolderName);
        return Directory.Exists(folder) && !storeFolders.Any(s => string.Equals(Path.GetFullPath(s).TrimEnd('/', '\\'), folder, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A <c>.git</c> folder, or a <c>.git</c> file in a worktree or submodule.</summary>
    internal static bool HasGit(string directory)
    {
        string git = Path.Combine(directory, ".git");
        return Directory.Exists(git) || File.Exists(git);
    }
}
