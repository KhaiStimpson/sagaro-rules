using System.Runtime.CompilerServices;

namespace Sagaro.Rules.Cli.Tests.Infrastructure;

internal static class MSBuildRegistration
{
    /// <summary>MSBuildLocator must run before any MSBuild type loads, as in the tool's Main.</summary>
    [ModuleInitializer]
    internal static void Register() => MSBuildSetup.EnsureRegistered();
}
