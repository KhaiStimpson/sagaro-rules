namespace Sagaro.Rules.Core.Rules;

/// <summary>
/// Finds the folder whose <c>.sagaro/</c> applies to every project (the repo root), with the same rule the package's
/// <c>buildTransitive</c> targets use (docs/packaging.md): the nearest folder that has a <c>.sagaro</c> folder,
/// never above the folder that holds <c>.git</c>, at most <see cref="MaxLevels"/> levels up.
/// </summary>
public static class SagaroRoot
{
    public const int MaxLevels = 16;

    public const string FolderName = ".sagaro";

    /// <summary><c>&lt;root&gt;/.sagaro/rules</c>: the rule files of a repo root, or of a project folder.</summary>
    public static string RulesFolder(string root) => Path.Combine(root, FolderName, "rules");

    /// <summary>The root for a solution or working folder: <paramref name="startDirectory"/> itself, then its ancestors.</summary>
    public static string? Find(string startDirectory)
    {
        DirectoryInfo? dir = new(startDirectory);
        for (int level = 0; dir is not null && level <= MaxLevels; level++, dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, FolderName)))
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
    public static string? ForProject(string projectDirectory)
    {
        DirectoryInfo project = new(projectDirectory);
        if (!HasGit(project.FullName))
        {
            DirectoryInfo? dir = project.Parent;
            for (int level = 0; dir is not null && level < MaxLevels; level++, dir = dir.Parent)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, FolderName)))
                {
                    return dir.FullName;
                }

                if (HasGit(dir.FullName))
                {
                    break;
                }
            }
        }

        return Directory.Exists(Path.Combine(project.FullName, FolderName)) ? project.FullName : null;
    }

    /// <summary>A <c>.git</c> folder, or a <c>.git</c> file in a worktree or submodule.</summary>
    internal static bool HasGit(string directory)
    {
        string git = Path.Combine(directory, ".git");
        return Directory.Exists(git) || File.Exists(git);
    }
}
