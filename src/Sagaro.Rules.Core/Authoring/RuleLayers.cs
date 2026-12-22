namespace Sagaro.Rules.Core.Authoring;

/// <summary>Precedence, names and id ranges of the <see cref="RuleLayer"/>s.</summary>
public static class RuleLayers
{
    /// <summary>Every layer, lowest precedence first.</summary>
    public static IReadOnlyList<RuleLayer> All { get; } = [RuleLayer.Global, RuleLayer.UserRepo, RuleLayer.UserProject, RuleLayer.Pack, RuleLayer.Repo, RuleLayer.Project];

    /// <summary>The layers a rule can be written to: all but <see cref="RuleLayer.Pack"/>, whose files belong to the package.</summary>
    public static IReadOnlyList<RuleLayer> Writable { get; } = [.. All.Where(l => l != RuleLayer.Pack)];

    /// <summary>0 (global) to 5 (project): a higher number wins for the same id.</summary>
    public static int Precedence(RuleLayer layer) => layer switch
    {
        RuleLayer.Global => 0,
        RuleLayer.UserRepo => 1,
        RuleLayer.UserProject => 2,
        RuleLayer.Pack => 3,
        RuleLayer.Repo => 4,
        _ => 5,
    };

    /// <summary>True for the three layers in the user store (<c>~/.sagaro</c>).</summary>
    public static bool IsStore(RuleLayer layer) => layer is RuleLayer.Global or RuleLayer.UserRepo or RuleLayer.UserProject;

    /// <summary>True for layers scoped to one project (project and user project).</summary>
    public static bool IsProjectLayer(RuleLayer layer) => layer is RuleLayer.Project or RuleLayer.UserProject;

    /// <summary>The protocol and metadata name: <c>global</c>, <c>userRepo</c>, <c>userProject</c>, <c>pack</c>, <c>repo</c>, <c>project</c>.</summary>
    public static string ToName(RuleLayer layer) => layer switch
    {
        RuleLayer.Global => "global",
        RuleLayer.UserRepo => "userRepo",
        RuleLayer.UserProject => "userProject",
        RuleLayer.Pack => "pack",
        RuleLayer.Project => "project",
        _ => "repo",
    };

    /// <summary>A short label for people: <c>global (store)</c>, <c>user repo (store)</c>, <c>repo</c>, ...</summary>
    public static string ToLabel(RuleLayer layer) => layer switch
    {
        RuleLayer.Global => "global (store)",
        RuleLayer.UserRepo => "user repo (store)",
        RuleLayer.UserProject => "user project (store)",
        RuleLayer.Pack => "pack",
        RuleLayer.Project => "project",
        _ => "repo",
    };

    /// <summary>Parses a protocol, metadata or command-line name (any case; <c>user-repo</c>, <c>userRepo</c> and <c>user_repo</c> all work).</summary>
    public static bool TryParse(string? name, out RuleLayer layer)
    {
        layer = RuleLayer.Repo;
        string n = (name ?? "").Trim().Replace("-", "").Replace("_", "").ToLowerInvariant();
        switch (n)
        {
            case "global":
                layer = RuleLayer.Global;
                return true;
            case "userrepo":
                layer = RuleLayer.UserRepo;
                return true;
            case "userproject":
                layer = RuleLayer.UserProject;
                return true;
            case "pack":
                layer = RuleLayer.Pack;
                return true;
            case "repo":
                layer = RuleLayer.Repo;
                return true;
            case "project":
                layer = RuleLayer.Project;
                return true;
            default:
                return false;
        }
    }
}
