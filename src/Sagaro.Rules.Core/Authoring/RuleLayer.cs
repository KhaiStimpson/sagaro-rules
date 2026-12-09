namespace Sagaro.Rules.Core.Authoring;

/// <summary>Which <c>.sagaro/rules/</c> folder a new rule goes in.</summary>
public enum RuleLayer
{
    /// <summary>The repo root: applies to every project.</summary>
    Repo,

    /// <summary>Next to the csproj: applies to that project only, and overrides a repo rule with the same id.</summary>
    Project,
}
