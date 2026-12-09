using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Core.Discovery;

/// <summary>One project discovery looks at: its assembly name, project file (if any) and compilation.</summary>
public sealed class DiscoveryProject
{
    private DiscoveryProject(string name, string? projectFilePath, Compilation compilation)
    {
        Name = name;
        ProjectFilePath = projectFilePath;
        Compilation = compilation;
    }

    /// <summary>The assembly name; what <c>scope.projects</c> globs match.</summary>
    public string Name { get; }

    public string? ProjectFilePath { get; }

    public Compilation Compilation { get; }

    public static DiscoveryProject FromCompilation(Compilation compilation, string? projectFilePath = null) =>
        new(compilation.AssemblyName ?? Path.GetFileNameWithoutExtension(projectFilePath) ?? "", projectFilePath, compilation);

    /// <summary>Compiles a workspace project (MSBuildWorkspace in the CLI, the IDE's workspace in an extension).</summary>
    public static async Task<DiscoveryProject?> FromProjectAsync(Project project, CancellationToken cancellationToken)
    {
        Compilation? compilation = await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
        return compilation is null ? null : new DiscoveryProject(project.AssemblyName, project.FilePath, compilation);
    }
}
