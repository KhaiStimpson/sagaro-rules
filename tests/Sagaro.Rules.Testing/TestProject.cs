using Microsoft.CodeAnalysis;

namespace Sagaro.Rules.Testing;

/// <summary>One project in a <see cref="TestSolution"/>: <c>C:\repo\src\&lt;name&gt;\&lt;name&gt;.csproj</c>.</summary>
public sealed class TestProject(string name)
{
    private readonly List<(string Name, string Code)> _sources = [];
    private readonly List<string> _projectReferences = [];
    private readonly List<MetadataReference> _assemblyReferences = [];

    public string Name { get; } = name;

    public string Directory => TestPaths.RepoRoot + @"src\" + Name + @"\";

    public string ProjectFile => Directory + Name + ".csproj";

    internal IReadOnlyList<(string Name, string Code)> Sources => _sources;

    internal IReadOnlyList<string> ProjectReferences => _projectReferences;

    internal IReadOnlyList<MetadataReference> AssemblyReferences => _assemblyReferences;

    /// <summary>Adds a C# file to the project directory.</summary>
    public TestProject WithSource(string fileName, string code)
    {
        _sources.Add((fileName, code));
        return this;
    }

    /// <summary>A project reference to another project in the same solution.</summary>
    public TestProject References(params string[] projectNames)
    {
        _projectReferences.AddRange(projectNames);
        return this;
    }

    /// <summary>A compiled (package-like) assembly, e.g. from <see cref="TestAssemblies.Compile"/>.</summary>
    public TestProject ReferencesAssembly(MetadataReference reference)
    {
        _assemblyReferences.Add(reference);
        return this;
    }
}
