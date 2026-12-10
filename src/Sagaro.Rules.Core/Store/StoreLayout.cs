using Sagaro.Rules.Core.Authoring;

namespace Sagaro.Rules.Core.Store;

/// <summary>Where everything lives in the user store (docs/store.md). Pure path arithmetic; nothing here touches the disk.</summary>
public sealed class StoreLayout
{
    /// <summary>The project folder name used for a project at the repo root.</summary>
    public const string RootProjectFolder = ".root";

    public StoreLayout(string home)
    {
        Home = Path.GetFullPath(home);
    }

    public string Home { get; }

    public string ConfigFile => Path.Combine(Home, "config.yaml");

    public string IndexFile => Path.Combine(Home, "repos.yaml");

    public string GlobalRules => Path.Combine(Home, "global", "rules");

    public string ReposFolder => Path.Combine(Home, "repos");

    public string MsBuildFolder => Path.Combine(Home, "msbuild");

    public string LinksFolder => Path.Combine(MsBuildFolder, "links");

    public string RepoFolder(string key) => Path.Combine(ReposFolder, key.Replace('/', Path.DirectorySeparatorChar));

    public string RepoConfigFile(string key) => Path.Combine(RepoFolder(key), "config.yaml");

    public string RepoRules(string key) => Path.Combine(RepoFolder(key), "rules");

    public string ProjectsFolder(string key) => Path.Combine(RepoFolder(key), "projects");

    /// <summary>The user project layer's folder for the project in <paramref name="projectFolder"/> (relative to the repo root, see <see cref="ProjectFolderKey"/>).</summary>
    public string ProjectRules(string key, string projectFolder) =>
        Path.Combine(ProjectsFolder(key), projectFolder.Replace('/', Path.DirectorySeparatorChar), "rules");

    public string BaselineFolder(string key) => Path.Combine(RepoFolder(key), "baseline");

    public string BaselineFile(string key, string ruleId) => Path.Combine(BaselineFolder(key), ruleId + ".json");

    public string DismissedFile(string key) => Path.Combine(RepoFolder(key), "dismissed.yaml");

    /// <summary>The rules folder of <paramref name="layer"/> (a store layer); <paramref name="projectFolder"/> for the user project layer.</summary>
    public string RulesFolder(RuleLayer layer, string? key, string? projectFolder) => layer switch
    {
        RuleLayer.Global => GlobalRules,
        RuleLayer.UserRepo => RepoRules(Required(key)),
        RuleLayer.UserProject => ProjectRules(Required(key), projectFolder ?? throw new ArgumentException("The user project layer needs a project.", nameof(projectFolder))),
        _ => throw new ArgumentException($"{layer} isn't a store layer.", nameof(layer)),
    };

    /// <summary>The link file MSBuild looks for (see <see cref="LinkName"/>).</summary>
    public string LinkFile(string repoRoot) => Path.Combine(LinksFolder, LinkName(repoRoot) + ".props");

    /// <summary>
    /// The folder of a project relative to the repo root, forward slashes (<c>src/Shop.Web</c>), or <see cref="RootProjectFolder"/>
    /// for a project at the root; null when the project isn't under the root.
    /// </summary>
    public static string? ProjectFolderKey(string repoRoot, string projectDirectory)
    {
        string root = Normalize(repoRoot);
        string project = Normalize(projectDirectory);
        if (string.Equals(root, project, StringComparison.OrdinalIgnoreCase))
        {
            return RootProjectFolder;
        }

        return project.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase) ? project.Substring(root.Length + 1) : null;
    }

    /// <summary>
    /// A clone path as a file name, the way the MSBuild wiring computes it: drive colons dropped, slashes and backslashes
    /// as <c>-</c> (<c>C:\src\shop</c> → <c>C-src-shop</c>, <c>/home/me/shop</c> → <c>-home-me-shop</c>).
    /// </summary>
    public static string LinkName(string repoRoot) =>
        Path.GetFullPath(repoRoot).TrimEnd('\\', '/').Replace(":", "").Replace('\\', '-').Replace('/', '-');

    private static string Normalize(string path) => Path.GetFullPath(path).Replace('\\', '/').TrimEnd('/');

    private static string Required(string? key) => key ?? throw new ArgumentException("This layer needs a repo key.", nameof(key));
}
