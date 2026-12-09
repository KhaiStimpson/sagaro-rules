using System.Text;
using System.Text.RegularExpressions;

namespace Sagaro.Rules.Core.Matching;

/// <summary>
/// Pattern or template text with each <c>$name$</c> swapped for an identifier, plus a map from positions in the
/// swapped code back to the original text (so parser errors can name the column the author sees).
/// </summary>
internal sealed class PlaceholderCode
{
    private readonly List<(int CodeStart, int OriginalStart, int CodeLength, int OriginalLength)> _swaps;

    private PlaceholderCode(string code, List<(int, int, int, int)> swaps, IReadOnlyList<Match> placeholders)
    {
        Code = code;
        _swaps = swaps;
        Placeholders = placeholders;
    }

    public string Code { get; }

    /// <summary>Every placeholder occurrence in the original text, in order.</summary>
    public IReadOnlyList<Match> Placeholders { get; }

    public static PlaceholderCode Create(string text)
    {
        StringBuilder code = new();
        List<(int, int, int, int)> swaps = [];
        List<Match> placeholders = [];
        int last = 0;
        foreach (Match m in CompiledPattern.PlaceholderRegex.Matches(text))
        {
            code.Append(text, last, m.Index - last);
            string id = CompiledPattern.PlaceholderPrefix + m.Groups[1].Value;
            swaps.Add((code.Length, m.Index, id.Length, m.Length));
            code.Append(id);
            placeholders.Add(m);
            last = m.Index + m.Length;
        }

        code.Append(text, last, text.Length - last);
        return new PlaceholderCode(code.ToString(), swaps, placeholders);
    }

    /// <summary>1-based column in the original text for a 0-based position in <see cref="Code"/>.</summary>
    public int OriginalColumn(int codePosition)
    {
        int shift = 0;
        foreach ((int codeStart, int originalStart, int codeLength, int originalLength) in _swaps)
        {
            if (codePosition < codeStart)
            {
                break;
            }

            if (codePosition < codeStart + codeLength)
            {
                return originalStart + 1;
            }

            shift = (originalStart + originalLength) - (codeStart + codeLength);
        }

        return codePosition + shift + 1;
    }
}
