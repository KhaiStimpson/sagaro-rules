using System.Globalization;
using System.Text;
using Microsoft.CodeAnalysis.Text;

namespace Sagaro.Rules.Core.Yaml;

/// <summary>
/// Reads the YAML subset rule files use (docs/rule-format.md): <c>key: value</c> scalars (plain, double- or
/// single-quoted), <c>|</c> block scalars, <c>- item</c> and <c>[a, b]</c> lists, one level of nested maps, and
/// <c>#</c> comments. Hand-rolled so the analyzer ships with zero dependencies.
/// </summary>
internal sealed class YamlReader
{
    private readonly string[] _lines;
    private readonly int[] _starts;
    private readonly List<YamlProblem> _problems = [];
    private int _i;

    private YamlReader(string text)
    {
        _lines = text.Split('\n');
        _starts = new int[_lines.Length];
        int offset = 0;
        for (int i = 0; i < _lines.Length; i++)
        {
            _starts[i] = offset;
            offset += _lines[i].Length + 1;
            _lines[i] = _lines[i].TrimEnd('\r');
        }
    }

    public static YamlDocument Read(string text)
    {
        YamlReader reader = new(text);
        List<YamlEntry> entries = reader.ReadMap(0, nested: false);
        while (reader._i < reader._lines.Length)
        {
            // ReadMap only stops early on a line indented less than the map, which can't happen at the top level.
            reader._i++;
        }

        return new YamlDocument(entries, reader._problems);
    }

    private List<YamlEntry> ReadMap(int indent, bool nested)
    {
        List<YamlEntry> entries = [];
        while (_i < _lines.Length)
        {
            string line = _lines[_i];
            if (IsBlankOrComment(line) || (!nested && IsDocumentMarker(line)))
            {
                _i++;
                continue;
            }

            int lineIndent = IndentOf(line);
            if (line.Substring(0, lineIndent).IndexOf('\t') >= 0 || (lineIndent < line.Length && line[lineIndent] == '\t'))
            {
                Problem(_i, $"Line {_i + 1} is indented with a tab. YAML only allows spaces; indent with two spaces.");
                _i++;
                continue;
            }

            if (lineIndent < indent)
            {
                break;
            }

            if (lineIndent > indent)
            {
                Problem(_i, $"Line {_i + 1} is indented more than expected. Line it up with the key above it, or nest it under a key that ends with ':'.");
                _i++;
                continue;
            }

            string content = line.Substring(lineIndent);
            if (content == "-" || content.StartsWith("- ", StringComparison.Ordinal))
            {
                Problem(_i, $"Line {_i + 1} is a list item without a list key. Put it under a key that ends with ':' (e.g. usings:).");
                _i++;
                continue;
            }

            int colon = KeyEnd(content);
            if (colon <= 0)
            {
                Problem(_i, $"Line {_i + 1} isn't 'key: value'. Write it as a key, a colon and a space, then the value (quote values that contain ': ').");
                _i++;
                continue;
            }

            string key = content.Substring(0, colon).TrimEnd();
            int keyLine = _i;
            string rest = content.Substring(colon + 1).Trim();
            _i++;

            YamlValue value = ReadValue(rest, keyLine, lineIndent, nested);
            if (entries.Any(e => e.Key == key))
            {
                Problem(keyLine, $"Key '{key}' appears twice. Keep one of them.");
                continue;
            }

            entries.Add(new YamlEntry(key, SpanOf(keyLine), LineSpanOf(keyLine), value));
        }

        return entries;
    }

