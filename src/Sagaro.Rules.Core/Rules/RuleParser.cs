using System.Text;

namespace Sagaro.Rules.Core.Rules;

/// <summary>
/// Parses the tiny YAML subset rule files use: <c>key: value</c> scalars and one level of
/// <c>- item</c> lists. Hand-rolled so the analyzer ships with zero dependencies
/// (analyzer dependency loading is painful in VS / VS Code).
/// </summary>
public static class RuleParser
{
    public static RuleParseResult Parse(string path, string text)
    {
        Rule rule = new() { Path = path };
        List<string> errors = [];
        string? currentList = null;
        int lineNo = 0;

        foreach (string rawLine in text.Split('\n'))
        {
            lineNo++;
            string line = StripComment(rawLine.TrimEnd('\r'));
            if (line.Trim().Length == 0)
            {
                continue;
            }

            string trimmed = line.TrimStart();
            if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed == "-")
            {
                if (currentList is null)
                {
                    errors.Add($"line {lineNo}: list item without a list key");
                    continue;
                }

                string item = Unquote(trimmed.Substring(1).Trim());
                if (currentList == "USINGS")
                {
                    rule.Usings.Add(item);
                }

                continue;
            }

            int colon = trimmed.IndexOf(':');
            if (colon <= 0)
            {
                errors.Add($"line {lineNo}: expected 'key: value'");
                continue;
            }

            string key = trimmed.Substring(0, colon).Trim().ToUpperInvariant();
            string value = trimmed.Substring(colon + 1).Trim();
            currentList = null;

            if (value.Length == 0)
            {
                currentList = key; // start of a list (or an empty scalar)
                continue;
            }

            value = Unquote(value);
            switch (key)
            {
                case "ID":
                    rule.Id = value;
                    break;
                case "TITLE":
                    rule.Title = value;
                    break;
                case "MESSAGE":
                    rule.Message = value;
                    break;
                case "SEVERITY":
                    rule.Severity = value;
                    break;
                case "MATCH":
                    rule.Match = value;
                    break;
                case "REPLACE":
                    rule.Replace = value;
                    break;
                case "ENABLED":
                    rule.Enabled = !string.Equals(value, "false", StringComparison.OrdinalIgnoreCase);
                    break;
                case "USINGS":
                    rule.Usings.Add(value);
                    break;
                default:
                    break; // unknown keys are ignored so newer rule files still load
            }
        }

        if (string.IsNullOrWhiteSpace(rule.Id))
        {
            errors.Add("missing 'id'");
        }

        if (rule.Enabled && string.IsNullOrWhiteSpace(rule.Match))
        {
            errors.Add("missing 'match'");
        }

        if (rule.DiagnosticSeverity is null)
        {
            errors.Add($"unknown severity '{rule.Severity}' (use error, warning, info or hidden)");
        }

        if (string.IsNullOrWhiteSpace(rule.Title))
        {
            rule.Title = rule.Id;
        }

        return new RuleParseResult(string.IsNullOrWhiteSpace(rule.Id) ? null : rule, errors);
    }

    /// <summary>Quotes a value for writing to a rule file.</summary>
    public static string Quote(string value)
    {
        StringBuilder sb = new("\"");
        sb.Append(value.Replace("\"", "\\\""));
        sb.Append('"');
        return sb.ToString();
    }

    private static string StripComment(string line)
    {
        // '#' starts a comment unless it is inside quotes.
        char? quote = null;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quote is null && (c == '"' || c == '\''))
            {
                quote = c;
            }
            else if (quote == c)
            {
                quote = null;
            }
            else if (quote is null && c == '#' && (i == 0 || char.IsWhiteSpace(line[i - 1])))
            {
                return line.Substring(0, i);
            }
        }

        return line;
    }

    private static string Unquote(string value)
    {
        if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[value.Length - 1] == value[0])
        {
            string inner = value.Substring(1, value.Length - 2);
            return value[0] == '"' ? inner.Replace("\\\"", "\"") : inner.Replace("''", "'");
        }

        return value;
    }
}
