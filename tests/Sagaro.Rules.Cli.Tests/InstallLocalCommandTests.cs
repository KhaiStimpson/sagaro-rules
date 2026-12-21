using System.Xml.Linq;
using Sagaro.Rules.Cli.Commands;
using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

/// <summary>install-local / uninstall-local's files (what MSBuild then does with them: Package.Tests' InstallLocalWiringTests).</summary>
public sealed class InstallLocalCommandTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Given_a_store_When_installing_then_uninstalling_with_or_without_it_Then_the_import_before_file_and_the_analyzer_copy_come_and_go(bool storeOnUninstall)
    {
        using StoreHome store = new();
        string importBefore = Path.Combine(store.Home, "importbefore");
        string entryPoint = Path.Combine(importBefore, InstallLocalCommand.ImportBeforeFileName);
        string local = Path.Combine(store.Home, "msbuild", "local");

        CliResult installed = await SagaroCli.RunWithStoreAsync(store.Home, store.Home, "install-local", "--import-before-dir", importBefore);
        string props = File.ReadAllText(entryPoint);
        string?[] wiring = [.. Directory.GetFiles(local).Select(Path.GetFileName).Order()];
        string?[] analyzers = [.. Directory.GetFiles(Path.Combine(local, "analyzers")).Select(Path.GetFileName).Order()];
        CliResult uninstalled = await SagaroCli.RunWithStoreAsync(store.Home, storeOnUninstall ? store.Home : null, "uninstall-local", "--import-before-dir", importBefore);

        installed.ExitCode.ShouldBe(ExitCodes.Ok, installed.ToString());
        installed.Output.ShouldContain("No repo has store entries yet, so no build is affected.");
        props.ShouldContain($"<_SagaroLocalDir Condition=\"'$(_SagaroLocalImported)' != 'true'\">{local}{Path.DirectorySeparatorChar}</_SagaroLocalDir>");
        props.ShouldContain("'$(SagaroRulesUseStore)' != 'false'");
        wiring.ShouldBe(["Sagaro.Rules.Local.props", "Sagaro.Rules.Local.targets", "Sagaro.Rules.props", "Sagaro.Rules.Store.targets", "Sagaro.Rules.targets", InstallLocalCommand.VersionFileName]);
        analyzers.ShouldBe(["Sagaro.Rules.Core.dll", "Sagaro.Rules.Engine.dll"]);
        uninstalled.Output.ShouldStartWith("Removed ");
        File.Exists(entryPoint).ShouldBeFalse();
        Directory.Exists(local).ShouldBeFalse();
    }

    [Fact]
    public void Given_a_store_under_a_user_name_with_an_apostrophe_When_writing_the_import_before_file_Then_no_path_is_literal_msbuild_text_and_the_installed_folder_reads_back()
    {
        using StoreHome folder = new();
        string home = Path.Combine(Path.GetTempPath(), "O'Brien--x;$(y)@%41", ".sagaro");
        string local = Path.Combine(home, "msbuild", "local");

        string props = InstallLocalCommand.ImportBeforeProps(local, home);
        XElement project = XDocument.Parse(props).Root!;

        project.Descendants().SelectMany(e => e.Attributes("Condition")).ShouldAllBe(c => !c.Value.Contains("O'Brien", StringComparison.Ordinal));
        project.Element("Import")!.Attribute("Project")!.Value.ShouldBe("$(_SagaroLocalProps)");
        project.Descendants("SagaroStoreHome").Single().Value.ShouldBe(Path.Combine(Path.GetTempPath(), "O%27Brien--x%3b%24%28y%29%40%2541", ".sagaro"));
        project.DescendantNodes().OfType<XComment>().ShouldAllBe(c => !c.Value.Contains("O'Brien", StringComparison.Ordinal));
        InstallLocalCommand.InstalledFolder(folder.Write("importbefore.props", props)).ShouldBe(local);
    }

    [Fact]
    public async Task Given_an_older_install_local_When_listing_Then_it_warns_to_run_install_local_again()
    {
        using StoreHome store = new();
        string importBefore = Path.Combine(store.Home, "importbefore");
        string repo = Path.Combine(store.Home, "repo");
        Directory.CreateDirectory(Path.Combine(repo, ".git"));
        await SagaroCli.RunWithStoreAsync(repo, store.Home, "install-local", "--import-before-dir", importBefore);
        CliResult current = await SagaroCli.RunWithStoreAsync(repo, store.Home, "list");
        store.Write("msbuild/local/" + InstallLocalCommand.VersionFileName, "0.0.1\n");

        CliResult older = await SagaroCli.RunWithStoreAsync(repo, store.Home, "list");

        current.Error.ShouldNotContain("install-local");
        older.Error.ShouldContain("is version 0.0.1, and this sagaro-rules is " + InstallLocalCommand.CliVersion);
        older.Error.ShouldContain("Run sagaro-rules install-local to update it.");
    }

    [Fact]
    public async Task Given_no_store_When_installing_Then_it_is_a_usage_error() =>
        (await SagaroCli.RunAsync(Path.GetTempPath(), "install-local", "--import-before-dir", Path.GetTempPath())).ExitCode.ShouldBe(ExitCodes.UsageError);

    [Fact]
    public void Given_this_machine_When_asking_for_the_import_before_folder_Then_it_is_msbuilds_per_user_one() =>
        InstallLocalCommand.DefaultImportBeforeFolder().Replace('\\', '/').ShouldEndWith("Microsoft/MSBuild/Current/Imports/Microsoft.Common.props/ImportBefore");
}