    private YamlValue ReadValue(string rest, int keyLine, int keyIndent, bool nested)
    {
        if (rest.Length > 0 && rest[0] is '"' or '\'')
        {
            string? quoted = ReadQuoted(rest, keyLine, out string trailing);
            if (quoted is null)
            {
                return YamlValue.Scalar(rest.Substring(1)); // already reported; keep the text so no follow-on "empty" problem
            }

            if (StripComment(trailing).Trim().Length > 0)
            {
                Problem(keyLine, $"Line {keyLine + 1} has text after the closing quote. Put the whole value inside the quotes.");
            }

            return YamlValue.Scalar(quoted);
        }

        string value = StripComment(rest).Trim();
        if (value.StartsWith("|", StringComparison.Ordinal))
        {
            return ReadBlock(value, keyLine, keyIndent);
        }

        if (value.StartsWith(">", StringComparison.Ordinal))
        {
            Problem(keyLine, $"Line {keyLine + 1} uses a folded block (>), which rule files don't support. Use a literal block (|) instead.");
            SkipMoreIndented(keyIndent);
            return YamlValue.Empty;
        }

        if (value.StartsWith("[", StringComparison.Ordinal))
        {
            return ReadFlowList(rest, keyLine);
        }

        if (value.StartsWith("{", StringComparison.Ordinal))
        {
            Problem(keyLine, $"Line {keyLine + 1} uses a {{...}} map, which rule files don't support. Put each key on its own line, indented under the parent key.");
            return YamlValue.Empty;
        }

        if (value.Length > 0)
        {
            return CheckedPlain(value, keyLine) is { } plain ? YamlValue.Scalar(plain) : YamlValue.Empty;
        }

        int next = NextContentLine(_i);
        if (next < 0)
        {
            return YamlValue.Empty;
        }

        string nextLine = _lines[next];
        int nextIndent = IndentOf(nextLine);
        string nextContent = nextLine.Substring(nextIndent);
        bool isItem = nextContent == "-" || nextContent.StartsWith("- ", StringComparison.Ordinal);
        if (isItem && nextIndent >= keyIndent)
        {
            return ReadBlockList(nextIndent);
        }

        if (nextIndent <= keyIndent)
        {
            return YamlValue.Empty;
        }

        if (nested)
        {
            Problem(next, $"Line {next + 1} nests a third level. Rule files allow one level of nesting (e.g. scope: then include:).");
            SkipMoreIndented(keyIndent);
            return YamlValue.Empty;
        }

        return YamlValue.Map(ReadMap(nextIndent, nested: true));
    }

    private YamlValue ReadBlockList(int itemIndent)
    {
        List<string> items = [];
        while (_i < _lines.Length)
        {
            string line = _lines[_i];
            if (IsBlankOrComment(line))
            {
                _i++;
                continue;
            }

            int indent = IndentOf(line);
            string content = line.Substring(indent);
            if (indent != itemIndent || !(content == "-" || content.StartsWith("- ", StringComparison.Ordinal)))
            {
                break;
            }

            int itemLine = _i;
            _i++;
            string rest = content.Substring(1).Trim();
            if (rest.Length > 0 && rest[0] is '"' or '\'')
            {
                if (ReadQuoted(rest, itemLine, out string trailing) is { } quoted)
                {
                    items.Add(quoted);
                    if (StripComment(trailing).Trim().Length > 0)
                    {
                        Problem(itemLine, $"Line {itemLine + 1} has text after the closing quote. Put the whole item inside the quotes.");
                    }
                }

                continue;
            }

            string plain = StripComment(rest).Trim();
            if (plain.Length == 0)
            {
                Problem(itemLine, $"Line {itemLine + 1} is an empty list item. Write a value after '- ', or remove the line.");
                continue;
            }

            if (KeyEnd(plain) > 0 || plain.StartsWith("[", StringComparison.Ordinal) || plain.StartsWith("{", StringComparison.Ordinal))
            {
                Problem(itemLine, $"Line {itemLine + 1}: list items must be single values. Quote the item if it contains ': '.");
                continue;
            }

            if (CheckedPlain(plain, itemLine) is { } value)
            {
                items.Add(value);
            }
        }

        return YamlValue.List(items);
    }

