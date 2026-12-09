namespace Sagaro.Rules.PrBot.GitHub;

/// <summary>A file's text at a ref; <see cref="Sha"/> is the blob sha.</summary>
public sealed record RepoFile(string Path, string Text, string Sha);
