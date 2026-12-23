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
/// pack the same way, for <see cref="RulePackRepo"/>, and the Essentials pack for samples/EssentialsConsumer.
/// </summary>
public sealed class PackageFixture : IAsyncDisposable
{
    private readonly TempDirectory _work = TempDirectory.Create("sagaro-package-tests");
    private readonly Lazy<Task<PackedPackage>> _package;
    private readonly Lazy<Task<ConsumerBuild>> _consumer;
    private readonly Lazy<Task<PackedPackage>> _rulePack;
    private readonly Lazy<Task<PackedPackage>> _essentials;
    private readonly Lazy<Task<ConsumerBuild>> _essentialsConsumer;

    public PackageFixture()
    {
        _package = new Lazy<Task<PackedPackage>>(PackAsync);
        _consumer = new Lazy<Task<ConsumerBuild>>(() => BuildConsumerAsync(RepoPaths.PackageConsumer, "PackageConsumer.slnx"));
        _rulePack = new Lazy<Task<PackedPackage>>(PackRulePackAsync);
        _essentials = new Lazy<Task<PackedPackage>>(PackEssentialsAsync);
        _essentialsConsumer = new Lazy<Task<ConsumerBuild>>(BuildEssentialsConsumerAsync);
    }

    internal Task<PackedPackage> PackageAsync() => _package.Value;

    internal Task<ConsumerBuild> ConsumerAsync() => _consumer.Value;

    internal Task<PackedPackage> RulePackAsync() => _rulePack.Value;

    internal Task<PackedPackage> EssentialsAsync() => _essentials.Value;

    internal Task<ConsumerBuild> EssentialsConsumerAsync() => _essentialsConsumer.Value;

    /// <summary>A fresh copy of samples/RulePack that restores both packages from the local folder they were just packed to.</summary>
    internal async Task<RulePackRepo> RulePackRepoAsync()
    {
        PackedPackage package = await PackageAsync();
        PackedPackage rulePack = await RulePackAsync();
        return new RulePackRepo(CopyRulePackSample(package, Path.Combine(_work.Path, "rulepack-" + Guid.NewGuid().ToString("N"))), "consumer", "PackConsumer.slnx", package.Version, rulePack.Version);
    }

    /// <summary>A fresh copy of samples/EssentialsConsumer that restores the packages just packed.</summary>
    internal async Task<RulePackRepo> EssentialsRepoAsync()
    {
        PackedPackage package = await PackageAsync();
        PackedPackage essentials = await EssentialsAsync();
        string repo = CopyConsumer(package, RepoPaths.EssentialsConsumer, Path.Combine(_work.Path, "essentials-" + Guid.NewGuid().ToString("N")));
        return new RulePackRepo(repo, ".", "EssentialsConsumer.slnx", package.Version, essentials.Version);
    }

    public async ValueTask DisposeAsync()
    {
        await RemoveFromCacheAsync("sagaro.rules", _package);
        await RemoveFromCacheAsync("contoso.rules.sample", _rulePack);
        await RemoveFromCacheAsync("sagaro.rules.essentials", _essentials);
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
        await PackProjectAsync(RepoPaths.PackProject, output, UniqueSuffix());
        string nupkg = Directory.GetFiles(output, "Sagaro.Rules.*.nupkg").Single();
        using ZipArchive archive = ZipFile.OpenRead(nupkg);
        string version = NuspecReader.Read(archive).Version;
        return new PackedPackage(nupkg, version);
    }

    /// <summary>Packed with Sagaro.Rules' version, as a release does.</summary>
    private async Task<PackedPackage> PackEssentialsAsync()
    {
        PackedPackage package = await PackageAsync();
        string output = Path.GetDirectoryName(package.Path)!;
        await PackProjectAsync(RepoPaths.EssentialsProject, output, package.Version[(package.Version.IndexOf('-', StringComparison.Ordinal) + 1)..]);
        return new PackedPackage(Path.Combine(output, $"Sagaro.Rules.Essentials.{package.Version}.nupkg"), package.Version);
    }

    private static async Task PackProjectAsync(string project, string output, string suffix)
    {
        ProcessResult result = await ChildProcess.DotNetAsync(
            RepoPaths.Root, "pack", project, "-c", "Release", "-o", output, $"-p:VersionSuffix={suffix}", "--disable-build-servers", "-tl:off");
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"dotnet pack failed ({result.ExitCode}):\n{result.Output}");
        }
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
        UseLocalPackages(destination, package);
        return destination;
    }

    private async Task<ConsumerBuild> BuildEssentialsConsumerAsync()
    {
        await EssentialsAsync();
        return await BuildConsumerAsync(RepoPaths.EssentialsConsumer, "EssentialsConsumer.slnx");
    }

    /// <summary>Builds a temp copy of a consumer sample against the package, without the developer's own rule store.</summary>
    private async Task<ConsumerBuild> BuildConsumerAsync(string sample, string solution)
    {
        PackedPackage package = await PackageAsync();
        string consumer = CopyConsumer(package, sample, Path.Combine(_work.Path, Path.GetFileName(sample)));

        ProcessResult result = await ChildProcess.DotNetAsync(
            consumer,
            new Dictionary<string, string?> { ["SAGARO_NO_STORE"] = "1" },
            ["build", solution, $"-p:SagaroRulesVersion={package.Version}", "--disable-build-servers", "-tl:off", "-clp:NoSummary"]);
        return new ConsumerBuild(result, BuildDiagnostic.Parse(result.Output));
    }

    private static string CopyConsumer(PackedPackage package, string sample, string destination)
    {
        CopyDirectory(sample, destination);
        Directory.CreateDirectory(Path.Combine(destination, ".git"));
        File.WriteAllText(Path.Combine(destination, ".git", "HEAD"), "ref: refs/heads/main\n"); // the folder a pack's scope globs are relative to
        UseLocalPackages(destination, package);
        return destination;
    }

    /// <summary>Points a copied sample's nuget.config at the folder the packages were just packed to.</summary>
    private static void UseLocalPackages(string sample, PackedPackage package)
    {
        string config = Path.Combine(sample, "nuget.config");
        string text = File.ReadAllText(config);
        text.ShouldContain("../../artifacts/packages");
        File.WriteAllText(config, text.Replace("../../artifacts/packages", Path.GetDirectoryName(package.Path), StringComparison.Ordinal));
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