    private YamlValue ReadFlowList(string rest, int keyLine)
    {
        List<string> items = [];
        int i = 1;
        StringBuilder current = new();
        bool sawQuoted = false;
        while (true)
        {
            if (i >= rest.Length)
            {
                Problem(keyLine, $"Line {keyLine + 1} opens a [ list that isn't closed on the same line. Keep [a, b] lists on one line, or use '- item' lines.");
                return YamlValue.List(items);
            }

            char c = rest[i];
            if (c is '"' or '\'')
            {
                string? quoted = ReadQuoted(rest.Substring(i), keyLine, out string trailing);
                if (quoted is null)
                {
                    return YamlValue.List(items);
                }

                current.Clear().Append(quoted);
                sawQuoted = true;
                i = rest.Length - trailing.Length;
                continue;
            }

            if (c is ',' or ']')
            {
                string item = sawQuoted ? current.ToString() : current.ToString().Trim();
                if (item.Length > 0 || sawQuoted)
                {
                    items.Add(item);
                }
                else if (c == ',' || items.Count > 0)
                {
                    Problem(keyLine, $"Line {keyLine + 1} has an empty item in a [ ] list. Remove the extra comma.");
                }

                current.Clear();
                sawQuoted = false;
                i++;
                if (c == ']')
                {
                    break;
                }

                continue;
            }

            if (!sawQuoted)
            {
                current.Append(c);
            }
            else if (!char.IsWhiteSpace(c))
            {
                Problem(keyLine, $"Line {keyLine + 1} has text after a quoted item in a [ ] list. Separate items with commas.");
                return YamlValue.List(items);
            }

            i++;
        }

        if (StripComment(rest.Substring(i)).Trim().Length > 0)
        {
            Problem(keyLine, $"Line {keyLine + 1} has text after the closing ]. Put every item inside the brackets.");
        }

        return YamlValue.List(items);
    }

    private YamlValue ReadBlock(string header, int keyLine, int keyIndent)
    {
        char chomp = header.Length > 1 ? header[1] : ' ';
        if (header.Length > 2 || (header.Length == 2 && chomp is not '-' and not '+'))
        {
            Problem(keyLine, $"Line {keyLine + 1}: use '|', '|-' or '|+' to start a block; indentation numbers aren't supported.");
        }

        List<string> raw = [];
        while (_i < _lines.Length)
        {
            string line = _lines[_i];
            if (line.Trim().Length > 0 && IndentOf(line) <= keyIndent)
            {
                break;
            }

            raw.Add(line);
            _i++;
        }

        int blockIndent = raw.Where(l => l.Trim().Length > 0).Select(IndentOf).DefaultIfEmpty(0).First();
        List<string> content = [];
        for (int j = 0; j < raw.Count; j++)
        {
            string line = raw[j];
            if (line.Trim().Length == 0)
            {
                content.Add(line.Length > blockIndent ? line.Substring(blockIndent) : "");
                continue;
            }

            if (IndentOf(line) < blockIndent)
            {
                Problem(keyLine + 1 + j, $"Line {keyLine + 2 + j} is indented less than the first line of its | block. Indent every line of the block at least as much as the first.");
                content.Add(line.TrimStart());
                continue;
            }

            content.Add(line.Substring(blockIndent));
        }

        // Chomping: '|' keeps one final newline, '|-' none, '|+' every trailing blank line.
        int end = content.Count;
        while (end > 0 && content[end - 1].Trim().Length == 0)
        {
            end--;
        }

        string body = string.Join("\n", content.Take(end));
        string result = chomp switch
        {
            '-' => body,
            '+' => content.Count == 0 ? "" : string.Join("\n", content) + "\n",
            _ => end == 0 ? "" : body + "\n",
        };

        return YamlValue.Scalar(result);
    }

    /// <summary>The value after <c>key:</c> on one line, unquoted and without its comment; text that isn't valid YAML comes back as written.</summary>
    internal static string ReadInlineScalar(string text)
    {
        string value = text.Trim();
        return value.Length > 0 && value[0] is '"' or '\''
            ? new YamlReader("").ReadQuoted(value, 0, out _) ?? value
            : StripComment(value).Trim();
    }

