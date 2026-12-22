using System.Globalization;
using System.IO.Compression;
using Sagaro.Rules.Package.Tests.Infrastructure;

[assembly: AssemblyFixture(typeof(PackageFixture))]

namespace Sagaro.Rules.Package.Tests.Infrastructure;

internal sealed record PackedPackage(string Path, string Version);

internal sealed record ConsumerBuild(ProcessResult Result, IReadOnlyList<BuildDiagnostic> Diagnostics);

/// <summary>
/// Packs Sagaro.Rules once per test run (Release, a unique prerelease version so the NuGet cache never serves a
/// stale copy), and builds a temp copy of samples/PackageConsumer against it on first use. Packs samples/RulePack's rule
/// pack the same way, for <see cref="RulePackRepo"/>.
/// </summary>
public sealed class PackageFixture : IAsyncDisposable
{
    private readonly TempDirectory _work = TempDirectory.Create("sagaro-package-tests");
    private readonly Lazy<Task<PackedPackage>> _package;
    private readonly Lazy<Task<ConsumerBuild>> _consumer;
    private readonly Lazy<Task<PackedPackage>> _rulePack;

    public PackageFixture()
    {
        _package = new Lazy<Task<PackedPackage>>(PackAsync);
        _consumer = new Lazy<Task<ConsumerBuild>>(BuildConsumerAsync);
        _rulePack = new Lazy<Task<PackedPackage>>(PackRulePackAsync);
    }

    internal Task<PackedPackage> PackageAsync() => _package.Value;

    internal Task<ConsumerBuild> ConsumerAsync() => _consumer.Value;

    internal Task<PackedPackage> RulePackAsync() => _rulePack.Value;

    /// <summary>A fresh copy of samples/RulePack that restores both packages from the local folder they were just packed to.</summary>
    internal async Task<RulePackRepo> RulePackRepoAsync()
    {
        PackedPackage package = await PackageAsync();
        PackedPackage rulePack = await RulePackAsync();
        return new RulePackRepo(CopyRulePackSample(package, Path.Combine(_work.Path, "rulepack-" + Guid.NewGuid().ToString("N"))), package.Version, rulePack.Version);
    }

    public async ValueTask DisposeAsync()
    {
        await RemoveFromCacheAsync("sagaro.rules", _package);
        await RemoveFromCacheAsync("contoso.rules.sample", _rulePack);
        _work.Dispose();
    }

    private static async Task RemoveFromCacheAsync(string id, Lazy<Task<PackedPackage>> packed)
    {
        if (packed.IsValueCreated && packed.Value.IsCompletedSuccessfully)
        {
            PackedPackage package = await packed.Value;
            string nugetPackages = Environment.GetEnvironmentVariable("NUGET_PACKAGES") is { Length: > 0 } custom
                ? custom
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
            TempDirectory.DeleteQuietly(Path.Combine(nugetPackages, id, package.Version.ToLowerInvariant()));
        }
    }

    private static string UniqueSuffix() => "pkgtest." + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);

    private async Task<PackedPackage> PackAsync()
    {
        string output = Path.Combine(_work.Path, "packages");
        string suffix = UniqueSuffix();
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

    private async Task<PackedPackage> PackRulePackAsync()
    {
        PackedPackage package = await PackageAsync();
        string sample = CopyRulePackSample(package, Path.Combine(_work.Path, "rulepack-source"));
        string version = "1.0.0-" + UniqueSuffix();
        ProcessResult result = await ChildProcess.DotNetAsync(
            sample, "pack", "Contoso.Rules.Sample", "-o", Path.GetDirectoryName(package.Path)!, $"-p:SagaroRulesVersion={package.Version}", $"-p:Version={version}", "--disable-build-servers", "-tl:off");
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"dotnet pack of the sample rule pack failed ({result.ExitCode}):\n{result.Output}");
        }

        return new PackedPackage(Path.Combine(Path.GetDirectoryName(package.Path)!, $"Contoso.Rules.Sample.{version}.nupkg"), version);
    }

    private static string CopyRulePackSample(PackedPackage package, string destination)
    {
        CopyDirectory(RepoPaths.RulePackSample, destination);
        Directory.CreateDirectory(Path.Combine(destination, ".git"));
        Directory.CreateDirectory(Path.Combine(destination, "consumer", ".git"));
        string config = Path.Combine(destination, "nuget.config");
        string text = File.ReadAllText(config);
        text.ShouldContain("../../artifacts/packages");
        File.WriteAllText(config, text.Replace("../../artifacts/packages", Path.GetDirectoryName(package.Path), StringComparison.Ordinal));
        return destination;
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
