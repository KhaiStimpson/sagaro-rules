namespace Sagaro.Rules.Testing;

/// <summary>Reads real files from this repository (e.g. the samples, the schema), so tests can pin behaviour on them.</summary>
public static class RepoFiles
{
    /// <summary>The repository root: the nearest folder above the test binaries that holds <c>SagaroRules.sln</c>.</summary>
    public static string Root { get; } = FindRoot();

    /// <summary>The full path of <paramref name="relativePath"/> (forward slashes).</summary>
    public static string PathOf(string relativePath) => Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>The text of <paramref name="relativePath"/> (forward slashes).</summary>
    public static string Read(string relativePath) => File.ReadAllText(PathOf(relativePath));

    private static string FindRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SagaroRules.sln")))
            {
                return dir.FullName;
            }
        }

        throw new FileNotFoundException("Could not find the repository root (SagaroRules.sln)", AppContext.BaseDirectory);
    }
}
