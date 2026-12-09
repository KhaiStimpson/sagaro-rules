using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Sagaro.Rules.Engine;
using Sagaro.Rules.Engine.Discovery;
using Shouldly;

namespace Sagaro.Rules.Testing;

/// <summary>
/// An in-memory project (AdhocWorkspace) at <see cref="TestPaths.ProjectFile"/>: add sources and rule files,
/// run the analyzers like the compiler does, and apply code fixes like the IDE does.
/// </summary>
public sealed class TestHost
{
    private static readonly ImmutableArray<MetadataReference> References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(System.IO.Path.PathSeparator)
            .Where(p => System.IO.Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal) || System.IO.Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll")
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToImmutableArray();

    public TestHost()
    {
        // The workspace only mints the project; everything after works on immutable Project/Solution snapshots.
        AdhocWorkspace workspace = new();
        Project = workspace.AddProject(ProjectInfo.Create(
            ProjectId.CreateNewId(), VersionStamp.Default, "Test", "Test", LanguageNames.CSharp,
            filePath: TestPaths.ProjectFile,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable),
            parseOptions: new CSharpParseOptions(LanguageVersion.Latest),
            metadataReferences: References));
    }

    /// <summary>The project as it is now (after any fixes applied).</summary>
    public Project Project { get; private set; }

    /// <summary>Adds a C# file to the project directory.</summary>
    public TestHost WithSource(string name, string code)
    {
        Project = Project.AddDocument(name, code, filePath: TestPaths.ProjectDirectory + name).Project;
        return this;
    }

    public TestHost WithRule(RuleBuilder rule) => WithRuleFile(rule.Path, rule.ToYaml());

    /// <summary>Adds an AdditionalFiles entry with exactly this text, e.g. a hand-written or broken rule file.</summary>
    public TestHost WithRuleFile(string path, string yaml)
    {
        Project = Project.AddAdditionalDocument(System.IO.Path.GetFileName(path), yaml, filePath: path).Project;
        return this;
    }

    /// <summary>Analyzer diagnostics in source order. With no analyzers given, runs every Sagaro analyzer.</summary>
    public async Task<ImmutableArray<Diagnostic>> DiagnosticsAsync(params DiagnosticAnalyzer[] analyzers)
    {
        if (analyzers.Length == 0)
        {
            analyzers = [new SagaroRulesAnalyzer(), new DiscoveryAnalyzer()];
        }

        Compilation compilation = (await Project.GetCompilationAsync().ConfigureAwait(false))!;
        compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ShouldBeEmpty("Test code does not compile");

        List<AdditionalText> additional = [];
        foreach (TextDocument document in Project.AdditionalDocuments)
        {
            additional.Add(new InMemoryAdditionalText(document.FilePath!, (await document.GetTextAsync().ConfigureAwait(false)).ToString()));
        }

        CompilationWithAnalyzers withAnalyzers = compilation.WithAnalyzers([.. analyzers], new AnalyzerOptions([.. additional]));
        ImmutableArray<Diagnostic> all = await withAnalyzers.GetAnalyzerDiagnosticsAsync().ConfigureAwait(false);
        return [.. all.OrderBy(d => d.Location.SourceSpan.Start)];
    }

    /// <summary>Runs the provider's real Fix All (document scope) once, like the IDE does, and returns the new text.</summary>
    public async Task<string> FixAllInDocumentAsync(string documentName, string ruleId)
    {
        ImmutableArray<Diagnostic> diagnostics = [.. (await DiagnosticsAsync(new SagaroRulesAnalyzer()).ConfigureAwait(false)).Where(d => d.Id == ruleId)];
        Document document = Project.Documents.Single(d => d.Name == documentName);
        SagaroRulesCodeFixProvider provider = new();
        FixAllContext context = new(document, provider, FixAllScope.Document, "SagaroRules.Replace." + ruleId, [ruleId], new FixedDiagnosticProvider(diagnostics), CancellationToken.None);
        CodeAction? action = await provider.GetFixAllProvider().GetFixAsync(context).ConfigureAwait(false);
        ImmutableArray<CodeActionOperation> operations = await action!.GetOperationsAsync(CancellationToken.None).ConfigureAwait(false);
        Project = operations.OfType<ApplyChangesOperation>().Single().ChangedSolution.GetProject(Project.Id)!;
        return await TextOfAsync(documentName).ConfigureAwait(false);
    }

    /// <summary>Applies the first code fix for each Sagaro rule diagnostic in <paramref name="documentName"/>, one at a time.</summary>
    public async Task<string> FixEachAsync(string documentName)
    {
        for (int i = 0; i < 20; i++)
        {
            Diagnostic? diagnostic = (await DiagnosticsAsync(new SagaroRulesAnalyzer()).ConfigureAwait(false))
                .FirstOrDefault(d => d.Properties.ContainsKey(SagaroRulesAnalyzer.PropReplacement) && d.Location.SourceTree!.FilePath.EndsWith(documentName, StringComparison.Ordinal));
            if (diagnostic is null)
            {
                break;
            }

            Document document = Project.Documents.Single(d => d.Name == documentName);
            List<CodeAction> actions = [];
            CodeFixContext context = new(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None);
            await new SagaroRulesCodeFixProvider().RegisterCodeFixesAsync(context).ConfigureAwait(false);
            ImmutableArray<CodeActionOperation> operations = await actions[0].GetOperationsAsync(CancellationToken.None).ConfigureAwait(false);
            Project = operations.OfType<ApplyChangesOperation>().Single().ChangedSolution.GetProject(Project.Id)!;
        }

        return await TextOfAsync(documentName).ConfigureAwait(false);
    }

    private async Task<string> TextOfAsync(string documentName) =>
        (await Project.Documents.Single(d => d.Name == documentName).GetTextAsync().ConfigureAwait(false)).ToString();

    private sealed class FixedDiagnosticProvider(ImmutableArray<Diagnostic> all) : FixAllContext.DiagnosticProvider
    {
        public override Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken) =>
            Task.FromResult(all.Where(d => d.Location.SourceTree?.FilePath == document.FilePath));

        public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult(Enumerable.Empty<Diagnostic>());

        public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(all);
    }
}
