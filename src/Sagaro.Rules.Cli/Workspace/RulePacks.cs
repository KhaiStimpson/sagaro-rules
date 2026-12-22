using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Workspace;

/// <summary>
/// The rule packs (docs/packs.md) projects reference: from a loaded project's AdditionalFiles, as the build gets them, or
/// without loading anything from what <c>dotnet restore</c> wrote.
/// </summary>
internal static class RulePacks
{
    /// <summary>Where a pack keeps its rule files, inside the package.</summary>
    private const string RulesFolder = "sagaro/rules/";

    /// <summary>The pack rule files <paramref name="project"/> gets from the build (<c>SagaroLayer=pack</c> metadata), read from disk.</summary>
    public static IReadOnlyList<RuleFile> FilesFor(Project project)
    {
        AnalyzerOptions options = project.AnalyzerOptions;
        List<RuleFile> files = [];
        foreach (AdditionalText file in options.AdditionalFiles)
        {
            SagaroFileMetadata metadata = SagaroFileMetadata.Of(file, options.AnalyzerConfigOptionsProvider);
            if (metadata.Layer == RuleLayer.Pack && Read(file.Path, metadata.Pack, metadata.BaseDirectory) is { } rule)
            {
                files.Add(rule);
            }
        }

        return files;
    }

    /// <summary>
    /// The pack rule files of every restored project below <paramref name="folders"/>, by project folder (an empty list for a
    /// project without packs). Reads <c>obj/project.assets.json</c>, also where <c>UseArtifactsOutput</c> puts it.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<RuleFile>> FindRestored(IEnumerable<string> folders)
    {
        Dictionary<string, IReadOnlyList<RuleFile>> byProject = new(StringComparer.OrdinalIgnoreCase);
        foreach (string assets in folders.SelectMany(AssetsFiles))
        {
            if (ReadAssets(assets) is { } project)
            {
                byProject[project.Folder] = project.Files;
            }
        }

        return byProject;
    }

    /// <summary>One copy of each rule file: where projects use different versions of a pack, the newest version's.</summary>
    public static IReadOnlyList<RuleFile> Newest(IEnumerable<RuleFile> files) =>
        [.. files.DistinctBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .GroupBy(f => f.Pack, StringComparer.OrdinalIgnoreCase)
            .SelectMany(pack => pack.GroupBy(f => VersionOf(f.Path)).MaxBy(v => v.Key, VersionOrder)!)];

    /// <summary><c>pack Contoso.Rules 1.2.0: SR5001-x.yaml</c>, or for a pack being written (its project is in the repo) the file's repo-relative path.</summary>
    public static string Display(string root, string path, string? pack) =>
        VersionOf(path) is { } version ? $"pack {pack} {version}: {RulePaths.FileName(path)}" : RepoPath.Relative(root, path);

    /// <summary>True for a pack being written: its rule files are in <paramref name="project"/>'s own folder, not in the NuGet cache.</summary>
    public static bool IsWrittenBy(Project project, string ruleFile) =>
        Path.GetDirectoryName(project.FilePath) is { } folder && RulePaths.RelativeTo(folder, Path.GetFullPath(ruleFile)) is not null;

    /// <summary>The version folder of an installed pack: <c>.../contoso.rules/1.2.0/sagaro/rules/SR5001-x.yaml</c>; null for a file that isn't in one.</summary>
    private static string? VersionOf(string path)
    {
        string p = RulePaths.Normalize(path);
        int rules = p.LastIndexOf("/" + RulesFolder, StringComparison.OrdinalIgnoreCase);
        string? folder = rules > 0 ? RulePaths.FileName(p[..rules]) : null;
        return folder is { Length: > 0 } && char.IsAsciiDigit(folder[0]) && folder.Contains('.', StringComparison.Ordinal) ? folder : null;
    }

    /// <summary>Numeric parts by value, and a prerelease below its release; enough to pick the newest of two installed versions.</summary>
    private static readonly Comparer<string?> VersionOrder = Comparer<string?>.Create((a, b) =>
    {
        (Version Number, string Label) x = Split(a), y = Split(b);
        int number = x.Number.CompareTo(y.Number);
        return number != 0 ? number
            : x.Label.Length == 0 || y.Label.Length == 0 ? y.Label.Length.CompareTo(x.Label.Length)
            : string.CompareOrdinal(x.Label, y.Label);

        static (Version, string) Split(string? version)
        {
            string[] parts = (version ?? "").Split('-', 2);
            return (Version.TryParse(parts[0], out Version? number) ? number : new Version(), parts.Length > 1 ? parts[1] : "");
        }
    });

    private static IEnumerable<string> AssetsFiles(string folder)
    {
        string obj = Path.Combine(folder, "obj");
        if (!Directory.Exists(obj))
        {
            return [];
        }

        const string Name = "project.assets.json";
        return new[] { obj }.Concat(Directory.EnumerateDirectories(obj)).Select(d => Path.Combine(d, Name)).Where(File.Exists);
    }

    private static (string Folder, IReadOnlyList<RuleFile> Files)? ReadAssets(string path)
    {
        try
        {
            using JsonDocument json = JsonDocument.Parse(File.ReadAllBytes(path));
            JsonElement root = json.RootElement;
            string projectPath = root.GetProperty("project").GetProperty("restore").GetProperty("projectPath").GetString()!;
            List<string> packageFolders = [.. root.GetProperty("packageFolders").EnumerateObject().Select(f => f.Name)];
            List<RuleFile> files = [];
            foreach (JsonProperty library in root.GetProperty("libraries").EnumerateObject())
            {
                if (!library.Value.TryGetProperty("files", out JsonElement entries) || !IsBuildAssetUsed(root, library.Name))
                {
                    continue;
                }

                string pack = library.Name.Split('/')[0];
                string relative = library.Value.GetProperty("path").GetString()!;
                string? installed = packageFolders.Select(f => Path.Combine(f, relative)).FirstOrDefault(Directory.Exists);
                files.AddRange(entries.EnumerateArray()
                    .Select(e => e.GetString()!)
                    .Where(e => installed is not null && e.StartsWith(RulesFolder, StringComparison.OrdinalIgnoreCase) && RuleLoader.IsYaml(e))
                    .Select(e => Read(Path.GetFullPath(Path.Combine(installed!, e)), pack, baseDirectory: null))
                    .OfType<RuleFile>());
            }

            return (Path.GetDirectoryName(Path.GetFullPath(projectPath))!, files);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null; // being restored right now, or not a file NuGet wrote: as if the project weren't restored
        }
    }

    /// <summary>A pack only counts when its props file is imported (not under <c>ExcludeAssets="buildTransitive"</c>).</summary>
    private static bool IsBuildAssetUsed(JsonElement root, string library) =>
        root.GetProperty("targets").EnumerateObject().Any(target =>
            target.Value.TryGetProperty(library, out JsonElement assets)
            && assets.TryGetProperty("build", out JsonElement build)
            && build.EnumerateObject().Any(f => f.Name.EndsWith(".props", StringComparison.OrdinalIgnoreCase)));

    private static RuleFile? Read(string path, string? pack, string? baseDirectory)
    {
        try
        {
            return new RuleFile(path, File.ReadAllText(path), RuleLayer.Pack, baseDirectory, pack);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null; // removed from the cache since the load; the next restore brings it back
        }
    }
}
