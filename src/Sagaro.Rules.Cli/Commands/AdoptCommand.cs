using System.CommandLine;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Commands;

/// <summary>
/// <c>sagaro-rules adopt</c>: copies the repo's rules into the user store (docs/store.md), by default the global layer so
/// they follow you to other repos, each with a store id (<c>SR4000</c>-<c>SR4999</c>). In this repo the copies are
/// duplicates of the repo's rules and are skipped.
/// </summary>
internal static class AdoptCommand
{
    public static Command Create(CliEnvironment env)
    {
        Argument<string?> path = new("path") { Description = "A folder in the repo (default: the current folder).", Arity = ArgumentArity.ZeroOrOne };
        Option<string> layer = new("--layer") { Description = "global (every repo; the default) or user-repo (this repo's store, e.g. to keep rules a branch is about to drop).", DefaultValueFactory = _ => "global" };
        layer.AcceptOnlyFromAmong("global", "user-repo");
        Option<string[]> rules = new("--rule") { Description = "Only these ids (any in-repo layer). Default: every repo-layer rule.", AllowMultipleArgumentsPerToken = true };
        Option<bool> keepIds = new("--keep-ids") { Description = "Keep the repo's ids instead of taking store ids (SR4000-SR4999)." };
        Command command = new("adopt", "Copy the repo's rules into your user store (global by default) so they follow you to other repos.");
        command.Arguments.Add(path);
        command.Options.Add(layer);
        command.Options.Add(rules);
        command.Options.Add(keepIds);
        command.SetAction((parse, _) => Task.FromResult(Run(env, parse.GetValue(path), CommandSupport.ParseLayer(parse.GetValue(layer)), parse.GetValue(rules) ?? [], parse.GetValue(keepIds))));
        return command;
    }

    private static int Run(CliEnvironment env, string? path, RuleLayer layer, string[] ids, bool keepIds)
    {
        if (env.Store is not { } store)
        {
            env.Error.WriteLine("adopt copies rules into the user store, and the store is switched off (--no-store, SAGARO_NO_STORE or store.enabled: false).");
            return ExitCodes.UsageError;
        }

        RuleInventory inventory = RuleInventory.Scan(Path.GetFullPath(path ?? env.CurrentDirectory, env.CurrentDirectory), store);
        HashSet<string> wanted = new(ids.Select(RuleIds.Normalize), StringComparer.Ordinal);
        List<Rule> candidates = [.. inventory.Rules
            .Select(r => r.Rule)
            .Where(r => !r.IsFromStore && (wanted.Count > 0 ? wanted.Contains(r.Id) : r.Layer == RuleLayer.Repo))
            .DistinctBy(r => r.Path, StringComparer.OrdinalIgnoreCase)];
        foreach (string missing in wanted.Where(w => candidates.All(c => c.Id != w)))
        {
            env.Error.WriteLine($"The repo has no rule {missing}.");
            return ExitCodes.UsageError;
        }

        if (candidates.Count == 0)
        {
            env.Output.WriteLine("The repo has no repo-layer rules to adopt. Name project rules with --rule <id>.");
            return ExitCodes.Ok;
        }

        if (layer != RuleLayer.Global && !inventory.Repo!.KeyKnown)
        {
            env.Error.WriteLine(RepoIdentity.UnknownKeyMessage);
            return ExitCodes.Failed;
        }

        string folder = store.Layout.RulesFolder(layer, inventory.Repo!.Key, null);
        List<string> taken = [.. store.AllStoreIds(), .. inventory.Rules.Select(r => r.Rule.Id)];
        HashSet<string> already = new(StringComparer.Ordinal);
        Dictionary<string, string> idsInFolder = new(StringComparer.Ordinal);
        foreach (string existing in Directory.Exists(folder) ? Directory.GetFiles(folder).Where(RuleLoader.IsYaml) : [])
        {
            if (RuleParser.Parse(existing, File.ReadAllText(existing)).Rule is { } stored)
            {
                already.Add(RuleLoader.DefinitionKey(stored));
                idsInFolder.TryAdd(RuleIds.Normalize(stored.Id), existing);
            }
        }

        // Plan every copy first, so a clash refuses the whole adopt instead of leaving half of it written.
        List<(Rule Source, Rule Copy, string File)> planned = [];
        foreach (Rule source in candidates.OrderBy(r => r.Id, StringComparer.Ordinal))
        {
            Rule copy = RuleParser.Parse(source.Path, File.ReadAllText(source.Path)).Rule!;
            if (!already.Add(RuleLoader.DefinitionKey(copy)))
            {
                env.Output.WriteLine($"  {source.Id}  already in your store ({RuleLayers.ToLabel(layer)}); skipped.");
                continue;
            }

            string newId = keepIds ? RuleIds.Normalize(source.Id) : RuleFilePlacement.NextFreeId(taken, layer);
            if (keepIds && idsInFolder.TryGetValue(newId, out string? clash))
            {
                env.Error.WriteLine($"Your store's {RuleLayers.ToLabel(layer)} layer already has a different rule {newId} (user store: {Path.GetRelativePath(store.Home, clash).Replace('\\', '/')}). Nothing was adopted. Drop --keep-ids to take a new store id, or remove that file first.");
                return ExitCodes.UsageError;
            }

            taken.Add(newId);
            copy.Id = newId;
            planned.Add((source, copy, Path.Combine(folder, RuleFilePlacement.FileName(newId, copy.Title.Length > 0 ? copy.Title : newId))));
        }

        foreach ((Rule source, Rule copy, string file) in planned)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(file, RuleFileWriter.Render(copy, $"# Adopted from {inventory.Repo.Key} {source.Id} ({RepoPath.Relative(inventory.Root, source.Path)})"));
            env.Output.WriteLine($"  {source.Id} -> {copy.Id}  {copy.Title}  (user store: {Path.GetRelativePath(store.Home, file).Replace('\\', '/')})");
        }

        int adopted = planned.Count;
        store.Remember(inventory.Repo);
        env.Output.WriteLine(adopted == 0
            ? "Nothing new to adopt."
            : $"Adopted {adopted} {(adopted == 1 ? "rule" : "rules")} into your store's {RuleLayers.ToLabel(layer)} layer. In this repo they duplicate the repo's own rules and are skipped.");
        return ExitCodes.Ok;
    }
}
