using System.IO.Compression;
using Sagaro.Rules.Package.Tests.Infrastructure;

namespace Sagaro.Rules.Package.Tests;

[Trait("Category", "Integration")]
public sealed class PackageContentsTests(PackageFixture fixture)
{
    [Fact]
    public async Task Given_the_packed_package_When_listing_its_entries_Then_it_holds_exactly_the_analyzers_build_files_and_readme()
    {
        PackedPackage package = await fixture.PackageAsync();
        List<string> expected =
        [
            "[Content_Types].xml",
            "_rels/.rels",
            "analyzers/dotnet/cs/Sagaro.Rules.Core.dll",
            "analyzers/dotnet/cs/Sagaro.Rules.Engine.dll",
            "build/Sagaro.Rules.props",
            "build/Sagaro.Rules.targets",
            "buildTransitive/Sagaro.Rules.props",
            "buildTransitive/Sagaro.Rules.Store.targets",
            "buildTransitive/Sagaro.Rules.targets",
            "package/services/metadata/core-properties/*.psmdcp",
            "README.md",
            "Sagaro.Rules.nuspec",
        ];
        if (File.Exists(RepoPaths.Icon))
        {
            expected.Add("icon.png");
        }

        using ZipArchive archive = ZipFile.OpenRead(package.Path);
        List<string> entries = archive.Entries
            .Select(e => e.FullName.EndsWith(".psmdcp", StringComparison.Ordinal) ? "package/services/metadata/core-properties/*.psmdcp" : e.FullName)
            .Order(StringComparer.Ordinal)
            .ToList();

        entries.ShouldBe(expected.Order(StringComparer.Ordinal).ToList());
    }

    [Fact]
    public async Task Given_the_nuspec_When_reading_it_Then_the_package_is_a_development_dependency()
    {
        Nuspec nuspec = await ReadNuspecAsync();

        nuspec.Value("developmentDependency").ShouldBe("true");
    }

    [Fact]
    public async Task Given_the_nuspec_When_reading_it_Then_the_package_declares_no_dependencies()
    {
        Nuspec nuspec = await ReadNuspecAsync();

        nuspec.Element("dependencies").ShouldBeNull();
    }

    [Fact]
    public async Task Given_the_nuspec_When_reading_it_Then_it_carries_the_license_repository_and_readme()
    {
        Nuspec nuspec = await ReadNuspecAsync();

        nuspec.Value("license").ShouldBe("MIT");
        nuspec.Element("repository").ShouldNotBeNull().Attribute("url").ShouldNotBeNull().Value.ShouldBe("https://github.com/KhaiStimpson/sagaro-rules");
        nuspec.Value("readme").ShouldBe("README.md");
    }

    [Fact]
    public async Task Given_the_nuspec_When_reading_it_Then_the_release_notes_come_from_the_changelog()
    {
        Nuspec nuspec = await ReadNuspecAsync();

        nuspec.Value("releaseNotes").ShouldContain("CHANGELOG.md");
        nuspec.Value("releaseNotes").ShouldContain("### "); // a section of the release, whichever it has
        nuspec.Value("releaseNotes").ShouldNotContain("](docs/", customMessage: "relative links lead nowhere on NuGet.org");
    }

    private async Task<Nuspec> ReadNuspecAsync()
    {
        PackedPackage package = await fixture.PackageAsync();
        using ZipArchive archive = ZipFile.OpenRead(package.Path);
        return NuspecReader.Read(archive);
    }
}
