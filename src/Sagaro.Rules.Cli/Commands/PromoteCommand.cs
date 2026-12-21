using System.CommandLine;
using Sagaro.Rules.Cli.Authoring;

namespace Sagaro.Rules.Cli.Commands;

/// <summary>
/// <c>sagaro-rules promote &lt;id&gt;</c>: moves a store rule into the repo (docs/store.md): a new id from
/// <c>SR0001</c>-<c>SR3999</c>, its examples run against the project, then the store copy removed. With <c>--pr</c>
/// the rule goes in a branch and PR instead (like the PR bot), and the store copy stays until the PR merges.
/// </summary>
internal static class PromoteCommand
{
    public static Command Create(CliEnvironment env)
    {
        Argument<string> id = new("id") { Description = "The store rule to promote, e.g. SR4001." };
        Argument<string?> path = CommandSupport.PathArgument();
        Option<string?> layer = new("--layer") { Description = "repo (every project; the default for global and user repo rules) or project (the default for a user project rule)." };
        layer.AcceptOnlyFromAmong("repo", "project");
        Option<string?> project = new("--project") { Description = "With --layer project: the .csproj (default: the user project rule's own project)." };
        Option<bool> pr = new("--pr") { Description = "Open a branch and PR with the rule (git and gh) instead of writing it into your checkout." };
        Option<string?> baseBranch = new("--base") { Description = "With --pr: the branch to target (default: origin's default branch)." };
        Command command = new("promote", "Move a rule from your user store into the repo (new id SR0001-SR3999, examples checked), or open a PR with it.");
        command.Arguments.Add(id);
        command.Arguments.Add(path);
        command.Options.Add(layer);
        command.Options.Add(project);
        command.Options.Add(pr);
        command.Options.Add(baseBranch);
        command.SetAction((parse, cancellationToken) => RulePromoter.PromoteAsync(
            env,
            new PromoteRequest(parse.GetValue(id)!, parse.GetValue(path), parse.GetValue(layer) is { } named ? CommandSupport.ParseLayer(named) : null, parse.GetValue(project), parse.GetValue(pr), parse.GetValue(baseBranch)),
            cancellationToken));
        return command;
    }
}
