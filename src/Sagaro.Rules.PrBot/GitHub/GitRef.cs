namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>A branch name and the commit it points at.</summary>
public sealed record GitRef(string Name, string Sha);
