using System.CommandLine;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sagaro.Rules.Cli.Hooks;
using Sagaro.Rules.Cli.Mcp;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Store;

namespace Sagaro.Rules.Cli.Commands;

/// <summary>
/// <c>sagaro-rules hook &lt;event&gt;</c>: Claude Code's hooks (docs/claude-code.md). Each reads the hook's JSON on stdin and the
/// user's settings, and prints the hook's JSON answer, or nothing when it has nothing to say or is switched off. A hook
/// never fails Claude's action because of its own problem: errors are reported, then it gets out of the way.
/// </summary>
internal static class HookCommand
{
    public static Command Create(CliEnvironment env, Func<TextReader>? input = null)
    {
        Command command = new("hook", "Claude Code hooks: session-start, pre-pr, silencing, post-edit (hook JSON on stdin, answer on stdout).");
        foreach ((string name, string description) in new[]
        {
            ("session-start", "SessionStart: add a summary of the active rules to the session (claude.rules: sessionStart)."),
            ("pre-pr", "PreToolUse: check the PR's changes before gh pr create or a PR-creation tool (claude.prePr)."),
            ("silencing", "PreToolUse: ask the user before an edit silences an SR rule (claude.silencing)."),
            ("post-edit", "PostToolUse: check an edited .cs file through the running MCP server (claude.postEdit)."),
        })
        {
            Command sub = new(name, description);
            sub.SetAction(async (_, cancellationToken) =>
            {
                string text = await (input?.Invoke() ?? Console.In).ReadToEndAsync(cancellationToken);
                JsonObject hook = (string.IsNullOrWhiteSpace(text) ? null : TryParse(text)) ?? [];
                JsonObject? answer = await RunAsync(env, name, hook, cancellationToken);
                if (answer is not null)
                {
                    await env.Output.WriteLineAsync(answer.ToJsonString());
                }

                return ExitCodes.Ok;
            });
            command.Subcommands.Add(sub);
        }

        return command;
    }

    /// <summary>The answer for one hook event, or null for "nothing to add".</summary>
    public static Task<JsonObject?> RunAsync(CliEnvironment env, string name, JsonObject hook, CancellationToken cancellationToken) =>
        RunAsync(env, name, hook, PrePrHook.Deadline, cancellationToken);

    /// <summary>The answer for one hook event, with pre-pr given <paramref name="prePrDeadline"/> in all.</summary>
    internal static async Task<JsonObject?> RunAsync(CliEnvironment env, string name, JsonObject hook, TimeSpan prePrDeadline, CancellationToken cancellationToken)
    {
        if (name == "pre-pr" && !PrePrHook.IsPullRequestCreation(hook))
        {
            return null; // most Bash calls: answer before any git call or settings read
        }

        string directory = hook["cwd"]?.GetValue<string>() is { Length: > 0 } cwd && Directory.Exists(cwd) ? cwd : env.CurrentDirectory;
        RepoIdentity repo = RepoIdentity.Resolve(directory);
        StoreSettings settings = env.StoreHome is null ? StoreSettings.Defaults : new UserStore(env.StoreHome).SettingsFor(repo.Key);
        try
        {
            return name switch
            {
                "session-start" => SessionStart(env, settings, directory),
                "pre-pr" => await PrePrHook.CheckAsync(env, settings, repo, directory, hook, prePrDeadline, cancellationToken),
                "silencing" => settings.SilencingAsk ? SilencingDetector.Check(directory, hook) : null,
                "post-edit" => settings.PostEdit ? await PostEditAsync(repo, directory, hook, cancellationToken) : null,
                _ => null,
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException)
        {
            await env.Error.WriteLineAsync($"sagaro-rules hook {name}: {e.Message}");
            return null;
        }
    }

    private static JsonObject? SessionStart(CliEnvironment env, StoreSettings settings, string directory)
    {
        if (settings.ClaudeRules != "sessionStart")
        {
            return null;
        }

        RuleInventory inventory = RuleInventory.Scan(directory, env.Store);
        if (!inventory.Active.Any())
        {
            return null;
        }

        return HookAnswer.Specific("SessionStart", new JsonObject { ["additionalContext"] = RulesSummary.Render(inventory) });
    }

    private static async Task<JsonObject?> PostEditAsync(RepoIdentity repo, string directory, JsonObject hook, CancellationToken cancellationToken)
    {
        string? file = hook["tool_input"]?["file_path"]?.GetValue<string>();
        if (file is null || !file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string path = Path.GetFullPath(file, directory);
        JsonObject? warm = (await HookPipe.AskAsync(repo.Root, new JsonObject { ["files"] = new JsonArray(path), ["ifReady"] = true }, TimeSpan.FromSeconds(15), cancellationToken)).Answer;
        if (warm?["ok"]?.GetValue<bool>() != true || warm["report"].Deserialize<HookReport>(CliJson.Options) is not { } report || report.Findings.Count == 0)
        {
            return null; // no warm server (or nothing found): stay quiet and cheap
        }

        return HookAnswer.Specific("PostToolUse", new JsonObject
        {
            ["additionalContext"] = $"Sagaro Rules found {report.Findings.Count} rule violation{(report.Findings.Count == 1 ? "" : "s")} in {Path.GetFileName(path)} after this edit:\n{report.Listing(directory)}",
        });
    }

    private static JsonObject? TryParse(string text)
    {
        try
        {
            return JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
