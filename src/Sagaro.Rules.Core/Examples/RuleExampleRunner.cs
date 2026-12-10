using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Matching;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Examples;

/// <summary>
/// Runs a rule's <c>examples</c> as tests: the bad example must produce exactly one finding, the good one none, and
/// (for a replace rule) fixing the bad example must give the good one, ignoring whitespace.
/// Statements are wrapped in a method of a generated class (with the rule's usings); member declarations in a class;
/// type declarations are used as they are. A name the bad example uses without declaring becomes a parameter of the
/// generated method when the pattern says its type (e.g. <c>name</c> bound to <c>$value:string$</c> is a <c>string</c>).
/// </summary>
public static class RuleExampleRunner
{
    private const int MaxFixPasses = 5;

    private static readonly Regex OpenGeneric = new(@"<\s*(,\s*)*>");

    /// <param name="rule">The rule whose examples to run.</param>
    /// <param name="references">What the examples compile against (framework and the project's references).</param>
    /// <param name="extraSources">More C# files the examples need, e.g. the project's own source so <c>IsBlank()</c> binds.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    public static RuleExampleResult Run(Rule rule, IEnumerable<MetadataReference> references, IEnumerable<string>? extraSources, CancellationToken cancellationToken)
    {
        if (rule.Examples is not { } examples || (examples.Bad is null && examples.Good is null))
        {
            return new RuleExampleResult(rule, ImmutableArray<RuleExampleFailure>.Empty, $"{rule.Id} has no examples.");
        }

        List<RuleLoadError> problems = [];
        if (CompiledRuleSet.Compile(rule, problems) is not { } compiled)
        {
            return Failed(rule, new RuleExampleFailure(RuleExampleKind.Rule, "The rule itself can't run: " + problems[0].Message));
        }

        Runner runner = new(rule, compiled, references, extraSources ?? [], cancellationToken);
        List<RuleExampleFailure> failures = [];
        IReadOnlyList<(string Name, string Type)> parameters = examples.Bad is { } badText ? runner.InferParameters(badText) : [];

        Analysis? bad = null;
        if (examples.Bad is not null)
        {
            bad = runner.Analyze(Wrap(examples.Bad, rule, parameters));
            if (bad.Findings.Length != 1)
            {
                string reason = $"The bad example should produce exactly one {rule.Id} finding, but it produced {Count(bad)}.";
                if (bad.Findings.IsEmpty && runner.ProblemIn(bad.Compilation) is { } problem)
                {
                    reason += " " + problem;
                }
                else if (bad.Findings.IsEmpty && bad.FirstError is { } error)
                {
                    reason += " It doesn't compile, which may be why: " + error;
                }

                failures.Add(new RuleExampleFailure(RuleExampleKind.Bad, reason));
            }
        }

        Wrapped? good = examples.Good is null ? null : Wrap(examples.Good, rule, parameters);
        if (good is not null)
        {
            Analysis analysis = runner.Analyze(good);
            if (!analysis.Findings.IsEmpty)
            {
                failures.Add(new RuleExampleFailure(RuleExampleKind.Good, $"The good example should produce no {rule.Id} findings, but it produced {Count(analysis)}."));
            }
        }

        if (rule.IsReplaceRule && bad is { Findings.Length: 1 } && good is not null)
        {
            SyntaxTree fixedTree = runner.Fix(bad);
            if (!SameCode(fixedTree, good.Tree))
            {
                failures.Add(new RuleExampleFailure(RuleExampleKind.Fix,
                    $"Fixing the bad example doesn't give the good one.\n  fixed: {Display(fixedTree, bad.Wrapped.Shape)}\n  good:  {Display(good.Tree, good.Shape)}"));
            }
        }

        return new RuleExampleResult(rule, failures.ToImmutableArray(), null);
    }

    private static RuleExampleResult Failed(Rule rule, RuleExampleFailure failure) => new(rule, ImmutableArray.Create(failure), null);

    private static string Count(Analysis analysis)
    {
        if (analysis.Findings.IsEmpty)
        {
            return "none";
        }

        List<string> lines = [.. analysis.Findings.Select(f => analysis.Wrapped.SnippetLine(f.Location).ToString(CultureInfo.InvariantCulture)).Distinct()];
        string where = lines.Count == 1 ? "line " + lines[0] : "lines " + string.Join(", ", lines.Take(lines.Count - 1)) + " and " + lines[lines.Count - 1];
        return $"{analysis.Findings.Length} ({where})";
    }

