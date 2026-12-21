using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Sagaro.Rules.Core.Text;

/// <summary>
/// The hash behind baseline fingerprints, suggestion ids and local repo keys. Saved files hold its output, so a change
/// here orphans them.
/// </summary>
internal static class HashPrefix
{
    /// <summary>The first <paramref name="bytes"/> bytes of the SHA-256 of <paramref name="text"/> (UTF-8), in lower-case hex.</summary>
    public static string Of(string text, int bytes)
    {
        using SHA256 sha = SHA256.Create();
        byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
        return string.Concat(hash.Take(bytes).Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));
    }
}
