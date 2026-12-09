using System.Text.Json;

namespace Sagaro.Rules.Package.Tests.Infrastructure;

/// <summary>What MSBuild evaluation of a project says about Sagaro's wiring. Paths are relative to the scenario folder, with '/'.</summary>
internal sealed record WiringEvaluation(string Root, IReadOnlyList<string> AdditionalFiles, IReadOnlyList<string> None, IReadOnlyList<string> CompilerVisibleProperties);

/// <summary>
/// A throwaway folder tree that imports the package's buildTransitive .props/.targets the way NuGet does
/// (props early via Directory.Build.props, targets late via Directory.Build.targets), then evaluates a project in it.
/// The scenario folder itself holds .git unless told otherwise, so nothing above it can leak in.
/// </summary>
internal sealed class WiringRepo : IDisposable
{
    private readonly TempDirectory _directory = TempDirectory.Create("sagaro-wiring");

    public WiringRepo(string repoFolder = "repo")
    {
        RepoFolder = repoFolder;
        _directory.CreateDirectory(Path.Combine(repoFolder, ".git"));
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
            "msbuild", project, "-nologo", "-nodeReuse:false",
            "-getProperty:SagaroRulesRoot", "-getItem:AdditionalFiles", "-getItem:None", "-getItem:CompilerVisibleProperty");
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
            Items(json.RootElement, "CompilerVisibleProperty").ToList());
    }

    public void Dispose() => _directory.Dispose();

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
