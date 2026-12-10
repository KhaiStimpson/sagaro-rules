using System.CommandLine;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using Sagaro.Rules.Cli.LocalBuild;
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

    /// <summary>In the installed folder: the sagaro-rules version that installed it (see <see cref="StaleWarning"/>).</summary>
    public const string VersionFileName = "version.txt";

    /// <summary>This sagaro-rules' version, without the commit (<c>1.2.0</c>, <c>1.2.0-preview.1</c>).</summary>
    public static string CliVersion { get; } =
        typeof(InstallLocalCommand).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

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

    /// <summary>
    /// The ImportBefore file: points MSBuild at the copy in the store, and remembers the store's folder. Every MSBuild
    /// project of this user evaluates it, so the paths go only into property values, MSBuild- and XML-escaped
    /// (<see cref="MsBuildText"/>), never into a condition's literal text or a comment: an apostrophe in a user name
    /// (C:\Users\O'Brien) or a "--" in a folder name must not break every build on the machine. The installed files use
    /// <c>_SagaroLocalDir</c> rather than <c>MSBuildThisFileDirectory</c>, which MSBuild doesn't escape (a <c>%41</c> or
    /// <c>;</c> in the folder would then go wrong).
    /// </summary>
    public static string ImportBeforeProps(string localFolder, string storeHome) => $"""
        <Project>
          <!--
            Written by sagaro-rules install-local (docs/store.md, "Local builds"); remove it with sagaro-rules uninstall-local.
            Adds Sagaro Rules (the user rule store and the repo's own .sagaro rules) to C# projects in git repos that the store
            has entries for and that don't use the Sagaro.Rules package. Everywhere else it does nothing.
          -->
          <PropertyGroup>
            <SagaroStoreHome Condition="'$(SagaroStoreHome)' == '' and '$(SAGARO_HOME)' == ''">{MsBuildText.Escape(storeHome)}</SagaroStoreHome>
            <_SagaroLocalDir Condition="'$(_SagaroLocalImported)' != 'true'">{MsBuildText.Escape(Path.TrimEndingDirectorySeparator(localFolder) + Path.DirectorySeparatorChar)}</_SagaroLocalDir>
            <_SagaroLocalProps Condition="'$(_SagaroLocalImported)' != 'true'">$(_SagaroLocalDir)Sagaro.Rules.Local.props</_SagaroLocalProps>
          </PropertyGroup>
          <Import Project="$(_SagaroLocalProps)"
                  Condition="'$(_SagaroLocalImported)' != 'true' and '$(SagaroRulesUseStore)' != 'false' and '$(SAGARO_NO_STORE)' == '' and Exists('$(_SagaroLocalProps)')" />
        </Project>

        """;

    /// <summary>
    /// The analyzer folder an ImportBefore file points at (as written by <see cref="ImportBeforeProps"/>, or by an older
    /// sagaro-rules that wrote the path into the Import itself); null when it can't be read.
    /// </summary>
    public static string? InstalledFolder(string importBeforeFile)
    {
        try
        {
            XElement project = XDocument.Load(importBeforeFile).Root!;
            if (project.Descendants("_SagaroLocalDir").Select(e => e.Value.Trim()).FirstOrDefault() is { Length: > 0 } folder)
            {
                return Path.TrimEndingDirectorySeparator(MsBuildText.Unescape(folder));
            }

            // Written by an older sagaro-rules: the path is in the Import itself.
            string? props = project.Elements("Import").Select(e => (string?)e.Attribute("Project")).FirstOrDefault(p => p is not null && !p.Contains("$(", StringComparison.Ordinal));
            return string.IsNullOrWhiteSpace(props) ? null : Path.GetDirectoryName(props.Trim());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException)
        {
            return null;
        }
    }

    /// <summary>
    /// A warning when the analyzer install-local copied into <paramref name="store"/> isn't this sagaro-rules' version
    /// (local builds then run an older engine than the CLI); null when it matches or install-local isn't installed there.
    /// One small file read.
    /// </summary>
    public static string? StaleWarning(UserStore store)
    {
        string local = Path.Combine(store.Layout.MsBuildFolder, "local");
        if (!File.Exists(Path.Combine(local, "Sagaro.Rules.Local.props")))
        {
            return null;
        }

        string? installed = UserStore.ReadOrNull(Path.Combine(local, VersionFileName))?.Trim();
        return installed == CliVersion
            ? null
            : $"The analyzer that install-local put in {local} is {(installed is { Length: > 0 } ? "version " + installed : "from an older sagaro-rules")}, and this sagaro-rules is {CliVersion}, so local builds may report rules differently. Run sagaro-rules install-local to update it.";
    }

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
            File.WriteAllText(Path.Combine(local, VersionFileName), CliVersion + "\n");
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

        // The copy the ImportBefore file points at (wherever the store was when it was installed), and this store's.
        List<string> copies = [];
        if (removed && InstalledFolder(file) is { } installed)
        {
            copies.Add(installed);
        }

        if (env.StoreHome is { } home)
        {
            copies.Add(Path.Combine(home, "msbuild", "local"));
        }

        if (removed)
        {
            File.Delete(file);
        }

        foreach (string copy in copies.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).Where(IsInstalledCopy))
        {
            try
            {
                Directory.Delete(copy, recursive: true);
            }
            catch (IOException e)
            {
                env.Error.WriteLine($"The analyzer copy in {copy} is in use ({e.Message}); delete it after closing Visual Studio. Builds no longer import it.");
            }
        }

        env.Output.WriteLine(removed ? $"Removed {file}. Local builds no longer add store rules (projects with the package still do, unless SagaroRulesUseStore=false)." : "install-local wasn't installed for this user.");
        return ExitCodes.Ok;
    }

    /// <summary>Only ever deletes a folder install-local made: <c>msbuild/local</c> holding its entry point.</summary>
    private static bool IsInstalledCopy(string folder) =>
        Path.GetFileName(folder) == "local"
        && Path.GetFileName(Path.GetDirectoryName(folder)) == "msbuild"
        && File.Exists(Path.Combine(folder, "Sagaro.Rules.Local.props"));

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
