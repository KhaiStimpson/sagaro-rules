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
        string source = Path.Combine(RepoFiles.Root, "tests", "Sagaro.Rules.Cli.Tests", "Fixtures", name);
        string root = Path.Combine(Path.GetTempPath(), "sagaro-cli-" + name + "-" + Guid.NewGuid().ToString("N")[..8]);
        Copy(source, root);
        FixtureRepo repo = new(root);
        if (restore)
        {
            (int exitCode, string output) = await ChildProcess.DotNetAsync(root, "restore", Directory.GetFiles(root, "*.slnx").Single());
            exitCode.ShouldBe(0, output);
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
}
