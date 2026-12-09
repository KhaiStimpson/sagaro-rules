using System.Text;
using System.Text.RegularExpressions;

namespace Sagaro.Rules.Core.Scoping;

/// <summary>
/// A path or name glob: <c>*</c> is any characters within one path segment, <c>**</c> (a whole segment) is any number
/// of folders, and <c>?</c> is one character. Matching ignores case and treats <c>\</c> as <c>/</c>.
/// </summary>
public sealed class Glob
{
    private readonly Regex _regex;

    private Glob(string pattern, Regex regex)
    {
        Pattern = pattern;
        _regex = regex;
    }

    public string Pattern { get; }

    /// <summary>Parses <paramref name="pattern"/>; on failure <paramref name="error"/> says why in plain words.</summary>
    public static bool TryParse(string pattern, out Glob? glob, out string? error)
    {
        glob = null;
        error = Validate(pattern);
        if (error is not null)
        {
            return false;
        }

        string p = pattern.Trim().Replace('\\', '/');
        StringBuilder regex = new("^");
        string[] segments = p.Split('/');
        for (int s = 0; s < segments.Length; s++)
        {
            string segment = segments[s];
            bool last = s == segments.Length - 1;
            if (segment == "**")
            {
                // "a/**" matches a and everything below it; "**/b" matches b at any depth.
                regex.Append(last ? (s == 0 ? ".*" : "(?:/.*)?") : (s == 0 ? "(?:.*/)?" : "(?:/.*)?/"));
                continue;
            }

            if (s > 0 && segments[s - 1] != "**")
            {
                regex.Append('/');
            }

            foreach (char c in segment)
            {
                regex.Append(c switch
                {
                    '*' => "[^/]*",
                    '?' => "[^/]",
                    _ => Regex.Escape(c.ToString()),
                });
            }
        }

        regex.Append('$');
        glob = new Glob(pattern, new Regex(regex.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
        return true;
    }

    public bool IsMatch(string path) => _regex.IsMatch(path.Replace('\\', '/'));

    private static string? Validate(string pattern)
    {
        string p = pattern.Trim().Replace('\\', '/');
        if (p.Length == 0)
        {
            return "it is empty";
        }

        if (p.StartsWith("/", StringComparison.Ordinal) || (p.Length > 1 && p[1] == ':'))
        {
            return "it is an absolute path";
        }

        if (p.IndexOfAny(['[', ']', '{', '}', '!']) >= 0)
        {
            return "[ ], { } and ! aren't supported";
        }

        foreach (string segment in p.Split('/'))
        {
            if (segment.Length == 0)
            {
                return "it has an empty folder name (//)";
            }

            if (segment == "..")
            {
                return "it goes up a folder (..)";
            }

            if (segment.Contains("**") && segment != "**")
            {
                return "** must be a whole folder name, like src/**/*.cs";
            }
        }

        return null;
    }
}
