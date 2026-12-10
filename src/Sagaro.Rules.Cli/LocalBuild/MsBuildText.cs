using System.Globalization;
using System.Security;
using System.Text;

namespace Sagaro.Rules.Cli.LocalBuild;

/// <summary>
/// Puts arbitrary text (paths, keys) into the MSBuild files sagaro-rules writes, so that no value can break a build:
/// MSBuild's own escaping first (<c>%</c>, <c>$</c>, <c>@</c>, <c>'</c>, <c>;</c>, <c>*</c>, <c>?</c>, <c>(</c>,
/// <c>)</c> become <c>%XX</c>, which MSBuild turns back into the character wherever the value is used as a path), then
/// XML's. Never in a comment: <c>--</c> isn't allowed there.
/// </summary>
internal static class MsBuildText
{
    private const string Special = "%$@';*?()";

    /// <summary>The value MSBuild-escaped and XML-escaped, for a property's text or an attribute in double quotes.</summary>
    public static string Escape(string value) => SecurityElement.Escape(EscapeForMsBuild(value))!;

    /// <summary>MSBuild's escaping only (<c>%XX</c> for its special characters).</summary>
    public static string EscapeForMsBuild(string value)
    {
        StringBuilder escaped = new(value.Length);
        foreach (char c in value)
        {
            if (Special.Contains(c))
            {
                escaped.Append('%').Append(((int)c).ToString("x2", CultureInfo.InvariantCulture));
            }
            else
            {
                escaped.Append(c);
            }
        }

        return escaped.ToString();
    }

    /// <summary>Undoes <see cref="EscapeForMsBuild"/> (any <c>%XX</c> of two hex digits, as MSBuild does).</summary>
    public static string Unescape(string value)
    {
        StringBuilder text = new(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            if (value[i] == '%' && i + 2 < value.Length && IsHex(value[i + 1]) && IsHex(value[i + 2]))
            {
                text.Append((char)int.Parse(value.AsSpan(i + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                i += 2;
            }
            else
            {
                text.Append(value[i]);
            }
        }

        return text.ToString();
    }

    private static bool IsHex(char c) => c is (>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F');
}
