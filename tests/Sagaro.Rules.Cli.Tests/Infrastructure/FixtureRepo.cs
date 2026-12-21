using System.Collections.Concurrent;

namespace Sagaro.Rules.Cli.Tests.Infrastructure;

/// <summary>
/// A temp copy of a fixture repo under <c>Fixtures/</c>, with what <c>dotnet restore</c> writes in place so MSBuildWorkspace
/// can load it. Deleted (best effort) on dispose.
/// </summary>
internal sealed class FixtureRepo : IAsyncDisposable
{
    /// <summary>One <c>dotnet restore</c> per fixture and test run: it takes over a second, and most tests need its result.</summary>
    private static readonly ConcurrentDictionary<string, Lazy<Task<RestoreOutput>>> Restores = new(StringComparer.Ordinal);

    private FixtureRepo(string root) => Root = root;

    public string Root { get; }

    public static async Task<FixtureRepo> CreateAsync(string name, bool restore = true)
    {
        FixtureRepo repo = CopyOf(name);
        if (restore)
        {
            RestoreOutput restored = await Restores.GetOrAdd(name, n => new Lazy<Task<RestoreOutput>>(() => RestoreAsync(n))).Value;
            foreach ((string file, string text) in restored.Files)
            {
                repo.Write(file, MovePaths(text, restored.Root, repo.Root));
            }
        }

        return repo;
    }

    /// <summary>Makes the copy a git repo with one commit and <paramref name="origin"/> as its <c>origin</c> (the store keys it by that URL).</summary>
    public async Task InitGitAsync(string origin = "git@github.com:Contoso/Shop.git")
    {
        foreach (string[] step in new[]
        {
            new[] { "init", "-q", "-b", "main" },
            ["remote", "add", "origin", origin],
            ["add", "-A"],
            ["-c", "user.email=test@example.com", "-c", "user.name=test", "-c", "core.autocrlf=false", "commit", "-q", "-m", "init"],
        })
        {
            (int exitCode, string output) = await GitAsync(step);
            exitCode.ShouldBe(0, output);
        }
    }

    public Task<ProcessResult> GitAsync(params string[] arguments) => ChildProcess.GitAsync(Root, arguments);

    public string PathOf(string relative) => Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

    public string Read(string relative) => File.ReadAllText(PathOf(relative)).Replace("\r\n", "\n", StringComparison.Ordinal);

    public void Write(string relative, string text)
    {
        string path = PathOf(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    public bool Exists(string relative) => File.Exists(PathOf(relative));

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

    private static FixtureRepo CopyOf(string name)
    {
        string root = Path.Combine(Path.GetTempPath(), "sagaro-cli-" + name + "-" + Guid.NewGuid().ToString("N")[..8]);
        Copy(RepoFiles.PathOf("tests/Sagaro.Rules.Cli.Tests/Fixtures/" + name), root);
        return new FixtureRepo(root);
    }

    /// <summary>Restores a copy of its own and keeps the files in memory, so tests running in parallel share nothing on disk.</summary>
    private static async Task<RestoreOutput> RestoreAsync(string name)
    {
        await using FixtureRepo repo = CopyOf(name);
        (int exitCode, string output) = await ChildProcess.DotNetAsync(repo.Root, "restore", Directory.GetFiles(repo.Root, "*.slnx").Single());
        exitCode.ShouldBe(0, output);
        Dictionary<string, string> files = Directory.GetDirectories(repo.Root, "obj", SearchOption.AllDirectories)
            .SelectMany(obj => Directory.GetFiles(obj, "*", SearchOption.AllDirectories))
            .ToDictionary(file => Path.GetRelativePath(repo.Root, file), File.ReadAllText);
        files.ShouldNotBeEmpty(output);
        return new RestoreOutput(repo.Root, files);
    }

    /// <summary>NuGet writes absolute project paths, JSON-escaped in the .json and .cache files.</summary>
    private static string MovePaths(string text, string from, string to)
    {
        string moved = text
            .Replace(from.Replace("\\", "\\\\", StringComparison.Ordinal), to.Replace("\\", "\\\\", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase)
            .Replace(from, to, StringComparison.OrdinalIgnoreCase);

        // A path spelled some other way (a symlinked temp folder, say) must fail here, not as a half-loaded project.
        moved.ShouldNotContain(Path.GetFileName(from));
        return moved;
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

    private sealed record RestoreOutput(string Root, IReadOnlyDictionary<string, string> Files);
}