    private static Wrapped Wrap(string snippet, Rule rule, IReadOnlyList<(string Name, string Type)> parameters)
    {
        CompilationUnitSyntax parsed = SyntaxFactory.ParseCompilationUnit(snippet);
        string body = snippet;
        int removedLines = 0;
        List<string> usings = ["System", .. rule.Usings];
        if (parsed.Usings.Count > 0)
        {
            int end = parsed.Usings.Last().FullSpan.End;
            removedLines = snippet.Substring(0, end).Count(c => c == '\n');
            body = snippet.Substring(end);
            usings.AddRange(parsed.Usings.Select(u => u.Name?.ToString() ?? "").Where(n => n.Length > 0));
        }

        ExampleShape shape = parsed.Members.All(m => m is GlobalStatementSyntax)
            ? ExampleShape.Statements
            : parsed.Members.All(m => m is BaseTypeDeclarationSyntax or BaseNamespaceDeclarationSyntax or DelegateDeclarationSyntax)
                ? ExampleShape.Types
                : ExampleShape.Members;

        StringBuilder code = new();
        foreach (string ns in usings.Distinct(StringComparer.Ordinal))
        {
            code.Append("using ").Append(ns).Append(";\n");
        }

        switch (shape)
        {
            case ExampleShape.Statements:
                string parameterList = string.Join(", ", parameters.Select(p => p.Type + " " + p.Name));
                code.Append("internal static class SagaroExample\n{\n    internal static void Example(").Append(parameterList).Append(")\n    {\n");
                break;
            case ExampleShape.Members:
                code.Append("internal class SagaroExample\n{\n");
                break;
        }

        int firstLine = code.ToString().Count(c => c == '\n');
        code.Append(body.TrimEnd()).Append('\n');
        switch (shape)
        {
            case ExampleShape.Statements:
                code.Append("    }\n}\n");
                break;
            case ExampleShape.Members:
                code.Append("}\n");
                break;
        }

        SyntaxTree tree = CSharpSyntaxTree.ParseText(code.ToString(), new CSharpParseOptions(LanguageVersion.Latest), path: "Example.cs");
        return new Wrapped(tree, shape, firstLine - removedLines);
    }

    /// <summary>
    /// Same code, ignoring whitespace and comments (usings aside, since the fix may add one the good example spells differently).
    /// Compares tokens, not nodes: <see cref="SyntaxFactory.AreEquivalent(SyntaxNode, SyntaxNode, bool)"/> compares green slots,
    /// and the parser sometimes stores a one-statement list as a one-element list node where a rewritten tree stores the bare
    /// statement, so identical code can compare unequal.
    /// </summary>
    private static bool SameCode(SyntaxTree a, SyntaxTree b)
    {
        List<SyntaxToken> left = [.. ((CompilationUnitSyntax)a.GetRoot()).Members.SelectMany(m => m.DescendantTokens())];
        List<SyntaxToken> right = [.. ((CompilationUnitSyntax)b.GetRoot()).Members.SelectMany(m => m.DescendantTokens())];
        return left.Count == right.Count && left.Zip(right, (x, y) => SyntaxFactory.AreEquivalent(x, y)).All(same => same);
    }

    /// <summary>The example's own code from a wrapped tree, on one line with whitespace collapsed.</summary>
    private static string Display(SyntaxTree tree, ExampleShape shape)
    {
        CompilationUnitSyntax unit = (CompilationUnitSyntax)tree.GetRoot();
        string text = shape switch
        {
            ExampleShape.Statements => string.Concat(unit.DescendantNodes().OfType<MethodDeclarationSyntax>().First().Body!.Statements.Select(s => s.ToFullString())),
            ExampleShape.Members => string.Concat(((ClassDeclarationSyntax)unit.Members[0]).Members.Select(m => m.ToFullString())),
            _ => string.Concat(unit.Members.Select(m => m.ToFullString())),
        };
        return Regex.Replace(text, @"\s+", " ").Trim();
    }

    private enum ExampleShape
    {
        Statements,
        Members,
        Types,
    }

    private sealed class Wrapped(SyntaxTree tree, ExampleShape shape, int firstLine)
    {
        public SyntaxTree Tree { get; } = tree;

        public ExampleShape Shape { get; } = shape;

        /// <summary>1-based line in the author's snippet for a location in <see cref="Tree"/>.</summary>
        public int SnippetLine(Location location) => location.GetLineSpan().StartLinePosition.Line - firstLine + 1;
    }

    private sealed class Analysis(Wrapped wrapped, Compilation compilation, ImmutableArray<RuleFinding> findings, string? firstError)
    {
        public Wrapped Wrapped { get; } = wrapped;

        public Compilation Compilation { get; } = compilation;

        public ImmutableArray<RuleFinding> Findings { get; } = findings;

        public string? FirstError { get; } = firstError;
    }

