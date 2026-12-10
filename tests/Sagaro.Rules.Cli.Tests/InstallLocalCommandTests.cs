using System.Xml.Linq;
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
            props.ShouldContain($"<_SagaroLocalDir Condition=\"'$(_SagaroLocalImported)' != 'true'\">{Path.Combine(store.Home, "msbuild", "local")}{Path.DirectorySeparatorChar}</_SagaroLocalDir>");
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
        Directory.GetFiles(local).Select(Path.GetFileName).Order().ShouldBe(["Sagaro.Rules.Local.props", "Sagaro.Rules.Local.targets", "Sagaro.Rules.props", "Sagaro.Rules.Store.targets", "Sagaro.Rules.targets", InstallLocalCommand.VersionFileName]);
        Directory.GetFiles(Path.Combine(local, "analyzers")).Select(Path.GetFileName).Order().ShouldBe(["Sagaro.Rules.Core.dll", "Sagaro.Rules.Engine.dll"]);
    }

    [Fact]
    public void Given_a_store_under_a_user_name_with_an_apostrophe_When_writing_the_import_before_file_Then_no_path_is_literal_msbuild_text()
    {
        string home = Path.Combine(Path.GetTempPath(), "O'Brien--x;$(y)@%41", ".sagaro");
        string local = Path.Combine(home, "msbuild", "local");

        string props = InstallLocalCommand.ImportBeforeProps(local, home);
        XElement project = XDocument.Parse(props).Root!;

        project.Descendants().SelectMany(e => e.Attributes("Condition")).ShouldAllBe(c => !c.Value.Contains("O'Brien", StringComparison.Ordinal));
        project.Element("Import")!.Attribute("Project")!.Value.ShouldBe("$(_SagaroLocalProps)");
        project.Descendants("SagaroStoreHome").Single().Value.ShouldBe(Path.Combine(Path.GetTempPath(), "O%27Brien--x%3b%24%28y%29%40%2541", ".sagaro"));
        project.DescendantNodes().OfType<XComment>().ShouldAllBe(c => !c.Value.Contains("O'Brien", StringComparison.Ordinal));
    }

    [Fact]
    public void Given_an_import_before_file_When_asking_where_it_points_Then_it_is_the_installed_folder_unescaped()
    {
        string local = Path.Combine(Path.GetTempPath(), "O'Brien--x;$(y)@%41", ".sagaro", "msbuild", "local");
        string file = Path.Combine(Path.GetTempPath(), "sagaro-importbefore-" + Guid.NewGuid().ToString("N") + ".props");
        try
        {
            File.WriteAllText(file, InstallLocalCommand.ImportBeforeProps(local, Path.GetDirectoryName(Path.GetDirectoryName(local))!));

            InstallLocalCommand.InstalledFolder(file).ShouldBe(local);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Given_install_local_from_another_store_When_uninstalling_without_a_store_Then_the_installed_copy_is_removed()
    {
        using StoreHome store = new();
        string importBefore = Path.Combine(store.Home, "..", Path.GetFileName(store.Home) + "-importbefore");
        try
        {
            await SagaroCli.RunWithStoreAsync(store.Home, store.Home, "install-local", "--import-before-dir", importBefore);

            CliResult uninstalled = await SagaroCli.RunWithStoreAsync(store.Home, storeHome: null, "uninstall-local", "--import-before-dir", importBefore);

            uninstalled.Output.ShouldStartWith("Removed ");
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