    /// <summary>Parses a quoted scalar at the start of <paramref name="s"/>; null (and a problem) when it isn't closed.</summary>
    private string? ReadQuoted(string s, int line, out string trailing)
    {
        char quote = s[0];
        StringBuilder sb = new();
        for (int i = 1; i < s.Length; i++)
        {
            char c = s[i];
            if (quote == '\'')
            {
                if (c == '\'')
                {
                    if (i + 1 < s.Length && s[i + 1] == '\'')
                    {
                        sb.Append('\'');
                        i++;
                        continue;
                    }

                    trailing = s.Substring(i + 1);
                    return sb.ToString();
                }

                sb.Append(c);
                continue;
            }

            if (c == '"')
            {
                trailing = s.Substring(i + 1);
                return sb.ToString();
            }

            if (c != '\\')
            {
                sb.Append(c);
                continue;
            }

            if (i + 1 >= s.Length)
            {
                break;
            }

            char e = s[++i];
            switch (e)
            {
                case '\\' or '"' or '/':
                    sb.Append(e);
                    break;
                case 'n':
                    sb.Append('\n');
                    break;
                case 't':
                    sb.Append('\t');
                    break;
                case 'r':
                    sb.Append('\r');
                    break;
                case '0':
                    sb.Append('\0');
                    break;
                case 'u' when i + 4 < s.Length && int.TryParse(s.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code):
                    sb.Append((char)code);
                    i += 4;
                    break;
                default:
                    Problem(line, $"Line {line + 1} has '\\{e}' inside double quotes, which isn't a YAML escape. Write '\\\\' for a backslash, or use single quotes.");
                    sb.Append('\\').Append(e);
                    break;
            }
        }

        Problem(line, $"Line {line + 1} has a quote that isn't closed. Close it on the same line, or use a | block for text over several lines.");
        trailing = "";
        return null;
    }

    private string? CheckedPlain(string value, int line)
    {
        if (value[0] is '@' or '`' or '&' or '*' or '!' or '%')
        {
            Problem(line, $"Line {line + 1}: a value can't start with '{value[0]}' unless it's quoted. Put the value in double quotes.");
            return null;
        }

        if (value.IndexOf(": ", StringComparison.Ordinal) >= 0 || value.EndsWith(":", StringComparison.Ordinal))
        {
            Problem(line, $"Line {line + 1}: a value that contains ': ' must be quoted. Put the value in double quotes.");
            return null;
        }

        return value;
    }

    private void SkipMoreIndented(int indent)
    {
        while (_i < _lines.Length && (_lines[_i].Trim().Length == 0 || IndentOf(_lines[_i]) > indent))
        {
            _i++;
        }
    }

    private int NextContentLine(int from)
    {
        for (int j = from; j < _lines.Length; j++)
        {
            if (!IsBlankOrComment(_lines[j]))
            {
                return j;
            }
        }

        return -1;
    }

    /// <summary>Index of the colon that ends a key (<c>key:</c> followed by a space or the end of the line), or -1.</summary>
    private static int KeyEnd(string content)
    {
        for (int i = 0; i < content.Length; i++)
        {
            char c = content[i];
            if (c == ':' && (i + 1 == content.Length || content[i + 1] == ' '))
            {
                return i;
            }

            if (!(char.IsLetterOrDigit(c) || c is '_' or '-' or '.' or '/' or '~'))
            {
                return -1;
            }
        }

        return -1;
    }

    private static string StripComment(string value)
    {
        if (value.StartsWith("#", StringComparison.Ordinal))
        {
            return "";
        }

        int hash = value.IndexOf(" #", StringComparison.Ordinal);
        return hash >= 0 ? value.Substring(0, hash) : value;
    }

    private static bool IsBlankOrComment(string line)
    {
        string t = line.Trim();
        return t.Length == 0 || t[0] == '#';
    }

    private static bool IsDocumentMarker(string line) => line.TrimEnd() is "---" or "...";

    private static int IndentOf(string line)
    {
        int i = 0;
        while (i < line.Length && line[i] == ' ')
        {
            i++;
        }

        return i;
    }

    private void Problem(int line, string message) => _problems.Add(new YamlProblem(message, SpanOf(line), LineSpanOf(line)));

    private TextSpan SpanOf(int line)
    {
        int indent = IndentOf(_lines[line]);
        return new TextSpan(_starts[line] + indent, _lines[line].Length - indent);
    }

    private LinePositionSpan LineSpanOf(int line)
    {
        int indent = IndentOf(_lines[line]);
        return new LinePositionSpan(new LinePosition(line, indent), new LinePosition(line, _lines[line].Length));
    }
}
