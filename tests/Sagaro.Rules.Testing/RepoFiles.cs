namespace Sagaro.Rules.Testing;

/// <summary>Reads real files from this repository (e.g. the samples), so tests can pin behaviour on them.</summary>
public static class RepoFiles
{
    /// <summary>The text of <paramref name="relativePath"/> (forward slashes), found by walking up to <c>SagaroRules.sln</c>.</summary>
    public static string Read(string relativePath)
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SagaroRules.sln")))
            {
                return File.ReadAllText(Path.Combine(dir.FullName, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            }
        }

        throw new FileNotFoundException("Could not find the repository root (SagaroRules.sln)", relativePath);
    }
}
