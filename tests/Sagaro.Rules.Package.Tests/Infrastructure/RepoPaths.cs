namespace Sagaro.Rules.Package.Tests.Infrastructure;

/// <summary>Locations in this repo, found from the test assembly's folder.</summary>
internal static class RepoPaths
{
    public static string Root => RepoFiles.Root;

    public static string PackProject => Path.Combine(Root, "src", "Sagaro.Rules.Package", "Sagaro.Rules.Package.csproj");

    public static string BuildTransitiveProps => Path.Combine(Root, "src", "Sagaro.Rules.Package", "buildTransitive", "Sagaro.Rules.props");

    public static string BuildTransitiveTargets => Path.Combine(Root, "src", "Sagaro.Rules.Package", "buildTransitive", "Sagaro.Rules.targets");

    public static string BuildTransitiveStoreTargets => Path.Combine(Root, "src", "Sagaro.Rules.Package", "buildTransitive", "Sagaro.Rules.Store.targets");

    /// <summary>install-local's entry point (copied next to the analyzer by sagaro-rules install-local).</summary>
    public static string LocalProps => Path.Combine(Root, "src", "Sagaro.Rules.Cli", "LocalBuild", "Sagaro.Rules.Local.props");

    /// <summary>The analyzer as the solution build left it (Engine and Core, netstandard2.0).</summary>
    public static string AnalyzerFolder(string project) =>
        Path.Combine(Root, "src", project, "bin",
#if DEBUG
            "Debug",
#else
            "Release",
#endif
            "netstandard2.0");

    /// <summary>The solution's build of the sagaro-rules CLI (install-local's files are in its msbuild/ folder).</summary>
    public static string Cli => Path.Combine(Root, "src", "Sagaro.Rules.Cli", "bin",
#if DEBUG
            "Debug",
#else
            "Release",
#endif
            "net10.0", "sagaro-rules.dll");

    public static string PackageConsumer => Path.Combine(Root, "samples", "PackageConsumer");

    /// <summary>The Sagaro.Rules.Essentials rule pack.</summary>
    public static string EssentialsProject => Path.Combine(Root, "packs", "Sagaro.Rules.Essentials", "Sagaro.Rules.Essentials.csproj");

    /// <summary>A repo that references Sagaro.Rules and the Essentials pack.</summary>
    public static string EssentialsConsumer => Path.Combine(Root, "samples", "EssentialsConsumer");

    /// <summary>The sample rule pack and the repo that uses it.</summary>
    public static string RulePackSample => Path.Combine(Root, "samples", "RulePack");

    public static string Icon => Path.Combine(Root, "assets", "icon", "sagaro-rules-128.png");
}
