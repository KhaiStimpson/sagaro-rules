namespace Sagaro.Rules.Core.Authoring;

/// <summary>
/// Where a rule file lives, and so how it ranks: a higher layer replaces a rule with the same id (docs/store.md).
/// Lowest to highest: <see cref="Global"/>, <see cref="UserRepo"/>, <see cref="UserProject"/> (the user store,
/// <c>~/.sagaro</c>), <see cref="Pack"/> (a NuGet package the repo references), then <see cref="Repo"/> and <see cref="Project"/> (<c>.sagaro/rules/</c> in the repo).
/// The numeric values are stable names, not the precedence: use <see cref="RuleLayers.Precedence"/>.
/// </summary>
public enum RuleLayer
{
    /// <summary>The repo root's <c>.sagaro/rules/</c>: applies to every project.</summary>
    Repo = 0,

    /// <summary>Next to the csproj: applies to that project only, and overrides a repo rule with the same id.</summary>
    Project = 1,

    /// <summary><c>~/.sagaro/global/rules/</c>: every repo the store knows.</summary>
    Global = 2,

    /// <summary><c>~/.sagaro/repos/&lt;key&gt;/rules/</c>: every project in one repo.</summary>
    UserRepo = 3,

    /// <summary><c>~/.sagaro/repos/&lt;key&gt;/projects/&lt;folder&gt;/rules/</c>: one project in one repo.</summary>
    UserProject = 4,

    /// <summary>A rule pack: a NuGet package of rule files (docs/packs.md). It applies to the projects that reference it.</summary>
    Pack = 5,
}
