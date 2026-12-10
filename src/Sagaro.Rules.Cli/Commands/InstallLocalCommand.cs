using System.CommandLine;
using System.Security;
using Sagaro.Rules.Cli.Store;

namespace Sagaro.Rules.Cli.Commands;

/// <summary>
/// <c>sagaro-rules install-local</c> and <c>uninstall-local</c> (docs/store.md, "Local builds"): store rules in the IDE and
/// in local builds of repos that don't use the <c>Sagaro.Rules</c> package. Copies the analyzer and the MSBuild wiring to
/// <c>~/.sagaro/msbuild/local/</c> and drops one props file into MSBuild's per-user ImportBefore folder; that file acts
/// only in repos the store has entries for, and never in a project that already has the package.
/// </summary>
internal static class InstallLocalCommand
{
    public const string ImportBeforeFileName = "Sagaro.Rules.Store.props";

    public static Command CreateInstall(CliEnvironment env)
    {
        Option<string?> importBefore = ImportBeforeOption();
        Command command = new("install-local", "Make store rules squiggle in the IDE and fail local builds in repos without the Sagaro.Rules package (MSBuild's per-user ImportBefore).");
        command.Options.Add(importBefore);
        command.SetAction((parse, _) => Task.FromResult(Install(env, parse.GetValue(importBefore))));
        return command;
    }

    public static Command CreateUninstall(CliEnvironment env)
    {
        Option<string?> importBefore = ImportBeforeOption();
        Command command = new("uninstall-local", "Undo install-local: remove the ImportBefore file and the analyzer copy.");
        command.Options.Add(importBefore);
        command.SetAction((parse, _) => Task.FromResult(Uninstall(env, parse.GetValue(importBefore))));
        return command;
    }

    /// <summary>
    /// MSBuild's per-user ImportBefore folder for <c>Microsoft.Common.props</c>:
    /// <c>$(MSBuildUserExtensionsPath)/Current/Imports/Microsoft.Common.props/ImportBefore</c>, where the user extensions
    /// path is <c>%LOCALAPPDATA%\Microsoft\MSBuild</c> on Windows and <c>~/.local/share/Microsoft/MSBuild</c> elsewhere
    /// (MSBuild uses the same special folder).
    /// </summary>
    public static string DefaultImportBeforeFolder() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "Microsoft", "MSBuild", "Current", "Imports", "Microsoft.Common.props", "ImportBefore");

    /// <summary>The ImportBefore file: points MSBuild at the copy in the store, and remembers the store's folder.</summary>
    public static string ImportBeforeProps(string localFolder, string storeHome) => $"""
        <Project>
          <!--
            Written by sagaro-rules install-local (docs/store.md, "Local builds"); remove it with sagaro-rules uninstall-local.
            Adds Sagaro Rules (the user rule store and the repo's own .sagaro rules) to C# projects in git repos that the store
            has entries for and that don't use the Sagaro.Rules package. Everywhere else it does nothing.
          -->
          <PropertyGroup>
            <SagaroStoreHome Condition="'$(SagaroStoreHome)' == '' and '$(SAGARO_HOME)' == ''">{SecurityElement.Escape(storeHome)}</SagaroStoreHome>
          </PropertyGroup>
          <Import Project="{SecurityElement.Escape(Path.Combine(localFolder, "Sagaro.Rules.Local.props"))}"
                  Condition="'$(_SagaroLocalImported)' != 'true' and '$(SagaroRulesUseStore)' != 'false' and '$(SAGARO_NO_STORE)' == '' and Exists('{SecurityElement.Escape(Path.Combine(localFolder, "Sagaro.Rules.Local.props"))}')" />
        </Project>

        """;

    private static Option<string?> ImportBeforeOption() => new("--import-before-dir")
    {
        Description = "MSBuild's per-user ImportBefore folder (default: the one MSBuild reads for this user).",
        Hidden = true,
    };

    private static int Install(CliEnvironment env, string? importBeforeDir)
    {
        if (env.Store is not { } store)
        {
            env.Error.WriteLine("install-local adds the user rule store to local builds, and the store is switched off (--no-store, SAGARO_NO_STORE or store.enabled: false).");
            return ExitCodes.UsageError;
        }

        string source = Path.Combine(AppContext.BaseDirectory, "msbuild");
        if (!File.Exists(Path.Combine(source, "Sagaro.Rules.Local.props")) || !File.Exists(Path.Combine(source, "analyzers", "Sagaro.Rules.Engine.dll")))
        {
            env.Error.WriteLine($"This sagaro-rules has no MSBuild files to install ({source} is missing or incomplete). Reinstall the tool.");
            return ExitCodes.UsageError;
        }

        string local = Path.Combine(store.Layout.MsBuildFolder, "local");
        try
        {
            CopyFolder(source, local);
        }
        catch (IOException e)
        {
            env.Error.WriteLine($"Couldn't copy the analyzer to {local}: {e.Message} Close Visual Studio (or stop the build server: dotnet build-server shutdown) and run install-local again.");
            return ExitCodes.Failed;
        }

        string folder = importBeforeDir ?? DefaultImportBeforeFolder();
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, ImportBeforeFileName);
        File.WriteAllText(file, ImportBeforeProps(local, store.Home));

        RepoIdentity repo = RepoIdentity.Resolve(env.CurrentDirectory);
        store.Remember(repo);
        string[] linked = Directory.Exists(store.Layout.LinksFolder) ? Directory.GetFiles(store.Layout.LinksFolder, "*.props") : [];
        env.Output.WriteLine($"Installed: {file}");
        env.Output.WriteLine($"Analyzer and MSBuild files: {local}");
        env.Output.WriteLine(linked.Length == 0
            ? "No repo has store entries yet, so no build is affected. Store rules in a repo turn it on there (sagaro-rules list shows them)."
            : $"Active in {linked.Length} {(linked.Length == 1 ? "clone" : "clones")} with store entries; every other build is untouched. Projects that use the Sagaro.Rules package keep the package's analyzer.");
        env.Output.WriteLine("Reload the solution in your IDE (or run dotnet build) to see store rules. Undo with: sagaro-rules uninstall-local");
        return ExitCodes.Ok;
    }

    private static int Uninstall(CliEnvironment env, string? importBeforeDir)
    {
        string file = Path.Combine(importBeforeDir ?? DefaultImportBeforeFolder(), ImportBeforeFileName);
        bool removed = File.Exists(file);
        if (removed)
        {
            File.Delete(file);
        }

        if (env.StoreHome is { } home && Directory.Exists(Path.Combine(home, "msbuild", "local")))
        {
            try
            {
                Directory.Delete(Path.Combine(home, "msbuild", "local"), recursive: true);
            }
            catch (IOException e)
            {
                env.Error.WriteLine($"The analyzer copy in {Path.Combine(home, "msbuild", "local")} is in use ({e.Message}); delete it after closing Visual Studio. Builds no longer import it.");
            }
        }

        env.Output.WriteLine(removed ? $"Removed {file}. Local builds no longer add store rules (projects with the package still do, unless SagaroRulesUseStore=false)." : "install-local wasn't installed for this user.");
        return ExitCodes.Ok;
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (string file in Directory.GetFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
        }

        foreach (string dir in Directory.GetDirectories(from))
        {
            CopyFolder(dir, Path.Combine(to, Path.GetFileName(dir)));
        }
    }
}
