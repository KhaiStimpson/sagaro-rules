using System.CommandLine;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Commands;

/// <summary><c>sagaro-rules list</c>: every rule in the repo, its rule packs and the user store, with its layer and whether it runs. No solution load.</summary>
internal static class ListCommand
{
    public static Command Create(CliEnvironment env)
    {
        Argument<string?> path = new("path") { Description = "A folder in the repo (default: the current folder).", Arity = ArgumentArity.ZeroOrOne };
        Option<string> format = CommandSupport.FormatOption("text", "json");
        Command command = new("list", "List every rule (repo, project, rule pack and user store layers), which layer it is at, and whether it runs or is shadowed.");
        command.Arguments.Add(path);
        command.Options.Add(format);
        command.SetAction((parse, _) => Task.FromResult(Run(env, parse.GetValue(path), parse.GetValue(format)!)));
        return command;
    }

    public static int Run(CliEnvironment env, string? path, string format)
    {
        RuleInventory inventory = RuleInventory.Scan(Path.GetFullPath(path ?? env.CurrentDirectory, env.CurrentDirectory), env.Store);
        if (format == "json")
        {
            CliJson.Write(env.Output, ToJson(inventory));
            return ExitCodes.Ok;
        }

        TextWriter o = env.Output;
        int active = inventory.Active.Count();
        int fromPacks = inventory.Active.Count(r => r.Rule.Pack is not null);
        int fromStore = inventory.Active.Count(r => r.Rule.IsFromStore);
        o.WriteLine(inventory.Rules.Count == 0
            ? "No rules yet." + (env.Store is null ? " (The user store is off.)" : "")
            : $"{active} of {inventory.Rules.Count} rules run ({(fromPacks > 0 ? $"{fromPacks} from rule packs, " : "")}{fromStore} from your user store{(env.Store is null ? ", which is off" : "")}).");
        if (inventory.Rules.Count > 0)
        {
            o.WriteLine();
        }

        foreach (InventoryRule entry in inventory.Rules)
        {
            Rule rule = entry.Rule;
            string status = entry.Status switch
            {
                InventoryStatus.Active => "runs",
                InventoryStatus.Shadowed => env.Paint("SHADOWED", ConsoleColor.Yellow) + $" by {entry.HiddenBy!.Id} ({inventory.Display(entry.HiddenBy)})",
                InventoryStatus.Duplicate => env.Paint("duplicate", ConsoleColor.Gray) + $" of {entry.HiddenBy!.Id} ({inventory.Display(entry.HiddenBy)})",
                InventoryStatus.Switch => entry.TurnsOn is { } on ? $"switches on {on.Id} ({inventory.Display(on)})" : env.Paint($"nothing to switch on: no restored project has {rule.Id}", ConsoleColor.Yellow),
                InventoryStatus.Disabled => env.Paint("disabled", ConsoleColor.Gray),
                InventoryStatus.Broken => env.Paint("broken", ConsoleColor.Red),
                _ => env.Paint("overridden", ConsoleColor.Gray) + " by a higher layer",
            };
            o.WriteLine($"{rule.Id}  {RuleLayers.ToLabel(rule.Layer),-20}  {rule.Severity,-7}  {rule.Title}");
            o.WriteLine($"        {status}; {inventory.AppliesTo(entry)}; {inventory.Display(rule)}");
        }

        foreach (RuleShadowing shadowing in inventory.Shadowed.Where(s => s.Kind == RuleShadowKind.SameId))
        {
            env.Error.WriteLine("Warning: " + Describe(inventory, shadowing));
        }

        foreach (RuleLoadError error in inventory.Errors)
        {
            env.Error.WriteLine($"{(error.IsWarning ? "Warning" : "Error")}: {inventory.DisplayPath(error.Path)}({error.Line}): {error.Message}");
        }

        if (env.Store is { } store && InstallLocalCommand.StaleWarning(store) is { } stale)
        {
            env.Error.WriteLine("Warning: " + stale);
        }

        return ExitCodes.Ok;
    }

    /// <summary>"SR4001 in .sagaro/rules/x.yaml shadows your store rule user store: global/rules/y.yaml ..."</summary>
    public static string Describe(RuleInventory inventory, RuleShadowing shadowing) =>
        $"{shadowing.By.Id} in {inventory.Display(shadowing.By)} shadows your store rule {inventory.Display(shadowing.Shadowed)}, so the store rule never runs in this repo. Give one of them another id.";

    public static object ToJson(RuleInventory inventory) => new
    {
        root = inventory.Root,
        repoKey = inventory.Repo?.Key,
        store = inventory.Store?.Home,
        rules = inventory.Rules.Select(r => new
        {
            id = r.Rule.Id,
            title = r.Rule.Title,
            severity = r.Rule.Severity,
            kind = r.Rule.Kind.ToString().ToLowerInvariant(),
            layer = RuleLayers.ToName(r.Rule.Layer),
            pack = r.Rule.Pack,
            path = r.Rule.Path,
            display = inventory.Display(r.Rule),
            appliesTo = inventory.AppliesTo(r),
            status = r.Status.ToString().ToLowerInvariant(),
            hiddenBy = r.HiddenBy?.Path,
            turnsOn = r.TurnsOn?.Path,
            message = r.Rule.Message,
            match = r.Rule.Matches.Count == 0 ? null : r.Rule.Matches,
            replace = r.Rule.Replace,
        }),
        warnings = inventory.Shadowed.Where(s => s.Kind == RuleShadowKind.SameId).Select(s => Describe(inventory, s)),
        errors = inventory.Errors.Select(e => new { path = e.Path, line = e.Line, severity = e.IsWarning ? "warning" : "error", message = e.Message }),
    };
}
