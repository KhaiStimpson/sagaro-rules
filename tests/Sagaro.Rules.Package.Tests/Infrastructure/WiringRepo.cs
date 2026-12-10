using System.Text.Json;

namespace Sagaro.Rules.Package.Tests.Infrastructure;

/// <summary>What MSBuild evaluation of a project says about Sagaro's wiring. Paths are relative to the scenario folder, with '/'.</summary>
internal sealed record WiringEvaluation(string Root, IReadOnlyList<string> AdditionalFiles, IReadOnlyList<string> None, IReadOnlyList<string> CompilerVisibleProperties)
{
    /// <summary>Each AdditionalFiles path with its SagaroLayer metadata ("" when it has none).</summary>
    public IReadOnlyDictionary<string, string> Layers { get; init; } = new Dictionary<string, string>();

    /// <summary>Sagaro's Analyzer items (paths as MSBuild gave them); the SDK's own analyzers are left out.</summary>
    public IReadOnlyList<string> Analyzers { get; init; } = [];

    /// <summary>Each AdditionalFiles path with its SagaroBaseDirectory metadata, relative to the scenario folder.</summary>
    public IReadOnlyDictionary<string, string> BaseDirectories { get; init; } = new Dictionary<string, string>();
}

/// <summary>
/// A throwaway folder tree that imports the package's buildTransitive .props/.targets the way NuGet does
/// (props early via Directory.Build.props, targets late via Directory.Build.targets), then evaluates a project in it.
/// The scenario folder itself holds .git unless told otherwise, so nothing above it can leak in.
/// </summary>
internal sealed class WiringRepo : IDisposable
{
    private readonly TempDirectory _directory = TempDirectory.Create("sagaro-wiring");

    private readonly Dictionary<string, string?> _environment = [];
    private readonly List<string> _properties = [];

    /// <param name="repoFolder">The folder that holds .git (and the Directory.Build files).</param>
    /// <param name="withPackage">false: a repo that doesn't use the package (for install-local scenarios).</param>
    /// <param name="storeFolder">The user store's folder in the scenario (a name with characters MSBuild treats specially, for escaping tests).</param>
    public WiringRepo(string repoFolder = "repo", bool withPackage = true, string storeFolder = "home")
    {
        RepoFolder = repoFolder;
        StoreFolder = storeFolder;
        _directory.CreateDirectory(Path.Combine(repoFolder, ".git"));
        if (withPackage)
        {
            _directory.Write(Path.Combine(repoFolder, "Directory.Build.props"), $"""
                <Project>
                  <Import Project="{RepoPaths.BuildTransitiveProps}" />
                </Project>
                """);
            _directory.Write(Path.Combine(repoFolder, "Directory.Build.targets"), $"""
                <Project>
                  <Import Project="{RepoPaths.BuildTransitiveTargets}" />
                </Project>
                """);
        }
    }

    /// <summary>The scenario's own user store (<c>SAGARO_HOME</c>), at <c>home/</c> unless the scenario names another folder.</summary>
    public string StoreHome => Path.Combine(_directory.Path, StoreFolder);

    public string StoreFolder { get; }

    /// <summary>Creates the store folder (an empty store still counts as one).</summary>
    public WiringRepo WithStore()
    {
        Directory.CreateDirectory(StoreHome);
        _environment["SAGARO_HOME"] = StoreHome;
        return this;
    }

    /// <summary>A file in the store, e.g. <c>global/rules/SR4001-x.yaml</c>.</summary>
    public WiringRepo WithStoreFile(string relativePath, string content = "id: SR4001\nmatch: \"System.DateTime.Now\"\n") =>
        WithFile(Path.Combine(StoreFolder, relativePath), content);

    /// <summary>The link sagaro-rules writes for a clone with store entries: the repo root as a file name, holding its key.</summary>
    public WiringRepo LinkedAs(string key, string comment = "")
    {
        return WithFile(LinkFile, $"<Project>{comment}<PropertyGroup><SagaroStoreRepoKey>{key}</SagaroStoreRepoKey></PropertyGroup></Project>");
    }

    /// <summary>The link file for this scenario's clone, relative to the scenario folder.</summary>
    public string LinkFile
    {
        get
        {
            string root = Path.GetFullPath(Path.Combine(_directory.Path, RepoFolder)).TrimEnd('\\', '/');
            string name = root.Replace(":", "", StringComparison.Ordinal).Replace('\\', '-').Replace('/', '-');
            return Path.Combine(StoreFolder, "msbuild", "links", name + ".props");
        }
    }

    /// <summary>
    /// Makes the clone a real git repo with <paramref name="originUrl"/> as its origin and runs the real
    /// <c>sagaro-rules list</c> in it, so sagaro-rules itself writes the clone's link (the store needs entries for the key).
    /// </summary>
    public async Task<WiringRepo> LinkedBySagaroAsync(string originUrl)
    {
        string root = FullPath(RepoFolder);
        Directory.Delete(Path.Combine(root, ".git"), recursive: true);
        await GitAsync(root, "init", "--quiet");
        await GitAsync(root, "remote", "add", "origin", originUrl);
        ProcessResult listed = await DotNet.RunAsync(root, new Dictionary<string, string?> { ["SAGARO_HOME"] = StoreHome }, RepoPaths.Cli, "list");
        listed.ExitCode.ShouldBe(0, listed.Output);
        File.Exists(FullPath(LinkFile)).ShouldBeTrue(listed.Output);
        return this;
    }

    /// <summary>An environment variable for the evaluation.</summary>
    public WiringRepo WithEnvironment(string name, string? value)
    {
        _environment[name] = value;
        return this;
    }

