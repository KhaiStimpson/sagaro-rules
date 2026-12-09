using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Sagaro.Rules.PrBot.GitHub;

namespace Sagaro.Rules.PrBot.Tests.GitHub;

public sealed class GitHubAppJwtTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private readonly RSA _key = RSA.Create(2048);

    public void Dispose() => _key.Dispose();

    [Fact]
    public void Given_an_app_key_When_a_jwt_is_created_Then_the_header_says_rs256_jwt()
    {
        string jwt = GitHubAppJwt.Create("1012345", _key, Now);

        Encoding.UTF8.GetString(Base64Url.DecodeFromChars(jwt.Split('.')[0])).ShouldBe("""{"alg":"RS256","typ":"JWT"}""");
    }

    [Fact]
    public void Given_an_app_key_When_a_jwt_is_created_Then_it_is_issued_by_the_app_a_minute_early_for_nine_minutes()
    {
        string jwt = GitHubAppJwt.Create("1012345", _key, Now);

        using JsonDocument claims = JsonDocument.Parse(Base64Url.DecodeFromChars(jwt.Split('.')[1]));
        (claims.RootElement.GetProperty("iss").GetString(), claims.RootElement.GetProperty("iat").GetInt64(), claims.RootElement.GetProperty("exp").GetInt64())
            .ShouldBe(("1012345", Now.AddSeconds(-60).ToUnixTimeSeconds(), Now.AddMinutes(9).ToUnixTimeSeconds()));
    }

    [Fact]
    public void Given_an_app_key_When_a_jwt_is_created_Then_its_signature_verifies_with_the_public_key()
    {
        string jwt = GitHubAppJwt.Create("1012345", _key, Now);

        string[] parts = jwt.Split('.');
        using RSA publicKey = RSA.Create(_key.ExportParameters(includePrivateParameters: false));
        publicKey.VerifyData(Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]), Base64Url.DecodeFromChars(parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .ShouldBeTrue();
    }

    [Fact]
    public void Given_a_pem_private_key_in_options_When_credentials_load_Then_the_key_signs_jwts()
    {
        PrBotOptions options = new() { AppId = "1012345", PrivateKeyPem = _key.ExportRSAPrivateKeyPem() };

        using GitHubAppCredentials credentials = GitHubAppCredentials.FromOptions(options);

        GitHubAppJwt.Create(credentials.AppId, credentials.PrivateKey, Now).Split('.').Length.ShouldBe(3);
    }
}
