using System.Text;
using Sagaro.Rules.Cli.LocalBuild;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Core.Store;

namespace Sagaro.Rules.Cli.Store;

/// <summary>
/// The user store on disk (<c>~/.sagaro</c>, docs/store.md): reads its rule files with their layers, its settings,
/// and keeps <c>repos.yaml</c> and the MSBuild link files up to date. Every command gets one from
/// <see cref="CliEnvironment.Store"/>, or null when the store is switched off.
/// </summary>
internal sealed class UserStore
{
    /// <summary>"The store is ...": the ways to switch it off, for commands that need it.</summary>
    public const string SwitchedOff = "switched off (--no-store, SAGARO_NO_STORE or store.enabled: false)";

    /// <summary>What <c>--store</c> says when the store is off.</summary>
    public const string OptionNeedsStore = "--store needs the user rule store, and it is " + SwitchedOff + ".";

    public UserStore(string home)
    {
        Layout = new StoreLayout(home);
    }

    public StoreLayout Layout { get; }

    public string Home => Layout.Home;

    /// <summary><c>SAGARO_HOME</c>, else <c>~/.sagaro</c>.</summary>
    public static string DefaultHome() =>
        Environment.GetEnvironmentVariable("SAGARO_HOME") is { Length: > 0 } home
            ? home
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".sagaro");

    /// <summary><c>config.yaml</c> (defaults when it doesn't exist).</summary>
    public StoreSettings UserSettings => StoreSettings.Parse(ReadOrNull(Layout.ConfigFile));

    /// <summary>The settings for a repo: <c>config.yaml</c> with <c>repos/&lt;key&gt;/config.yaml</c> on top.</summary>
    public StoreSettings SettingsFor(string? key) =>
        key is null ? UserSettings : StoreSettings.Merge(UserSettings, StoreSettings.Parse(ReadOrNull(Layout.RepoConfigFile(key))));

    /// <summary>A store file as people read it: <c>user store: repos/.../x.yaml</c>.</summary>
    public string Display(string path) => "user store: " + Path.GetRelativePath(Home, path).Replace('\\', '/');

    public RepoIndex ReadIndex() => RepoIndex.Parse(ReadOrNull(Layout.IndexFile));

    /// <summary>
    /// The store's rule files that apply in <paramref name="repo"/>: global and user repo (scoped to the repo root), and
    /// the user project layer of the project in <paramref name="projectDirectory"/> (when given).
    /// </summary>
    public IReadOnlyList<RuleFile> RuleFilesFor(RepoIdentity repo, string? projectDirectory)
    {
        List<RuleFile> files = [.. Read(Layout.GlobalRules, RuleLayer.Global, repo.Root), .. Read(Layout.RepoRules(repo.Key), RuleLayer.UserRepo, repo.Root)];
        if (projectDirectory is not null && StoreLayout.ProjectFolderKey(repo.Root, projectDirectory) is { } folder)
        {
            files.AddRange(Read(Layout.ProjectRules(repo.Key, folder), RuleLayer.UserProject, projectDirectory));
        }

        return files;
    }

    /// <summary>Every store rule file for <paramref name="repo"/>, with every user project folder (not just loaded projects).</summary>
    public IReadOnlyList<(RuleFile File, string? ProjectFolder)> AllRuleFilesFor(RepoIdentity repo)
    {
        List<(RuleFile, string?)> files = [.. RuleFilesFor(repo, null).Select(f => (f, (string?)null))];
        foreach (string folder in UserProjectFolders(repo.Key))
        {
            string projectDirectory = folder == StoreLayout.RootProjectFolder ? repo.Root : Path.Combine(repo.Root, folder.Replace('/', Path.DirectorySeparatorChar));
            files.AddRange(Read(Layout.ProjectRules(repo.Key, folder), RuleLayer.UserProject, projectDirectory).Select(f => (f, (string?)folder)));
        }

        return files;
    }

    /// <summary>The project folders (relative to the repo root) that have a user project layer.</summary>
    public IReadOnlyList<string> UserProjectFolders(string key)
    {
        string projects = Layout.ProjectsFolder(key);
        if (!Directory.Exists(projects))
        {
            return [];
        }

        return [.. Directory.EnumerateDirectories(projects, "rules", SearchOption.AllDirectories)
            .Select(d => Path.GetRelativePath(projects, Path.GetDirectoryName(d)!).Replace('\\', '/'))
            .Where(f => f != "." && !f.Split('/').Contains("rules"))
            .Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Every rule id anywhere in the store (a new global id must be unique across it).</summary>
    public IReadOnlyList<string> AllStoreIds()
    {
        if (!Directory.Exists(Home))
        {
            return [];
        }

        List<string> folders = [Layout.GlobalRules, Layout.ReposFolder];
        return [.. folders.Where(Directory.Exists)
            .SelectMany(f => Directory.EnumerateFiles(f, "*.y*ml", SearchOption.AllDirectories))
            .Where(f => RuleLoader.IsYaml(f) && Path.GetFileName(Path.GetDirectoryName(f)) == "rules")
            .Select(f => RuleParser.Parse(f, SafeRead(f) ?? "").Rule?.Id ?? Path.GetFileName(f))];
    }

    /// <summary>True when the store has anything for this repo: rules at its layers, a baseline or dismissals.</summary>
    public bool HasEntries(string key)
    {
        string folder = Layout.RepoFolder(key);
        return Directory.Exists(folder)
            && Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any(f => RuleLoader.IsYaml(f) || f.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Records the clone in <c>repos.yaml</c> and writes (or removes) its MSBuild link: the link exists only while the
    /// store has entries for the repo, so a build elsewhere never acts on it. Cheap and idempotent; every command that
    /// touches the store calls it. Does nothing while the repo's key isn't known (git didn't answer): the fallback key
    /// has no entries, and acting on it would delete the clone's link.
    /// </summary>
    public void Remember(RepoIdentity repo)
    {
        if (!repo.KeyKnown)
        {
            return;
        }

        bool hasEntries = HasEntries(repo.Key);
        if (hasEntries || File.Exists(Layout.IndexFile))
        {
            RepoIndex index = ReadIndex();
            if (index.Record(repo.Key, repo.Root) || !File.Exists(Layout.IndexFile))
            {
                Write(Layout.IndexFile, index.Render());
            }
        }

        string link = Layout.LinkFile(repo.Root);
        if (hasEntries && repo.IsGitRepo)
        {
            string text = LinkProps(repo);
            if (SafeRead(link) != text)
            {
                Write(link, text);
            }
        }
        else if (File.Exists(link))
        {
            File.Delete(link);
        }
    }

    /// <summary>
    /// The link file's text: which key this clone has (MSBuild can't run git, so this is how a build finds it). Every
    /// build of the clone reads it, so no path or key goes into its comment (a <c>--</c> there is invalid XML) and every
    /// value is escaped. The build reads the key with a pattern (Sagaro.Rules.Store.targets), so keep it on one line.
    /// </summary>
    public static string LinkProps(RepoIdentity repo) => new StringBuilder()
        .Append("<Project>\n")
        .Append("  <!-- Written by sagaro-rules (docs/store.md): this clone's key in the user store. -->\n")
        .Append("  <PropertyGroup>\n")
        .Append("    <SagaroStoreRepoKey>").Append(MsBuildText.Escape(repo.Key)).Append("</SagaroStoreRepoKey>\n")
        .Append("  </PropertyGroup>\n")
        .Append("</Project>\n")
        .ToString();

    /// <summary>Writes a file, creating its folder (store files are small; a failed write throws).</summary>
    public static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    public static string? ReadOrNull(string path) => File.Exists(path) ? SafeRead(path) : null;

    private static IEnumerable<RuleFile> Read(string folder, RuleLayer layer, string baseDirectory)
    {
        if (!Directory.Exists(folder))
        {
            yield break;
        }

        foreach (string file in Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories).Where(RuleLoader.IsYaml).Order(StringComparer.OrdinalIgnoreCase))
        {
            if (SafeRead(file) is { } text)
            {
                yield return new RuleFile(file, text, layer, baseDirectory);
            }
        }
    }

    private static string? SafeRead(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (IOException)
        {
            return null; // being written right now; the next read sees it
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
