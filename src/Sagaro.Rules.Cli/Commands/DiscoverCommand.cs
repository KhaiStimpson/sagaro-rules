using System.CommandLine;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Authoring;
using Sagaro.Rules.Cli.Discovery;
using Sagaro.Rules.Cli.Serve.Protocol;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Discovery;

namespace Sagaro.Rules.Cli.Commands;

/// <summary><c>sagaro-rules discover</c>: rules the code already implies; <c>--dismiss</c> or <c>--accept</c> one.</summary>
internal static class DiscoverCommand
{
    public static Command Create(CliEnvironment env)
    {
        Argument<string?> path = CommandSupport.PathArgument();
        Option<string> format = CommandSupport.FormatOption("text", "markdown", "json");
        Option<string?> dismiss = new("--dismiss") { Description = "Dismiss the suggestion with this id (written to .sagaro/dismissed.yaml) so it isn't suggested again." };
        Option<string?> reason = new("--reason") { Description = "With --dismiss: why, kept in the file for reviewers." };
        Option<string?> accept = new("--accept") { Description = "Write the suggestion with this id as a rule file (next free id)." };
        Option<string> layer = CommandSupport.LayerOption("With --accept: where the rule goes. repo (every project) or project (the project the evidence is in), or a layer of your user store: global, user-repo, user-project.");
        Option<bool> storeDismiss = new("--store") { Description = "With --dismiss: write it to your user store (~/.sagaro/repos/<key>/dismissed.yaml) instead of the repo." };
        Option<bool> includeDismissed = new("--include-dismissed") { Description = "Also list suggestions in .sagaro/dismissed.yaml." };

        Command command = new("discover", "Suggest rules your code already follows: unused wrappers, inconsistencies, layer leaks.");
        command.Arguments.Add(path);
        command.Options.Add(format);
        command.Options.Add(dismiss);
        command.Options.Add(reason);
        command.Options.Add(accept);
        command.Options.Add(layer);
        command.Options.Add(includeDismissed);
        command.Options.Add(storeDismiss);
        command.SetAction((parse, cancellationToken) => RunAsync(
            env,
            parse.GetValue(path),
            parse.GetValue(format)!,
            new Choice(parse.GetValue(dismiss), parse.GetValue(reason), parse.GetValue(accept), CommandSupport.ParseLayer(parse.GetValue(layer)), parse.GetValue(includeDismissed), parse.GetValue(storeDismiss)),
            cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(CliEnvironment env, string? path, string format, Choice choice, CancellationToken cancellationToken)
    {
        if (choice.Dismiss is not null && choice.Accept is not null)
        {
            await env.Error.WriteLineAsync("Use --dismiss or --accept, not both.").ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        (LoadedWorkspace? workspace, int exitCode) = await CommandSupport.LoadAsync(env, path, cancellationToken).ConfigureAwait(false);
        if (workspace is null)
        {
            return exitCode;
        }

        using (workspace)
        {
            bool all = choice.IncludeDismissed || choice.Dismiss is not null || choice.Accept is not null;
            IReadOnlyList<Suggestion> suggestions = await DiscoveryService.RunAsync(workspace, workspace.Solution, all, cancellationToken).ConfigureAwait(false);
            if (choice.Dismiss is { } dismissId)
            {
                return await DismissAsync(env, workspace, suggestions, dismissId, choice.Reason, choice.Store).ConfigureAwait(false);
            }

            if (choice.Accept is { } acceptId)
            {
                return await AcceptAsync(env, workspace, suggestions, acceptId, choice.Layer).ConfigureAwait(false);
            }

            IReadOnlySet<string> dismissed = DiscoveryService.Dismissed(workspace);
            switch (format)
            {
                case "json":
                    CliJson.Write(env.Output, new DiscoverResult { Suggestions = [.. suggestions.Select(s => ProtocolMapper.FromSuggestion(s, dismissed.Contains(s.Id))).OfType<SuggestionDto>()] });
                    break;
                case "markdown":
                    await env.Output.WriteAsync(DiscoveryReport.ToMarkdown(suggestions, workspace.Root)).ConfigureAwait(false);
                    break;
                default:
                    await env.Output.WriteAsync(DiscoveryReport.ToText(suggestions, workspace.Root)).ConfigureAwait(false);
                    if (suggestions.Count > 0)
                    {
                        await env.Output.WriteLineAsync("\nAccept one with: sagaro-rules discover --accept <id> [--layer project|user-repo|global]. Hide one with: sagaro-rules discover --dismiss <id> --reason \"...\".").ConfigureAwait(false);
                    }

                    break;
            }

            return ExitCodes.Ok;
        }
    }

    private static async Task<int> DismissAsync(CliEnvironment env, LoadedWorkspace workspace, IReadOnlyList<Suggestion> suggestions, string id, string? reason, bool store)
    {
        if (store && workspace.Rules.Store is null)
        {
            await env.Error.WriteLineAsync("--store needs the user rule store, and it is switched off (--no-store, SAGARO_NO_STORE or store.enabled: false).").ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        if (suggestions.FirstOrDefault(s => s.Id == id) is not { } suggestion)
        {
            await env.Error.WriteLineAsync($"There's no suggestion with id {id}. Run sagaro-rules discover to list them.").ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        if (store && workspace.Rules.KnownRepo() is { KeyKnown: false })
        {
            await env.Error.WriteLineAsync(RepoIdentity.UnknownKeyMessage).ConfigureAwait(false);
            return ExitCodes.Failed;
        }

        string file = store ? DiscoveryService.DismissInStore(workspace, suggestion, reason) : DiscoveryService.Dismiss(workspace.Root, suggestion, reason);
        await env.Output.WriteLineAsync($"Dismissed \"{suggestion.Title}\": discover won't suggest it again ({(store ? "user store: " + CommandSupport.StoreRelative(workspace, file) : RepoPath.Relative(workspace.Root, file))}).").ConfigureAwait(false);
        return ExitCodes.Ok;
    }

    private static async Task<int> AcceptAsync(CliEnvironment env, LoadedWorkspace workspace, IReadOnlyList<Suggestion> suggestions, string id, RuleLayer layer)
    {
        if (suggestions.FirstOrDefault(s => s.Id == id) is not { } suggestion)
        {
            await env.Error.WriteLineAsync($"There's no suggestion with id {id}. Run sagaro-rules discover to list them.").ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        if (suggestion.Draft is not { } draft)
        {
            await env.Error.WriteLineAsync($"\"{suggestion.Title}\" is a code change, not a rule: {suggestion.Explanation}").ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        Project? project = RuleLayers.IsProjectLayer(layer) ? DiscoveryService.ProjectOf(workspace, workspace.Solution, suggestion) : null;
        RuleCreation created = RuleCreator.Create(draft, layer, project?.FilePath, workspace.Root, workspace.Projects, dryRun: false, workspace.Rules);
        if (created.Error is not null)
        {
            await env.Error.WriteLineAsync(created.Error).ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        await env.Output.WriteLineAsync($"Created {created.Id} in {CommandSupport.Describe(workspace, created.Path, created.Layer)}. Run sagaro-rules test to check it.").ConfigureAwait(false);
        return ExitCodes.Ok;
    }

    private sealed record Choice(string? Dismiss, string? Reason, string? Accept, RuleLayer Layer, bool IncludeDismissed, bool Store);
}
