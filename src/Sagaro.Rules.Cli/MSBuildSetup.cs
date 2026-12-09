using Microsoft.Build.Locator;

namespace Sagaro.Rules.Cli;

/// <summary>Registers the SDK's MSBuild once per process, before MSBuildWorkspace loads any MSBuild type.</summary>
internal static class MSBuildSetup
{
    private static readonly Lock Gate = new();

    public static void EnsureRegistered()
    {
        lock (Gate)
        {
            if (!MSBuildLocator.IsRegistered)
            {
                MSBuildLocator.RegisterDefaults();
            }
        }
    }

    /// <summary>The registered MSBuild's version, e.g. <c>18.0.4</c>; empty before registration.</summary>
    public static string Version =>
        MSBuildLocator.IsRegistered
            ? MSBuildLocator.QueryVisualStudioInstances().FirstOrDefault()?.Version.ToString() ?? ""
            : "";
}
