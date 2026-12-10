using System.Security.Cryptography;
using System.Text;

namespace Sagaro.Rules.Core.Store;

/// <summary>
/// The key a repo's store rules are filed under (docs/store.md, "Repo key"): the normalized <c>origin</c> URL, so every
/// clone and worktree shares them, or <c>local/&lt;16 hex&gt;</c> from the root path for a repo without a remote.
/// </summary>
public static class RepoKey
{
    public const string LocalPrefix = "local/";

    /// <summary>
    /// <c>git@github.com:Owner/Repo.git</c>, <c>https://user@github.com/owner/repo</c> and
    /// <c>ssh://git@github.com:22/Owner/Repo</c> all become <c>github.com/owner/repo</c>; null for an empty or unusable URL.
    /// </summary>
    public static string? FromRemoteUrl(string? url)
    {
        string u = (url ?? "").Trim();
        if (u.Length == 0)
        {
            return null;
        }

        int scheme = u.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0)
        {
            u = u.Substring(scheme + 3);
        }
        else if (u.IndexOf(':') is int colon and > 0 && u.IndexOf('/') is int slash && (slash < 0 || colon < slash) && !(colon == 1 && char.IsLetter(u[0])))
        {
            // scp-like: user@host:path
            u = u.Substring(0, colon) + "/" + u.Substring(colon + 1);
        }
        else
        {
            // A local path used as a remote: not a stable identity.
            return null;
        }

        // Userinfo ends at an '@' before the first '/'. A URL's credential can itself hold a '/' (https://u:ab/cd@host/path),
        // so there the last '@' that still has a path after it ends the userinfo: a leaked token is worse than a key
        // misread from the rare '@' inside a path.
        int firstSlash = u.IndexOf('/');
        int at = u.IndexOf('@');
        bool hasUserInfo = at >= 0 && (firstSlash < 0 || at < firstSlash);
        int lastAt = u.LastIndexOf('@');
        if (scheme >= 0 && lastAt >= 0 && u.IndexOf('/', lastAt) > lastAt)
        {
            at = lastAt;
            hasUserInfo = true;
        }

        if (hasUserInfo)
        {
            u = u.Substring(at + 1);
            firstSlash = u.IndexOf('/');
        }

        string host = firstSlash < 0 ? u : u.Substring(0, firstSlash);
        string path = firstSlash < 0 ? "" : u.Substring(firstSlash + 1);
        int port = host.IndexOf(':');
        if (port >= 0)
        {
            host = host.Substring(0, port);
        }

        path = path.Replace('\\', '/').Trim('/');
        if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            path = path.Substring(0, path.Length - 4);
        }

        // Clean first, then drop empty and dot segments: cleaning can turn ".%." into "..".
        List<string> parts = [.. path.Split(['/'], StringSplitOptions.RemoveEmptyEntries).Select(Clean).Where(IsNamedSegment)];
        host = Clean(host);
        if (!IsNamedSegment(host) || parts.Count == 0)
        {
            return null;
        }

        string key = (host + "/" + string.Join("/", parts)).ToLowerInvariant();
        return IsValid(key) ? key : null;
    }

    /// <summary><c>local/</c> and the first 16 hex characters of the SHA-256 of the root path (lower case, forward slashes, no trailing slash).</summary>
    public static string ForLocalPath(string root)
    {
        string normalized = root.Replace('\\', '/').TrimEnd('/').ToLowerInvariant();
        using SHA256 sha = SHA256.Create();
        byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(normalized));
        StringBuilder hex = new(LocalPrefix);
        for (int i = 0; i < 8; i++)
        {
            hex.Append(hash[i].ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
        }

        return hex.ToString();
    }

    /// <summary>A friendly name: the last part of the key (<c>repo</c> for <c>github.com/owner/repo</c>).</summary>
    public static string NameOf(string key)
    {
        int slash = key.LastIndexOf('/');
        return slash >= 0 ? key.Substring(slash + 1) : key;
    }

    /// <summary>True for a key the tools could have made (safe to use as a relative folder path).</summary>
    public static bool IsValid(string? key) =>
        !string.IsNullOrWhiteSpace(key)
        && key!.Split('/').All(p => p.Length > 0 && p != "." && p != ".." && p.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or '~'));

    private static bool IsNamedSegment(string part) => part.Length > 0 && part != "." && part != "..";

    private static string Clean(string part) => new([.. part.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or '~')]);
}
