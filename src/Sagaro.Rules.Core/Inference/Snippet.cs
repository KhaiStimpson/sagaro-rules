using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Sagaro.Rules.Core.Inference;

/// <summary>
/// A before or after snippet parsed as C#. It is wrapped in one statement (<c>var s = expr;</c> or <c>{ statements }</c>)
/// so that, given a context, the whole snippet can be bound speculatively inside a method body.
/// </summary>
internal sealed class Snippet
{
    private const string ExpressionPrefix = "var __sr_snippet = ";

    private Snippet(string source, int offset, SnippetKind kind, StatementSyntax wrapper, IReadOnlyList<SyntaxNode> roots)
    {
        Source = source;
        Offset = offset;
        Kind = kind;
        Wrapper = wrapper;
        Roots = roots;
    }

    /// <summary>The wrapper's text; node positions are offsets into it.</summary>
    public string Source { get; }

    /// <summary>Where the caller's text starts in <see cref="Source"/>.</summary>
    public int Offset { get; }

    public SnippetKind Kind { get; }

    public StatementSyntax Wrapper { get; }

    /// <summary>The expression, or the statements, the caller wrote.</summary>
    public IReadOnlyList<SyntaxNode> Roots { get; }

    public TextSpan Span => TextSpan.FromBounds(Roots[0].SpanStart, Roots[Roots.Count - 1].Span.End);

    /// <summary>A speculative model for <see cref="Wrapper"/>, when a context was given and the snippet could be bound there.</summary>
    public SemanticModel? Model { get; private set; }

    public static Snippet? Parse(string text, out string error)
    {
        error = "";
        if (string.IsNullOrWhiteSpace(text))
        {
            error = "it is empty";
            return null;
        }

        if (!SyntaxFactory.ParseExpression(text).ContainsDiagnostics
            && SyntaxFactory.ParseStatement(ExpressionPrefix + text + "\n;") is LocalDeclarationStatementSyntax declaration
            && !declaration.ContainsDiagnostics
            && declaration.Declaration.Variables.Count == 1
            && declaration.Declaration.Variables[0].Initializer is { } initializer)
        {
            return new Snippet(declaration.ToFullString(), ExpressionPrefix.Length, SnippetKind.Expression, declaration, [initializer.Value]);
        }

        StatementSyntax statement = SyntaxFactory.ParseStatement("{" + text + "\n}");
        if (statement is BlockSyntax block && !block.ContainsDiagnostics && block.Statements.Count > 0)
        {
            SnippetKind kind = block.Statements.Count == 1 ? SnippetKind.Statement : SnippetKind.Statements;
            return new Snippet(block.ToFullString(), 1, kind, block, [.. block.Statements]);
        }

        Diagnostic? first = statement.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        error = first?.GetMessage(CultureInfo.InvariantCulture) ?? "it is not an expression or statements";
        return null;
    }

    /// <summary>Binds the snippet at the context's position; stays syntax-only when that isn't possible.</summary>
    public void Bind(InferenceContext? context)
    {
        if (context is not null && context.Model.TryGetSpeculativeSemanticModel(context.Position, Wrapper, out SemanticModel? model))
        {
            Model = model;
        }
    }

    /// <summary>A span in <see cref="Source"/> as an offset into the caller's text.</summary>
    public TextSpan ToCallerSpan(TextSpan span) => new(span.Start - Offset, span.Length);

    public string Text(TextSpan span) => Source.Substring(span.Start, span.Length);

    public bool IsEquivalentTo(Snippet other) =>
        Roots.Count == other.Roots.Count && Roots.Zip(other.Roots, (a, b) => SyntaxFactory.AreEquivalent(a, b)).All(same => same);
}
