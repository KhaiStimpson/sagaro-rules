using System.Globalization;
using System.IO.Compression;
using Sagaro.Rules.Package.Tests.Infrastructure;

[assembly: AssemblyFixture(typeof(PackageFixture))]

namespace Sagaro.Rules.Package.Tests.Infrastructure;

internal sealed record PackedPackage(string Path, string Version);

internal sealed record ConsumerBuild(ProcessResult Result, IReadOnlyList<BuildDiagnostic> Diagnostics);

/// <summary>
/// Packs Sagaro.Rules once per test run (Release, a unique prerelease version so the NuGet cache never serves a
/// stale copy), and builds a temp copy of samples/PackageConsumer against it on first use.
/// </summary>
public sealed class PackageFixture : IAsyncDisposable
{
    private readonly TempDirectory _work = TempDirectory.Create("sagaro-package-tests");
    private readonly Lazy<Task<PackedPackage>> _package;
    private readonly Lazy<Task<ConsumerBuild>> _consumer;

    public PackageFixture()
    {
        _package = new Lazy<Task<PackedPackage>>(PackAsync);
        _consumer = new Lazy<Task<ConsumerBuild>>(BuildConsumerAsync);
    }

    internal Task<PackedPackage> PackageAsync() => _package.Value;

    internal Task<ConsumerBuild> ConsumerAsync() => _consumer.Value;

    public async ValueTask DisposeAsync()
    {
        if (_package.IsValueCreated && _package.Value.IsCompletedSuccessfully)
        {
            PackedPackage package = await _package.Value;
            string nugetPackages = Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } custom
                ? custom
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
            TempDirectory.DeleteQuietly(Path.Combine(nugetPackages, "sagaro.rules", package.Version.ToLowerInvariant()));
        }

        _work.Dispose();
    }

    private async Task<PackedPackage> PackAsync()
    {
        string output = Path.Combine(_work.Path, "packages");
        string suffix = "pkgtest." + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
        ProcessResult result = await ChildProcess.DotNetAsync(
            RepoPaths.Root, "pack", RepoPaths.PackProject, "-c", "Release", "-o", output, $"-p:VersionSuffix={suffix}", "--disable-build-servers", "-tl:off");
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"dotnet pack failed ({result.ExitCode}):\n{result.Output}");
        }

        string nupkg = Directory.GetFiles(output, "Sagaro.Rules.*.nupkg").Single();
        using ZipArchive archive = ZipFile.OpenRead(nupkg);
        string version = NuspecReader.Read(archive).Version;
        return new PackedPackage(nupkg, version);
    }

    private async Task<ConsumerBuild> BuildConsumerAsync()
    {
        PackedPackage package = await PackageAsync();
        string consumer = Path.Combine(_work.Path, "consumer");
        CopyDirectory(RepoPaths.PackageConsumer, consumer);
        File.WriteAllText(Path.Combine(consumer, "nuget.config"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <clear />
                <add key="sagaro-local" value="{Path.GetDirectoryName(package.Path)}" />
                <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
              </packageSources>
              <packageSourceMapping>
                <packageSource key="sagaro-local"><package pattern="Sagaro.Rules" /></packageSource>
                <packageSource key="nuget.org"><package pattern="*" /></packageSource>
              </packageSourceMapping>
            </configuration>
            """);

        ProcessResult result = await ChildProcess.DotNetAsync(
            consumer, "build", "PackageConsumer.slnx", $"-p:SagaroRulesVersion={package.Version}", "--disable-build-servers", "-tl:off", "-clp:NoSummary");
        return new ConsumerBuild(result, BuildDiagnostic.Parse(result.Output));
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }

        foreach (string directory in Directory.GetDirectories(source))
        {
            string name = Path.GetFileName(directory);
            if (name is "bin" or "obj" or ".vs")
            {
                continue;
            }

            CopyDirectory(directory, Path.Combine(destination, name));
        }
    }
}
