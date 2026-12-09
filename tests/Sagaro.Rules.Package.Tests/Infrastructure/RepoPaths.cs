namespace Sagaro.Rules.Package.Tests.Infrastructure;

/// <summary>Locations in this repo, found from the test assembly's folder.</summary>
internal static class RepoPaths
{
    private const string PackProjectRelativePath = "src/Sagaro.Rules.Package/Sagaro.Rules.Package.csproj";

    public static string Root { get; } = FindRoot();

    public static string PackProject => Path.Combine(Root, PackProjectRelativePath);

    public static string BuildTransitiveProps => Path.Combine(Root, "src", "Sagaro.Rules.Package", "buildTransitive", "Sagaro.Rules.props");

    public static string BuildTransitiveTargets => Path.Combine(Root, "src", "Sagaro.Rules.Package", "buildTransitive", "Sagaro.Rules.targets");

    public static string PackageConsumer => Path.Combine(Root, "samples", "PackageConsumer");

    public static string Icon => Path.Combine(Root, "assets", "icon", "sagaro-rules-128.png");

    private static string FindRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, PackProjectRelativePath)))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException($"No folder above {AppContext.BaseDirectory} contains {PackProjectRelativePath}.");
    }
}
