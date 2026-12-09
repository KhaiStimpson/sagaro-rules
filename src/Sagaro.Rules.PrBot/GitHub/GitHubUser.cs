namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>A GitHub account; <see cref="Type"/> is <c>User</c>, <c>Bot</c> or <c>Organization</c>.</summary>
public sealed record GitHubUser(string Login, string Type)
{
    public bool IsBot => string.Equals(Type, "Bot", StringComparison.OrdinalIgnoreCase)
        || Login.EndsWith("[bot]", StringComparison.OrdinalIgnoreCase);
}