    private sealed class Runner
    {
        private readonly Rule _rule;
        private readonly CompiledRule _compiled;
        private readonly CompiledRuleSet _rules;
        private readonly CSharpCompilation _base;
        private readonly CancellationToken _cancellationToken;

        public Runner(Rule rule, CompiledRule compiled, IEnumerable<MetadataReference> references, IEnumerable<string> extraSources, CancellationToken cancellationToken)
        {
            _rule = rule;
            _compiled = compiled;
            _rules = CompiledRuleSet.FromCompiled([compiled]);
            _cancellationToken = cancellationToken;
            CSharpParseOptions parse = new(LanguageVersion.Latest);
            _base = CSharpCompilation.Create(
                "SagaroRuleExamples",
                extraSources.Select((s, i) => CSharpSyntaxTree.ParseText(s, parse, path: $"Extra{i}.cs", cancellationToken: cancellationToken)),
                references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        }

        /// <summary>Why the rule can't fire in <paramref name="compilation"/> (e.g. a placeholder type that doesn't resolve), or null.</summary>
        public string? ProblemIn(Compilation compilation) => _rules.ErrorsIn(compilation).FirstOrDefault()?.Message;

        public Analysis Analyze(Wrapped wrapped)
        {
            Compilation compilation = _base.AddSyntaxTrees(wrapped.Tree);
            SemanticModel model = compilation.GetSemanticModel(wrapped.Tree);
            ImmutableArray<RuleFinding> findings = RuleEvaluator.AnalyzeIgnoringScope(_rules, wrapped.Tree, model, _cancellationToken).Where(f => f.Rule == _rule).ToImmutableArray();
            Diagnostic? error = model.GetDiagnostics(cancellationToken: _cancellationToken).FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
            string? firstError = error is null
                ? null
                : $"{error.Id} {error.GetMessage(CultureInfo.InvariantCulture)} (line {wrapped.SnippetLine(error.Location)}).";
            return new Analysis(wrapped, compilation, findings, firstError);
        }

        /// <summary>Applies the rule's fix until nothing is left to fix (nested matches take more than one pass).</summary>
        public SyntaxTree Fix(Analysis bad)
        {
            SyntaxTree tree = bad.Wrapped.Tree;
            Compilation compilation = bad.Compilation;
            for (int pass = 0; pass < MaxFixPasses; pass++)
            {
                SemanticModel model = compilation.GetSemanticModel(tree);
                List<RuleEdit> edits = [.. RuleEvaluator.AnalyzeIgnoringScope(_rules, tree, model, _cancellationToken).Select(RuleEdit.From).Where(e => e is not null).Select(e => e!)];
                if (edits.Count == 0)
                {
                    break;
                }

                SyntaxTree next = tree.WithRootAndOptions(RuleFixer.Apply(tree.GetRoot(_cancellationToken), model, edits), tree.Options);
                compilation = compilation.ReplaceSyntaxTree(tree, next);
                tree = next;
            }

            return tree;
        }

        /// <summary>Undeclared names in the bad example that the pattern binds to a typed placeholder, with that type.</summary>
        public IReadOnlyList<(string Name, string Type)> InferParameters(string bad)
        {
            Wrapped wrapped = Wrap(bad, _rule, []);
            if (wrapped.Shape != ExampleShape.Statements || _compiled.Patterns.IsEmpty)
            {
                return [];
            }

            SemanticModel model = _base.AddSyntaxTrees(wrapped.Tree).GetSemanticModel(wrapped.Tree);
            HashSet<string> undeclared = [.. model.GetDiagnostics(cancellationToken: _cancellationToken)
                .Where(d => d.Id == "CS0103")
                .Select(d => wrapped.Tree.GetText(_cancellationToken).ToString(d.Location.SourceSpan))];
            if (undeclared.Count == 0)
            {
                return [];
            }

            Dictionary<string, string> types = new(StringComparer.Ordinal);
            foreach ((SyntaxNode node, CompiledPattern pattern) in wrapped.Tree.GetRoot(_cancellationToken).DescendantNodes().SelectMany(n => _compiled.Patterns.Select(p => (n, p))))
            {
                if (Matcher.TryMatchStructure(pattern, node) is not { } bindings)
                {
                    continue;
                }

                foreach (KeyValuePair<string, ExpressionSyntax> binding in bindings)
                {
                    string? type = pattern.Placeholders.Values.FirstOrDefault(p => p.Name == binding.Key)?.Type;
                    if (type is not null && !OpenGeneric.IsMatch(type) && binding.Value is IdentifierNameSyntax id && undeclared.Contains(id.Identifier.ValueText))
                    {
                        types[id.Identifier.ValueText] = type;
                    }
                }
            }

            return [.. types.Select(t => (t.Key, t.Value))];
        }
    }
}
