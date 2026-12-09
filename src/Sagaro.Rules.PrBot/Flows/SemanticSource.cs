using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Inference;

namespace Sagaro.Rules.PrBot.Flows;

/// <summary>
/// One file from the PR, compiled on its own against the framework (plus the SDK's implicit usings). Framework calls
/// bind; types declared elsewhere in the repo don't, and callers fall back to syntax for those.
/// </summary>
public sealed class SemanticSource
{
    private const string ImplicitUsings = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    private static readonly Lazy<ImmutableArray<MetadataReference>> Framework = new(() =>
        [.. ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal) || Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll")
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))]);

    private SemanticSource(SyntaxTree tree, SemanticModel model)
    {
        Tree = tree;
        Model = model;
    }

    public SyntaxTree Tree { get; }

    public SemanticModel Model { get; }

    public static async Task<SemanticSource> CompileAsync(string path, string text, CancellationToken cancellationToken)
    {
        using AdhocWorkspace workspace = new();
        ProjectId projectId = ProjectId.CreateNewId();
        workspace.AddProject(ProjectInfo.Create(
            projectId,
            VersionStamp.Default,
            "PrBotFile",
            "PrBotFile",
            LanguageNames.CSharp,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable),
            parseOptions: new CSharpParseOptions(LanguageVersion.Latest),
            metadataReferences: Framework.Value));
        workspace.AddDocument(projectId, "ImplicitUsings.g.cs", SourceText.From(ImplicitUsings));
        Document document = workspace.AddDocument(projectId, Path.GetFileName(path), SourceText.From(text));
        SyntaxTree tree = (await document.GetSyntaxTreeAsync(cancellationToken))!;
        SemanticModel model = (await document.GetSemanticModelAsync(cancellationToken))!;
        return new SemanticSource(tree, model);
    }

    /// <summary>1-based line of <paramref name="node"/>'s start and end.</summary>
    public (int Start, int End) Lines(SyntaxNode node)
    {
        FileLinePositionSpan span = Tree.GetLineSpan(node.Span);
        return (span.StartLinePosition.Line + 1, span.EndLinePosition.Line + 1);
    }

    /// <summary>
    /// Where snippets from <paramref name="line"/> can be bound for inference: the first code on that line, when it is
    /// inside a method body; null otherwise (inference then runs without a semantic context).
    /// </summary>
    public InferenceContext? ContextAt(int line)
    {
        TextLineCollection lines = Tree.GetText().Lines;
        if (line < 1 || line > lines.Count)
        {
            return null;
        }

        TextLine textLine = lines[line - 1];
        string content = textLine.ToString();
        int position = textLine.Start + (content.Length - content.TrimStart().Length);
        SyntaxToken token = Tree.GetRoot().FindToken(position);
        bool inBody = token.Parent?.AncestorsAndSelf().Any(n => n is BlockSyntax { Parent: BaseMethodDeclarationSyntax or AccessorDeclarationSyntax or LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax }) == true;
        return inBody ? new InferenceContext(Model, position) : null;
    }
}
