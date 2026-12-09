using System.Security.Cryptography;

namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>The App id and its private key, loaded once from <see cref="PrBotOptions"/>.</summary>
public sealed class GitHubAppCredentials : IDisposable
{
    public GitHubAppCredentials(string appId, RSA privateKey)
    {
        AppId = appId;
        PrivateKey = privateKey;
    }

    public string AppId { get; }

    public RSA PrivateKey { get; }

    /// <summary>Throws (a configuration bug) when the App id or key is missing or unreadable.</summary>
    public static GitHubAppCredentials FromOptions(PrBotOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.AppId))
        {
            throw new InvalidOperationException("PrBot:AppId is not set.");
        }

        string pem = !string.IsNullOrWhiteSpace(options.PrivateKeyPem)
            ? options.PrivateKeyPem
            : !string.IsNullOrWhiteSpace(options.PrivateKeyPath)
                ? File.ReadAllText(options.PrivateKeyPath)
                : throw new InvalidOperationException("Set PrBot:PrivateKeyPem or PrBot:PrivateKeyPath to the GitHub App's private key.");
        RSA key = RSA.Create();
        key.ImportFromPem(pem);
        return new GitHubAppCredentials(options.AppId, key);
    }

    public void Dispose() => PrivateKey.Dispose();
}
