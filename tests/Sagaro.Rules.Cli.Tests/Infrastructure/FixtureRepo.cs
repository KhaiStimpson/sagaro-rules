using System.Diagnostics;
using System.Text;

namespace Sagaro.Rules.Cli.Tests.Infrastructure;

/// <summary>
/// A temp copy of a fixture repo under <c>Fixtures/</c>, restored with <c>dotnet restore</c> so MSBuildWorkspace can load
/// it. Deleted (best effort) on dispose.
/// </summary>
internal sealed class FixtureRepo : IAsyncDisposable
{
    private FixtureRepo(string root) => Root = root;

    public string Root { get; }

    public static async Task<FixtureRepo> CreateAsync(string name, bool restore = true)
    {
        string source = Path.Combine(RepoRoot(), "tests", "Sagaro.Rules.Cli.Tests", "Fixtures", name);
        string root = Path.Combine(Path.GetTempPath(), "sagaro-cli-" + name + "-" + Guid.NewGuid().ToString("N")[..8]);
        Copy(source, root);
        FixtureRepo repo = new(root);
        if (restore)
        {
            (int exitCode, string output) = await repo.DotNetAsync("restore", Directory.GetFiles(root, "*.slnx").Single());
            exitCode.ShouldBe(0, output);
        }

        return repo;
    }

    public string PathOf(string relative) => Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

    public string Read(string relative) => File.ReadAllText(PathOf(relative)).Replace("\r\n", "\n", StringComparison.Ordinal);

    public void Write(string relative, string text)
    {
        string path = PathOf(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    public bool Exists(string relative) => File.Exists(PathOf(relative));

    public async Task<(int ExitCode, string Output)> DotNetAsync(params string[] arguments)
    {
        ProcessStartInfo start = new("dotnet") { WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (string key in start.Environment.Keys.Where(k => k.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(key);
        }

        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["DOTNET_NOLOGO"] = "1";
        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await output + await error);
    }

    public ValueTask DisposeAsync()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // A build node may still hold a file; temp is cleaned up eventually.
        }
        catch (UnauthorizedAccessException)
        {
        }

        return ValueTask.CompletedTask;
    }

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }

        foreach (string dir in Directory.GetDirectories(from))
        {
            string name = Path.GetFileName(dir);
            if (name is not "bin" and not "obj")
            {
                Copy(dir, Path.Combine(to, name));
            }
        }
    }

    private static string RepoRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SagaroRules.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException(new StringBuilder("No SagaroRules.sln above ").Append(AppContext.BaseDirectory).ToString());
    }
}
