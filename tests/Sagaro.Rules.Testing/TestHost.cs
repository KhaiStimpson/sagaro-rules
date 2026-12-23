using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CodeRefactorings;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;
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
    private readonly Dictionary<string, Dictionary<string, string>> _metadata = new(StringComparer.OrdinalIgnoreCase);

    public TestHost()
    {
        // The workspace only mints the project; everything after works on immutable Project/Solution snapshots.
        AdhocWorkspace workspace = new();
        Project = workspace.AddProject(ProjectInfo.Create(
            ProjectId.CreateNewId(), VersionStamp.Default, "Test", "Test", LanguageNames.CSharp,
            filePath: TestPaths.ProjectFile,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable),
            parseOptions: new CSharpParseOptions(LanguageVersion.Latest),
            metadataReferences: TestReferences.Framework));
    }

    /// <summary>What the rule analyzer reports for one rule and one source file.</summary>
    public static Task<ImmutableArray<Diagnostic>> DiagnoseAsync(RuleBuilder rule, string code) =>
        new TestHost().WithRule(rule).WithSource("Code.cs", code).DiagnosticsAsync(new SagaroRulesAnalyzer());

    /// <summary>The source text each diagnostic is on. One without a source (an invalid rule) gives its message, so a failure says why.</summary>
    public static string[] ReportedCode(ImmutableArray<Diagnostic> diagnostics) =>
        [.. diagnostics.Select(d => d.Location.SourceTree?.GetText().ToString(d.Location.SourceSpan) ?? d.GetMessage(CultureInfo.InvariantCulture))];

    /// <summary>The project as it is now (after any fixes applied).</summary>
    public Project Project { get; private set; }

    /// <summary>Adds a C# file to the project directory.</summary>
    public TestHost WithSource(string name, string code)
    {
        Project = Project.AddDocument(name, code, filePath: TestPaths.ProjectDirectory + name).Project;
        return this;
    }

    /// <summary>Adds a metadata reference, e.g. a <see cref="TestAssemblies"/> stand-in for a package.</summary>
    public TestHost WithReference(MetadataReference reference)
    {
        Project = Project.AddMetadataReference(reference);
        return this;
    }

    /// <summary>Sets the project's assembly name (for <c>scope.projects</c> and forbid messages).</summary>
    public TestHost WithAssemblyName(string assemblyName)
    {
        Project = Project.Solution.WithProjectAssemblyName(Project.Id, assemblyName).GetProject(Project.Id)!;
        return this;
    }

    /// <summary>Raises warnings to errors as the compiler's options do: <paramref name="id"/> as <c>WarningsAsErrors</c> does, or every warning as <c>TreatWarningsAsErrors</c> does (null).</summary>
    public TestHost WithWarningsAsErrors(string? id = null)
    {
        CompilationOptions options = Project.CompilationOptions!;
        Project = Project.WithCompilationOptions(id is null
            ? options.WithGeneralDiagnosticOption(ReportDiagnostic.Error)
            : options.WithSpecificDiagnosticOptions(options.SpecificDiagnosticOptions.SetItem(id, ReportDiagnostic.Error)));
        return this;
    }

    /// <summary>Adds an <c>.editorconfig</c> next to the project file; its <c>dotnet_diagnostic</c> severities apply.</summary>
    public TestHost WithEditorConfig(string text)
    {
        Project = Project.AddAnalyzerConfigDocument(".editorconfig", SourceText.From(text), filePath: TestPaths.ProjectDirectory + ".editorconfig").Project;
        return this;
    }

    public TestHost WithRule(RuleBuilder rule) => WithRuleFile(rule.Path, rule.ToYaml());

    /// <summary>Adds a baseline file at the repo root, as the package wires <c>.sagaro/baseline/*.json</c>.</summary>
    public TestHost WithBaseline(BaselineBuilder baseline) => WithRuleFile(baseline.Path, baseline.ToJson());

    /// <summary>Adds an AdditionalFiles entry with exactly this text, e.g. a hand-written or broken rule file.</summary>
    public TestHost WithRuleFile(string path, string yaml)
    {
        Project = Project.AddAdditionalDocument(System.IO.Path.GetFileName(path), yaml, filePath: path).Project;
        return this;
    }

    /// <summary>
    /// Adds a store file the way the package and install-local wire it: an AdditionalFiles entry with <c>SagaroKind</c>,
    /// <c>SagaroLayer</c> and <c>SagaroBaseDirectory</c> metadata (read through <c>CompilerVisibleItemMetadata</c>).
    /// </summary>
    public TestHost WithStoreFile(string path, string text, string kind, string? layer, string baseDirectory, string? pack = null)
    {
        Dictionary<string, string> metadata = new()
        {
            ["build_metadata.AdditionalFiles.SagaroKind"] = kind,
            ["build_metadata.AdditionalFiles.SagaroBaseDirectory"] = baseDirectory,
        };
        if (layer is not null)
        {
            metadata["build_metadata.AdditionalFiles.SagaroLayer"] = layer;
        }

        if (pack is not null)
        {
            metadata["build_metadata.AdditionalFiles.SagaroPack"] = pack;
        }

        _metadata[path] = metadata;
        return WithRuleFile(path, text);
    }

    /// <summary>Adds a store or pack rule (built with <see cref="RuleBuilder.InStore"/> or <see cref="RuleBuilder.InPack"/>) with its layer metadata.</summary>
    public TestHost WithStoreRule(RuleBuilder rule)
    {
        RuleFile file = rule.ToRuleFile();
        return WithStoreFile(file.Path, file.Text, "rule", RuleLayers.ToName(file.Layer!.Value), file.BaseDirectory!, file.Pack);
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

        CompilationWithAnalyzers withAnalyzers = compilation.WithAnalyzers([.. analyzers], new AnalyzerOptions([.. additional], new MetadataOptionsProvider(_metadata)));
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

    /// <summary>The titles of the code fixes offered for the first Sagaro rule diagnostic in <paramref name="documentName"/>.</summary>
    public async Task<IReadOnlyList<string>> FixTitlesAsync(string documentName) =>
        [.. (await FixesForFirstDiagnosticAsync(documentName).ConfigureAwait(false)).Select(a => a.Title)];

    /// <summary>Applies the code fix titled <paramref name="title"/> for the first Sagaro rule diagnostic in <paramref name="documentName"/>.</summary>
    public async Task<string> ApplyFixAsync(string documentName, string title)
    {
        CodeAction action = (await FixesForFirstDiagnosticAsync(documentName).ConfigureAwait(false)).Single(a => a.Title == title);
        ImmutableArray<CodeActionOperation> operations = await action.GetOperationsAsync(CancellationToken.None).ConfigureAwait(false);
        Project = operations.OfType<ApplyChangesOperation>().Single().ChangedSolution.GetProject(Project.Id)!;
        return await TextOfAsync(documentName).ConfigureAwait(false);
    }

    /// <summary>The titles of the "create rule" refactorings offered for the first occurrence of <paramref name="selection"/>.</summary>
    public async Task<IReadOnlyList<string>> RefactoringTitlesAsync(string documentName, string selection) =>
        [.. (await RefactoringsAsync(documentName, selection).ConfigureAwait(false)).Select(a => a.Title)];

    /// <summary>Applies the "create rule" refactoring titled <paramref name="title"/> and returns the rule file it adds.</summary>
    public async Task<(string Path, string Text)> CreateRuleAsync(string documentName, string selection, string title)
    {
        // The rule's folder comes from System.IO on the project's path, so it has to be one this OS can parse.
        string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sagaro-no-such-repo");
        Project = Project.Solution
            .WithProjectFilePath(Project.Id, System.IO.Path.Combine(folder, "Test.csproj"))
            .WithDocumentFilePath(Project.Documents.Single(d => d.Name == documentName).Id, System.IO.Path.Combine(folder, documentName))
            .GetProject(Project.Id)!;
        CodeAction action = (await RefactoringsAsync(documentName, selection).ConfigureAwait(false)).Single(a => a.Title == title);
        ImmutableArray<CodeActionOperation> operations = await action.GetOperationsAsync(CancellationToken.None).ConfigureAwait(false);
        Project changed = operations.OfType<ApplyChangesOperation>().Single().ChangedSolution.GetProject(Project.Id)!;
        TextDocument added = changed.AdditionalDocuments.Single(d => !Project.ContainsAdditionalDocument(d.Id));
        return (added.FilePath!, (await added.GetTextAsync().ConfigureAwait(false)).ToString());
    }

    private async Task<List<CodeAction>> RefactoringsAsync(string documentName, string selection)
    {
        Document document = Project.Documents.Single(d => d.Name == documentName);
        string text = (await document.GetTextAsync().ConfigureAwait(false)).ToString();
        int start = text.IndexOf(selection, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, "selection not found");
        List<CodeAction> actions = [];
        CodeRefactoringContext context = new(document, new Microsoft.CodeAnalysis.Text.TextSpan(start, selection.Length), actions.Add, CancellationToken.None);
        await new Sagaro.Rules.Engine.Authoring.CreateRuleRefactoringProvider().ComputeRefactoringsAsync(context).ConfigureAwait(false);
        return actions;
    }

    private async Task<List<CodeAction>> FixesForFirstDiagnosticAsync(string documentName)
    {
        Diagnostic diagnostic = (await DiagnosticsAsync(new SagaroRulesAnalyzer()).ConfigureAwait(false))
            .First(d => d.Location.SourceTree!.FilePath.EndsWith(documentName, StringComparison.Ordinal));
        Document document = Project.Documents.Single(d => d.Name == documentName);
        List<CodeAction> actions = [];
        CodeFixContext context = new(document, diagnostic, (a, _) => actions.Add(a), CancellationToken.None);
        await new SagaroRulesCodeFixProvider().RegisterCodeFixesAsync(context).ConfigureAwait(false);
        return actions;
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

    /// <summary>Per-file <c>build_metadata.AdditionalFiles.*</c> values, as the compiler passes them from the generated editorconfig.</summary>
    private sealed class MetadataOptionsProvider(Dictionary<string, Dictionary<string, string>> byPath) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Values([]);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) =>
            byPath.TryGetValue(textFile.Path, out Dictionary<string, string>? values) ? new Values(values) : GlobalOptions;

        private sealed class Values(Dictionary<string, string> values) : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? value) => values.TryGetValue(key, out value);
        }
    }
}
