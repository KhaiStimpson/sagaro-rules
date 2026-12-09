using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Sagaro.Rules.Package.Tests.Infrastructure;

namespace Sagaro.Rules.Package.Tests;

/// <summary>Core + Engine must load in hosts with Roslyn 4.8 (see Directory.Packages.props).</summary>
[Trait("Category", "Integration")]
public sealed class RoslynCompatibilityTests(PackageFixture fixture)
{
    [Theory]
    [InlineData("Sagaro.Rules.Core.dll")]
    [InlineData("Sagaro.Rules.Engine.dll")]
    public async Task Given_a_packaged_analyzer_assembly_When_reading_its_references_Then_no_Roslyn_reference_is_newer_than_4_8(string assembly)
    {
        IReadOnlyList<AssemblyReferenceInfo> references = await ReferencesOfAsync(assembly);

        references
            .Where(r => r.Name.StartsWith("Microsoft.CodeAnalysis", StringComparison.Ordinal) && r.Version > Roslyn48Host.MaxRoslyn)
            .Select(r => r.ToString())
            .ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Sagaro.Rules.Core.dll")]
    [InlineData("Sagaro.Rules.Engine.dll")]
    public async Task Given_a_packaged_analyzer_assembly_When_reading_its_references_Then_each_is_in_the_package_or_provided_by_a_Roslyn_4_8_host(string assembly)
    {
        IReadOnlyList<AssemblyReferenceInfo> references = await ReferencesOfAsync(assembly);
        HashSet<string> packaged = await PackagedAssemblyNamesAsync();

        references
            .Where(r => !packaged.Contains(r.Name)
                && !(Roslyn48Host.Provided.TryGetValue(r.Name, out Version? max) && r.Version <= max))
            .Select(r => r.ToString())
            .ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_the_Roslyn_4_8_consumer_When_building_Then_the_4_8_compiler_was_used()
    {
        ConsumerBuild build = await fixture.ConsumerAsync();

        string compiler = build.Result.Output.Split('\n').Single(l => l.Contains("SagaroCompiler:", StringComparison.Ordinal));
        compiler.ShouldContain("microsoft.net.compilers.toolset", Case.Insensitive);
        compiler.ShouldContain("4.8.0");
    }

    [Fact]
    public async Task Given_the_Roslyn_4_8_consumer_When_building_Then_the_repo_rule_is_reported()
    {
        ConsumerBuild build = await fixture.ConsumerAsync();

        build.Diagnostics.ShouldContain(d => d.Project == "Contoso.Roslyn48" && d.Id == "SR0100");
    }

    [Fact]
    public async Task Given_the_consumer_When_building_Then_no_analyzer_fails_to_load_or_throws()
    {
        string[] loadFailures = ["CS8032", "CS8033", "CS9057", "AD0001"];

        ConsumerBuild build = await fixture.ConsumerAsync();

        build.Diagnostics.Where(d => loadFailures.Contains(d.Id)).ShouldBeEmpty();
    }

    private async Task<IReadOnlyList<AssemblyReferenceInfo>> ReferencesOfAsync(string assembly)
    {
        PackedPackage package = await fixture.PackageAsync();
        using ZipArchive archive = ZipFile.OpenRead(package.Path);
        ZipArchiveEntry entry = archive.GetEntry("analyzers/dotnet/cs/" + assembly).ShouldNotBeNull();
        using MemoryStream bytes = new();
        using (Stream stream = entry.Open())
        {
            await stream.CopyToAsync(bytes);
        }

        bytes.Position = 0;
        using PEReader pe = new(bytes);
        MetadataReader metadata = pe.GetMetadataReader();
        return metadata.AssemblyReferences
            .Select(metadata.GetAssemblyReference)
            .Select(r => new AssemblyReferenceInfo(metadata.GetString(r.Name), r.Version))
            .ToList();
    }

    private async Task<HashSet<string>> PackagedAssemblyNamesAsync()
    {
        PackedPackage package = await fixture.PackageAsync();
        using ZipArchive archive = ZipFile.OpenRead(package.Path);
        return archive.Entries
            .Where(e => e.FullName.StartsWith("analyzers/", StringComparison.Ordinal) && e.FullName.EndsWith(".dll", StringComparison.Ordinal))
            .Select(e => Path.GetFileNameWithoutExtension(e.Name))
            .ToHashSet(StringComparer.Ordinal);
    }

    private sealed record AssemblyReferenceInfo(string Name, Version Version)
    {
        public override string ToString() => $"{Name} {Version}";
    }
}
