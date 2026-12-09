using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Core.Baselines;

/// <summary>
/// A violation's identity that survives line shifts. SHA-256 (first 16 bytes, hex) over:
/// <list type="number">
/// <item>the rule id,</item>
/// <item>the file, relative to the repo root with forward slashes,</item>
/// <item>the enclosing member, from syntax (<c>OrderService.Create</c>; types and members, no namespace or signature),</item>
/// <item>the matched code as its tokens joined by one space (whitespace, comments and line breaks don't count),</item>
/// <item>its occurrence index among the identical matches (same rule, member and code) in that file, in source order.</item>
/// </list>
/// Moving code within a file, or editing other code, keeps the fingerprint. A second identical violation in the same
/// member gets the next index, so it is new (not hidden). Moving code to another file or member, or renaming the member,
/// makes it new: baselines only shrink, so that errs towards showing a violation.
/// </summary>
public static class BaselineFingerprint
{
    private const int SnippetMaxLength = 160;
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);

    /// <summary>The fingerprint inputs, hashed.</summary>
    public static string Compute(string ruleId, string relativeFile, string member, string normalizedCode, int occurrence)
    {
        string input = string.Join("\n", RuleIds.Normalize(ruleId), RulePaths.Normalize(relativeFile), member, normalizedCode, occurrence.ToString(CultureInfo.InvariantCulture));
        using SHA256 sha = SHA256.Create();
        byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
        StringBuilder hex = new(32);
        for (int i = 0; i < 16; i++)
        {
            hex.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
        }

        return hex.ToString();
    }

    /// <summary>The node's tokens joined by single spaces.</summary>
    public static string NormalizeCode(SyntaxNode node) => NormalizeCode(node, node.Span);

    /// <summary>The tokens of <paramref name="node"/> inside <paramref name="span"/> (a finding's reported span) joined by single spaces.</summary>
    public static string NormalizeCode(SyntaxNode node, TextSpan span) =>
        string.Join(" ", node.DescendantTokens().Where(t => span.Contains(t.Span)).Select(t => t.Text));

    /// <summary>The node's text on one line, shortened for display.</summary>
    public static string Snippet(SyntaxNode node) => Snippet(node, node.Span);

    /// <summary>The text of <paramref name="span"/> in <paramref name="node"/>'s tree on one line, shortened for display.</summary>
    public static string Snippet(SyntaxNode node, TextSpan span)
    {
        string text = Whitespace.Replace(node.SyntaxTree.GetText().ToString(span), " ").Trim();
        return text.Length <= SnippetMaxLength ? text : text.Substring(0, SnippetMaxLength - 1) + "…";
    }

    /// <summary>The enclosing types and member, outermost first, e.g. <c>Outer.Inner.Method</c>; empty at the top level.</summary>
    public static string EnclosingMember(SyntaxNode node)
    {
        List<string> names = [];
        foreach (SyntaxNode ancestor in node.Ancestors())
        {
            string? name = ancestor switch
            {
                BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
                DelegateDeclarationSyntax d => d.Identifier.ValueText,
                MethodDeclarationSyntax m => m.Identifier.ValueText,
                ConstructorDeclarationSyntax => ".ctor",
                DestructorDeclarationSyntax => "~",
                PropertyDeclarationSyntax p => p.Identifier.ValueText,
                IndexerDeclarationSyntax => "this[]",
                EventDeclarationSyntax e => e.Identifier.ValueText,
                OperatorDeclarationSyntax o => "operator " + o.OperatorToken.ValueText,
                ConversionOperatorDeclarationSyntax c => "operator " + c.Type,
                BaseFieldDeclarationSyntax f => string.Join(",", f.Declaration.Variables.Select(v => v.Identifier.ValueText)),
                _ => null,
            };
            if (name is not null)
            {
                names.Add(name);
            }
        }

        names.Reverse();
        return string.Join(".", names);
    }

    /// <summary>
    /// Fingerprints every finding in one file (pass all of the file's findings, so occurrence indexes are right).
    /// </summary>
    /// <param name="findings">The file's findings, any order and any rules.</param>
    /// <param name="relativeFile">The file relative to the repo root.</param>
    public static IReadOnlyList<FingerprintedFinding> ForFile(IEnumerable<RuleFinding> findings, string relativeFile)
    {
        string file = RulePaths.Normalize(relativeFile);
        Dictionary<string, int> seen = new(StringComparer.Ordinal);
        List<FingerprintedFinding> result = [];
        foreach (RuleFinding finding in findings.OrderBy(f => f.Span.Start).ThenBy(f => f.Span.Length))
        {
            string ruleId = RuleIds.Normalize(finding.Rule.Id);
            string member = EnclosingMember(finding.Node);
            string code = NormalizeCode(finding.Node, finding.Span);
            string key = ruleId + "\n" + member + "\n" + code;
            int occurrence = seen.TryGetValue(key, out int n) ? n : 0;
            seen[key] = occurrence + 1;
            BaselineEntry entry = new(file, Compute(ruleId, file, member, code, occurrence), Snippet(finding.Node, finding.Span));
            result.Add(new FingerprintedFinding(finding, entry));
        }

        return result;
    }
}
