namespace Sagaro.Rules.Testing;

/// <summary>The fake repo every test works in: a repo root with one project, <c>src\Test</c>.</summary>
public static class TestPaths
{
    public const string RepoRoot = @"C:\repo\";

    public const string ProjectDirectory = @"C:\repo\src\Test\";

    public const string ProjectFile = ProjectDirectory + "Test.csproj";

    /// <summary>Repo-level rules (every project).</summary>
    public const string RepoRules = RepoRoot + @".sagaro\rules\";

    /// <summary>Project-level rules (overrides a repo rule with the same id).</summary>
    public const string ProjectRules = ProjectDirectory + @".sagaro\rules\";

    /// <summary>A user store (<c>~/.sagaro</c>) outside the repo.</summary>
    public const string StoreRoot = @"C:\Users\dev\.sagaro\";

    /// <summary>The NuGet package cache, where installed rule packs are.</summary>
    public const string PackageCache = @"C:\Users\dev\.nuget\packages\";
}
