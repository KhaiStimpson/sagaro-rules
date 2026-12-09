using System.Collections.Immutable;
using Sagaro.Rules.Engine;
using Sagaro.Rules.Engine.Discovery;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Sagaro.Rules.Engine.Tests;

internal sealed class InMemoryAdditionalText(string path, string text) : AdditionalText
{
    public override string Path { get; } = path;
    public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
}

/// <summary>Minimal harness: build a project in memory, run the analyzers, apply fixes.</summary>
internal sealed class TestHost
{
    private static readonly ImmutableArray<MetadataReference> References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal) || Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll")
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToImmutableArray();

    private readonly AdhocWorkspace _workspace = new();
    private Project _project;

    public TestHost()
    {
        _project = _workspace.AddProject(ProjectInfo.Create(
            ProjectId.CreateNewId(), VersionStamp.Default, "Test", "Test", LanguageNames.CSharp,
            filePath: @"C:\repo\src\Test\Test.csproj",
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable),
            parseOptions: new CSharpParseOptions(LanguageVersion.Latest),
            metadataReferences: References));
    }

    public TestHost Source(string name, string code)
    {
        _project = _project.AddDocument(name, code, filePath: @"C:\repo\src\Test\" + name).Project;
        return this;
    }

    public TestHost Rule(string path, string yaml)
    {
        _project = _project.AddAdditionalDocument(Path.GetFileName(path), yaml, filePath: path).Project;
        return this;
    }

    public Project Project => _project;

    public async Task<ImmutableArray<Diagnostic>> DiagnosticsAsync(params DiagnosticAnalyzer[] analyzers)
    {
        if (analyzers.Length == 0) analyzers = [new SagaroRulesAnalyzer(), new DiscoveryAnalyzer()];
        var compilation = (await _project.GetCompilationAsync())!;
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        Assert.True(errors.Count == 0, "Test code does not compile: " + string.Join("\n", errors));

        var additional = _project.AdditionalDocuments.Select(d => (AdditionalText)new InMemoryAdditionalText(d.FilePath!, d.GetTextAsync().Result.ToString())).ToImmutableArray();
        var withAnalyzers = compilation.WithAnalyzers([.. analyzers], new AnalyzerOptions(additional));
        var all = await withAnalyzers.GetAnalyzerDiagnosticsAsync();
        return all.OrderBy(d => d.Location.SourceSpan.Start).ToImmutableArray();
    }

    private sealed class Provider(ImmutableArray<Diagnostic> all) : FixAllContext.DiagnosticProvider
    {
        public override Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken ct) =>
            Task.FromResult(all.Where(d => d.Location.SourceTree?.FilePath == document.FilePath));
        public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken ct) => Task.FromResult(Enumerable.Empty<Diagnostic>());
        public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken ct) => Task.FromResult<IEnumerable<Diagnostic>>(all);
    }

    /// <summary>Runs the provider's real Fix All (document scope) once, like the IDE does.</summary>
    public async Task<string> FixAllInDocumentAsync(string docName, string ruleId)
    {
        var diags = (await DiagnosticsAsync(new SagaroRulesAnalyzer())).Where(d => d.Id == ruleId).ToImmutableArray();
        var doc = _project.Documents.Single(d => d.Name == docName);
        var provider = new SagaroRulesCodeFixProvider();
        var ctx = new FixAllContext(doc, provider, FixAllScope.Document, "SagaroRules.Replace." + ruleId, [ruleId], new Provider(diags), CancellationToken.None);
        var action = await provider.GetFixAllProvider().GetFixAsync(ctx);
        var ops = await action!.GetOperationsAsync(CancellationToken.None);
        _project = ops.OfType<ApplyChangesOperation>().Single().ChangedSolution.GetProject(_project.Id)!;
        return (await _project.Documents.Single(d => d.Name == docName).GetTextAsync()).ToString();
    }

    /// <summary>Applies the first code fix for each house-rule diagnostic in <paramref name="docName"/> (one at a time).</summary>
    public async Task<string> FixAllAsync(string docName)
    {
        for (var i = 0; i < 20; i++)
        {
            var diag = (await DiagnosticsAsync(new SagaroRulesAnalyzer()))
                .FirstOrDefault(d => d.Properties.ContainsKey(SagaroRulesAnalyzer.PropReplacement) && d.Location.SourceTree!.FilePath.EndsWith(docName));
            if (diag is null) break;

            var doc = _project.Documents.Single(d => d.Name == docName);
            var actions = new List<CodeAction>();
            var ctx = new CodeFixContext(doc, diag, (a, _) => actions.Add(a), CancellationToken.None);
            await new SagaroRulesCodeFixProvider().RegisterCodeFixesAsync(ctx);
            var ops = await actions[0].GetOperationsAsync(CancellationToken.None);
            var changed = ops.OfType<ApplyChangesOperation>().Single().ChangedSolution;
            _project = changed.GetProject(_project.Id)!;
        }
        return (await _project.Documents.Single(d => d.Name == docName).GetTextAsync()).ToString();
    }
}
