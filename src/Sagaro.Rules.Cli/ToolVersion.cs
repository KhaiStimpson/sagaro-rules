using System.Reflection;

namespace Sagaro.Rules.Cli;

/// <summary>Versions as people read them: without the commit (<c>1.2.0</c>, <c>1.2.0-preview.1</c>).</summary>
internal static class ToolVersion
{
    /// <summary>This sagaro-rules' version.</summary>
    public static string Current { get; } = Of(typeof(ToolVersion).Assembly) ?? "0.0.0";

    public static string? Of(Assembly assembly) =>
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0];
}
