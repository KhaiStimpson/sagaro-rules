using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>One project discovery looks at: its assembly name and compilation.</summary>
internal sealed class DiscoveryProject(string name, Compilation compilation)
{
    /// <summary>The assembly name; what <c>scope.projects</c> globs match.</summary>
    public string Name { get; } = name;

    public Compilation Compilation { get; } = compilation;

    /// <summary>Compiles a workspace project (MSBuildWorkspace in the CLI, the IDE's workspace in an extension).</summary>
    public static async Task<DiscoveryProject?> FromProjectAsync(Project project, CancellationToken cancellationToken)
    {
        Compilation? compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
        return compilation is null ? null : new DiscoveryProject(project.AssemblyName, compilation);
    }
}