    /// <summary>
    /// Imports <paramref name="propsFile"/> where MSBuild's per-user ImportBefore folder is imported (CustomBeforeMicrosoftCommonProps
    /// is imported right after it), so a test never writes to the real user folder.
    /// </summary>
    public WiringRepo WithImportBefore(string propsFile)
    {
        _properties.Add($"-p:CustomBeforeMicrosoftCommonProps={propsFile}");

        // Not the developer's own per-user ImportBefore folder (they may have run install-local).
        _properties.Add("-p:ImportUserLocationsByWildcardBeforeMicrosoftCommonProps=false");
        return this;
    }

    /// <summary>An extra MSBuild argument, e.g. -p:Name=Value.</summary>
    public WiringRepo WithProperty(string argument)
    {
        _properties.Add(argument);
        return this;
    }

    /// <summary>The scenario folder (absolute).</summary>
    public string FullPath(string relative) => Path.Combine(_directory.Path, relative);

    public string RepoFolder { get; }

    public WiringRepo WithFile(string relativePath, string content = "id: SR0001\nmatch: \"System.DateTime.Now\"\n")
    {
        _directory.Write(relativePath, content);
        return this;
    }

    public WiringRepo WithProject(string relativeProjectPath, string properties = "")
    {
        _directory.Write(relativeProjectPath, $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                {properties}
              </PropertyGroup>
            </Project>
            """);
        return this;
    }

    public async Task<WiringEvaluation> EvaluateAsync(string relativeProjectPath)
    {
        string project = Path.Combine(_directory.Path, relativeProjectPath);
        ProcessResult result = await DotNet.RunAsync(
            Path.GetDirectoryName(project)!,
            _environment,
            ["msbuild", project, "-nologo", "-nodeReuse:false",
            "-getProperty:SagaroRulesRoot", "-getItem:AdditionalFiles", "-getItem:None", "-getItem:CompilerVisibleProperty", "-getItem:Analyzer", .. _properties]);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"Evaluation failed ({result.ExitCode}):\n{result.Output}");
        }

        using JsonDocument json = JsonDocument.Parse(result.Output[result.Output.IndexOf('{', StringComparison.Ordinal)..]);
        string root = json.RootElement.GetProperty("Properties").GetProperty("SagaroRulesRoot").GetString() ?? "";
        return new WiringEvaluation(
            root.Length == 0 ? "" : Relative(root),
            Items(json.RootElement, "AdditionalFiles").Select(Relative).ToList(),
            Items(json.RootElement, "None").Select(Relative).ToList(),
            Items(json.RootElement, "CompilerVisibleProperty").ToList())
        {
            Layers = Metadata(json.RootElement, "AdditionalFiles", "SagaroLayer").ToDictionary(m => Relative(m.Identity), m => m.Value),
            BaseDirectories = Metadata(json.RootElement, "AdditionalFiles", "SagaroBaseDirectory").ToDictionary(m => Relative(m.Identity), m => m.Value.Length == 0 ? "" : Relative(m.Value)),
            Analyzers = [.. Items(json.RootElement, "Analyzer").Where(a => Path.GetFileName(a).StartsWith("Sagaro.", StringComparison.Ordinal))],
        };
    }

    /// <summary>Evaluates with extra arguments (e.g. -getItem:X) and returns MSBuild's JSON.</summary>
    public async Task<string> EvaluateRawAsync(string relativeProjectPath, params string[] arguments)
    {
        string project = Path.Combine(_directory.Path, relativeProjectPath);
        ProcessResult result = await DotNet.RunAsync(Path.GetDirectoryName(project)!, _environment, ["msbuild", project, "-nologo", "-nodeReuse:false", .. arguments, .. _properties]);
        result.ExitCode.ShouldBe(0, result.Output);
        return result.Output;
    }

    /// <summary>dotnet build of the project, with the scenario's environment and properties.</summary>
    public Task<ProcessResult> BuildAsync(string relativeProjectPath)
    {
        string project = Path.Combine(_directory.Path, relativeProjectPath);
        return DotNet.RunAsync(Path.GetDirectoryName(project)!, _environment, ["build", project, "-nologo", "-nodeReuse:false", "-p:UseSharedCompilation=false", .. _properties]);
    }

    public void Dispose() => _directory.Dispose();

    private static async Task GitAsync(string directory, params string[] arguments)
    {
        System.Diagnostics.ProcessStartInfo start = new("git") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using System.Diagnostics.Process git = System.Diagnostics.Process.Start(start)!;
        string output = await git.StandardOutput.ReadToEndAsync() + await git.StandardError.ReadToEndAsync();
        await git.WaitForExitAsync();
        git.ExitCode.ShouldBe(0, $"git {string.Join(' ', arguments)}: {output}");
    }

    private static IEnumerable<(string Identity, string Value)> Metadata(JsonElement root, string type, string name) =>
        root.GetProperty("Items").TryGetProperty(type, out JsonElement items)
            ? items.EnumerateArray().Select(i => (i.GetProperty("Identity").GetString() ?? "", i.TryGetProperty(name, out JsonElement v) ? v.GetString() ?? "" : ""))
            : [];

    private static IEnumerable<string> Items(JsonElement root, string type) =>
        root.GetProperty("Items").TryGetProperty(type, out JsonElement items)
            ? items.EnumerateArray().Select(i => i.GetProperty("Identity").GetString() ?? "")
            : [];

    private string Relative(string path)
    {
        string full = Path.IsPathRooted(path) ? Path.GetFullPath(path) : path;
        string relative = Path.IsPathRooted(full) ? Path.GetRelativePath(_directory.Path, full) : full;
        return relative.Replace('\\', '/').TrimEnd('/');
    }
}
