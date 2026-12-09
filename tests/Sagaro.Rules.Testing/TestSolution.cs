using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Sagaro.Rules.Core.Discovery;
using Shouldly;

namespace Sagaro.Rules.Testing;

/// <summary>
/// An in-memory solution with several projects under <see cref="TestPaths.RepoRoot"/>, for checks that look
/// across projects (discovery). Each project lives at <c>C:\repo\src\&lt;name&gt;\</c>.
/// </summary>
public sealed class TestSolution
{
    private readonly List<TestProject> _projects = [];
    private readonly List<(string Path, string Text)> _repoFiles = [];

    /// <summary>Adds a project; <paramref name="configure"/> adds its sources and references.</summary>
    public TestSolution WithProject(string name, Action<TestProject> configure)
    {
        TestProject project = new(name);
        configure(project);
        _projects.Add(project);
        return this;
    }

    /// <summary>A file every project sees as an AdditionalFiles entry, e.g. <c>.sagaro\dismissed.yaml</c> or a repo rule.</summary>
    public TestSolution WithRepoFile(string relativePath, string text)
    {
        _repoFiles.Add((TestPaths.RepoRoot + relativePath, text));
        return this;
    }

    public TestSolution WithRule(RuleBuilder rule)
    {
        _repoFiles.Add((rule.Path, rule.ToYaml()));
        return this;
    }

    public Solution Build()
    {
        AdhocWorkspace workspace = new();
        Solution solution = workspace.CurrentSolution;
        Dictionary<string, ProjectId> ids = _projects.ToDictionary(p => p.Name, _ => ProjectId.CreateNewId(), StringComparer.Ordinal);
        foreach (TestProject project in _projects)
        {
            ProjectId id = ids[project.Name];
            solution = solution.AddProject(ProjectInfo.Create(
                id, VersionStamp.Default, project.Name, project.Name, LanguageNames.CSharp,
                filePath: project.ProjectFile,
                compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable),
                parseOptions: new CSharpParseOptions(LanguageVersion.Latest),
                metadataReferences: [.. TestAssemblies.Framework, .. project.AssemblyReferences],
                projectReferences: project.ProjectReferences.Select(r => new ProjectReference(ids[r]))));

            foreach ((string name, string code) in project.Sources)
            {
                solution = solution.AddDocument(DocumentId.CreateNewId(id), name, code, filePath: project.Directory + name);
            }

            foreach ((string path, string text) in _repoFiles)
            {
                solution = solution.AddAdditionalDocument(DocumentId.CreateNewId(id), Path.GetFileName(path), text, filePath: path);
            }
        }

        return solution;
    }

    /// <summary>Runs whole-solution discovery, after checking every project compiles.</summary>
    public async Task<IReadOnlyList<Suggestion>> DiscoverAsync(DiscoveryOptions? options = null)
    {
        Solution solution = Build();
        foreach (Project project in solution.Projects)
        {
            Compilation compilation = (await project.GetCompilationAsync().ConfigureAwait(false))!;
            compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty($"{project.Name} does not compile");
        }

        return await DiscoveryRunner.RunAsync(solution, options ?? new DiscoveryOptions(), CancellationToken.None).ConfigureAwait(false);
    }
}
