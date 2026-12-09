using System.Globalization;
using System.Text;

namespace Sagaro.Rules.Core.Baselines;

/// <summary>
/// The smallest JSON reader and string writer the baseline files need. The package ships with no dependencies
/// (System.Text.Json isn't in a Roslyn 4.8 host), so this lives here. Objects read as dictionaries, arrays as lists,
/// numbers as doubles. Bad input is a value (<see cref="TryParse"/> returns false with the reason), never an exception.
/// </summary>
internal static class MiniJson
{
    public static bool TryParse(string text, out object? value, out string? error)
    {
        Reader reader = new(text);
        try
        {
            reader.SkipWhitespace();
            value = reader.ReadValue();
            reader.SkipWhitespace();
            if (!reader.AtEnd)
            {
                throw reader.Fail("unexpected text after the end of the JSON value");
            }

            error = null;
            return true;
        }
        catch (FormatException e)
        {
            value = null;
            error = e.Message;
            return false;
        }
    }

    /// <summary>A JSON string literal, quotes included.</summary>
    public static string Quote(string value)
    {
        StringBuilder sb = new("\"");
        foreach (char c in value)
        {
            switch (c)
            {
                case '"':
                    sb.Append("\\\"");
                    break;
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                default:
                    if (c < 0x20)
                    {
                        sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        sb.Append(c);
                    }

                    break;
            }
        }

        return sb.Append('"').ToString();
    }

    private sealed class Reader(string text)
    {
        private int _position;

        public bool AtEnd => _position >= text.Length;

        public FormatException Fail(string message)
        {
            int line = 1;
            for (int i = 0; i < Math.Min(_position, text.Length); i++)
            {
                if (text[i] == '\n')
                {
                    line++;
                }
            }

            return new FormatException($"{message} (line {line})");
        }

        public void SkipWhitespace()
        {
            while (!AtEnd && char.IsWhiteSpace(text[_position]))
            {
                _position++;
            }
        }

        public object? ReadValue()
        {
            if (AtEnd)
            {
                throw Fail("the JSON ends too early");
            }

            char c = text[_position];
            switch (c)
            {
                case '{':
                    return ReadObject();
                case '[':
                    return ReadArray();
                case '"':
                    return ReadString();
                case 't':
                    Expect("true");
                    return true;
                case 'f':
                    Expect("false");
                    return false;
                case 'n':
                    Expect("null");
                    return null;
                default:
                    if (c == '-' || char.IsDigit(c))
                    {
                        return ReadNumber();
                    }

                    throw Fail($"unexpected '{c}'");
            }
        }

        private Dictionary<string, object?> ReadObject()
        {
            Dictionary<string, object?> result = new(StringComparer.Ordinal);
            _position++;
            SkipWhitespace();
            if (Peek() == '}')
            {
                _position++;
                return result;
            }

            while (true)
            {
                SkipWhitespace();
                if (Peek() != '"')
                {
                    throw Fail("expected a property name in double quotes");
                }

                string key = ReadString();
                SkipWhitespace();
                if (Peek() != ':')
                {
                    throw Fail($"expected ':' after \"{key}\"");
                }

                _position++;
                SkipWhitespace();
                result[key] = ReadValue();
                SkipWhitespace();
                char next = Peek();
                _position++;
                if (next == '}')
                {
                    return result;
                }

                if (next != ',')
                {
                    throw Fail("expected ',' or '}' in an object");
                }
            }
        }

        private List<object?> ReadArray()
        {
            List<object?> result = [];
            _position++;
            SkipWhitespace();
            if (Peek() == ']')
            {
                _position++;
                return result;
            }

            while (true)
            {
                SkipWhitespace();
                result.Add(ReadValue());
                SkipWhitespace();
                char next = Peek();
                _position++;
                if (next == ']')
                {
                    return result;
                }

                if (next != ',')
                {
                    throw Fail("expected ',' or ']' in a list");
                }
            }
        }

        private string ReadString()
        {
            StringBuilder sb = new();
            _position++;
            while (true)
            {
                if (AtEnd)
                {
                    throw Fail("a string is not closed");
                }

                char c = text[_position++];
                if (c == '"')
                {
                    return sb.ToString();
                }

                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }

                if (AtEnd)
                {
                    throw Fail("a string is not closed");
                }

                char escaped = text[_position++];
                switch (escaped)
                {
                    case '"':
                    case '\\':
                    case '/':
                        sb.Append(escaped);
                        break;
                    case 'b':
                        sb.Append('\b');
                        break;
                    case 'f':
                        sb.Append('\f');
                        break;
                    case 'n':
                        sb.Append('\n');
                        break;
                    case 'r':
                        sb.Append('\r');
                        break;
                    case 't':
                        sb.Append('\t');
                        break;
                    case 'u':
                        if (_position + 4 > text.Length
                            || !int.TryParse(text.Substring(_position, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                        {
                            throw Fail("a \\u escape needs four hex digits");
                        }

                        sb.Append((char)code);
                        _position += 4;
                        break;
                    default:
                        throw Fail($"unknown escape '\\{escaped}'");
                }
            }
        }

        private double ReadNumber()
        {
            int start = _position;
            while (!AtEnd && "+-0123456789.eE".IndexOf(text[_position]) >= 0)
            {
                _position++;
            }

            string number = text.Substring(start, _position - start);
            return double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                ? value
                : throw Fail($"'{number}' is not a number");
        }

        private void Expect(string word)
        {
            if (string.CompareOrdinal(text, _position, word, 0, word.Length) != 0)
            {
                throw Fail($"expected '{word}'");
            }

            _position += word.Length;
        }

        private char Peek() => AtEnd ? throw Fail("the JSON ends too early") : text[_position];
    }
}
