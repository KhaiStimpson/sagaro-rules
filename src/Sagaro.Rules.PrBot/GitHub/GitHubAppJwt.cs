using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>
/// The JWT a GitHub App signs (RS256) to ask for installation tokens: issued a minute in the past to allow for clock
/// drift, valid for nine minutes (GitHub's limit is ten).
/// </summary>
public static class GitHubAppJwt
{
    public static string Create(string appId, RSA privateKey, DateTimeOffset now)
    {
        string header = Encode("""{"alg":"RS256","typ":"JWT"}""");
        string payload = Encode(string.Format(
            CultureInfo.InvariantCulture,
            """{{"iat":{0},"exp":{1},"iss":"{2}"}}""",
            now.AddSeconds(-60).ToUnixTimeSeconds(),
            now.AddMinutes(9).ToUnixTimeSeconds(),
            appId));
        string signingInput = header + "." + payload;
        byte[] signature = privateKey.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return signingInput + "." + Base64Url.EncodeToString(signature);
    }

    private static string Encode(string json) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(json));
}
