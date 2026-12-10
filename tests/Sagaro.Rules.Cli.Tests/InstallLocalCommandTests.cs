using Sagaro.Rules.Cli.Commands;
using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

/// <summary>install-local / uninstall-local's files (what MSBuild then does with them: Package.Tests' InstallLocalWiringTests).</summary>
public sealed class InstallLocalCommandTests
{
    [Fact]
    public async Task Given_a_store_When_installing_and_uninstalling_Then_the_import_before_file_and_the_analyzer_copy_come_and_go()
    {
        using StoreHome store = new();
        string importBefore = Path.Combine(store.Home, "..", Path.GetFileName(store.Home) + "-importbefore");
        try
        {
            CliResult installed = await SagaroCli.RunWithStoreAsync(store.Home, store.Home, "install-local", "--import-before-dir", importBefore);
            string props = File.ReadAllText(Path.Combine(importBefore, InstallLocalCommand.ImportBeforeFileName));
            CliResult uninstalled = await SagaroCli.RunWithStoreAsync(store.Home, store.Home, "uninstall-local", "--import-before-dir", importBefore);

            installed.ExitCode.ShouldBe(ExitCodes.Ok, installed.ToString());
            installed.Output.ShouldContain("No repo has store entries yet, so no build is affected.");
            props.ShouldContain(Path.Combine(store.Home, "msbuild", "local", "Sagaro.Rules.Local.props"));
            props.ShouldContain("'$(SagaroRulesUseStore)' != 'false'");
            uninstalled.Output.ShouldStartWith("Removed ");
            File.Exists(Path.Combine(importBefore, InstallLocalCommand.ImportBeforeFileName)).ShouldBeFalse();
            Directory.Exists(Path.Combine(store.Home, "msbuild", "local")).ShouldBeFalse();
        }
        finally
        {
            if (Directory.Exists(importBefore))
            {
                Directory.Delete(importBefore, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Given_install_local_When_installed_Then_the_analyzer_and_wiring_are_copied_next_to_the_entry_point()
    {
        using StoreHome store = new();
        string importBefore = Path.Combine(store.Home, "importbefore");

        await SagaroCli.RunWithStoreAsync(store.Home, store.Home, "install-local", "--import-before-dir", importBefore);

        string local = Path.Combine(store.Home, "msbuild", "local");
        Directory.GetFiles(local).Select(Path.GetFileName).Order().ShouldBe(["Sagaro.Rules.Local.props", "Sagaro.Rules.props", "Sagaro.Rules.Store.targets", "Sagaro.Rules.targets"]);
        Directory.GetFiles(Path.Combine(local, "analyzers")).Select(Path.GetFileName).Order().ShouldBe(["Sagaro.Rules.Core.dll", "Sagaro.Rules.Engine.dll"]);
    }

    [Fact]
    public async Task Given_no_store_When_installing_Then_it_is_a_usage_error() =>
        (await SagaroCli.RunAsync(Path.GetTempPath(), "install-local", "--import-before-dir", Path.GetTempPath())).ExitCode.ShouldBe(ExitCodes.UsageError);

    [Fact]
    public void Given_this_machine_When_asking_for_the_import_before_folder_Then_it_is_msbuilds_per_user_one() =>
        InstallLocalCommand.DefaultImportBeforeFolder().Replace('\\', '/').ShouldEndWith("Microsoft/MSBuild/Current/Imports/Microsoft.Common.props/ImportBefore");
}
