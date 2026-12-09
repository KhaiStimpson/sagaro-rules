using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Sagaro.Rules.Core.Matching;

namespace Sagaro.Rules.Core.Inference;

/// <summary>Writes <c>match</c>/<c>replace</c> text from a snippet plus edits, and the canonical form used to compare rules.</summary>
internal static class Templates
{
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex Marker = new(@"__srm(\d+)", RegexOptions.Compiled);

    /// <summary>The snippet's text in <paramref name="span"/>, with each edit's span replaced by its text. Edits must not overlap.</summary>
    public static string Render(Snippet snippet, TextSpan span, IEnumerable<(TextSpan Span, string Text)> edits)
    {
        StringBuilder text = new();
        int at = span.Start;
        foreach ((TextSpan editSpan, string editText) in edits.Where(e => span.Contains(e.Span)).OrderBy(e => e.Span.Start))
        {
            text.Append(snippet.Source, at, editSpan.Start - at).Append(editText);
            at = editSpan.End;
        }

        return text.Append(snippet.Source, at, span.End - at).ToString();
    }

    public static string OneLine(string text) => Whitespace.Replace(text.Trim(), " ");

    /// <summary>
    /// The same rule however it was spelled: placeholders renamed <c>p1</c>, <c>p2</c>, … in order of first
    /// appearance in <paramref name="match"/>, and whitespace normalized.
    /// </summary>
    public static (string Match, string Replace) Canonicalize(string match, string replace, SnippetKind kind)
    {
        Dictionary<string, int> numbers = new(StringComparer.Ordinal);
        List<string> placeholders = [];

        string Mark(string template) => CompiledPattern.PlaceholderRegex.Replace(template, m =>
        {
            string name = m.Groups[1].Value;
            if (!numbers.TryGetValue(name, out int number))
            {
                number = numbers.Count + 1;
                numbers[name] = number;
            }

            placeholders.Add(m.Groups[2].Success ? $"$p{number}:{m.Groups[2].Value.Trim()}$" : $"$p{number}$");
            return "__srm" + (placeholders.Count - 1).ToString(CultureInfo.InvariantCulture);
        });

        string Restore(string code) => Marker.Replace(code, m => placeholders[int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)]);

        string canonicalMatch = Restore(Normalize(Mark(match), kind));
        string canonicalReplace = Restore(Normalize(Mark(replace), kind));
        return (canonicalMatch, canonicalReplace);
    }

    private static string Normalize(string code, SnippetKind kind)
    {
        if (kind == SnippetKind.Expression)
        {
            ExpressionSyntax expression = SyntaxFactory.ParseExpression(code);
            if (!expression.ContainsDiagnostics)
            {
                return expression.NormalizeWhitespace().ToFullString();
            }
        }
        else if (SyntaxFactory.ParseStatement("{" + code + "\n}") is BlockSyntax block && !block.ContainsDiagnostics)
        {
            return string.Join(" ", block.Statements.Select(s => OneLine(s.NormalizeWhitespace().ToFullString())));
        }

        return OneLine(code);
    }
}
