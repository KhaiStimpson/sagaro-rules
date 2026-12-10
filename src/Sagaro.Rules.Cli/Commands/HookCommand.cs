using System.CommandLine;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Sagaro.Rules.Cli.Git;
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
internal static partial class HookCommand
{
    /// <summary>The pre-pr hook's <c>timeout</c> in extensions/claude/hooks/hooks.json: Claude Code kills the hook after it.</summary>
    public const int PrePrHookTimeoutSeconds = 180;

    /// <summary>
    /// How long pre-pr may take in all (git, the warm server or a fresh check), safely under
    /// <see cref="PrePrHookTimeoutSeconds"/>: a killed hook doesn't block, so the hook has to answer itself in time.
    /// </summary>
    public static readonly TimeSpan PrePrDeadline = TimeSpan.FromSeconds(PrePrHookTimeoutSeconds - 30);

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
                string text = await (input?.Invoke() ?? Console.In).ReadToEndAsync(cancellationToken).ConfigureAwait(false);
                JsonObject hook = (string.IsNullOrWhiteSpace(text) ? null : TryParse(text)) ?? [];
                JsonObject? answer = await RunAsync(env, name, hook, cancellationToken).ConfigureAwait(false);
                if (answer is not null)
                {
                    await env.Output.WriteLineAsync(answer.ToJsonString()).ConfigureAwait(false);
                }

                return ExitCodes.Ok;
            });
            command.Subcommands.Add(sub);
        }

        return command;
    }

    /// <summary>The answer for one hook event, or null for "nothing to add".</summary>
    public static Task<JsonObject?> RunAsync(CliEnvironment env, string name, JsonObject hook, CancellationToken cancellationToken) =>
        RunAsync(env, name, hook, PrePrDeadline, cancellationToken);

    /// <summary>The answer for one hook event, with pre-pr given <paramref name="prePrDeadline"/> in all.</summary>
    internal static async Task<JsonObject?> RunAsync(CliEnvironment env, string name, JsonObject hook, TimeSpan prePrDeadline, CancellationToken cancellationToken)
    {
        if (name == "pre-pr" && !IsPullRequestCreation(hook))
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
                "pre-pr" => await PrePrAsync(env, settings, repo, directory, hook, prePrDeadline, cancellationToken).ConfigureAwait(false),
                "silencing" => settings.SilencingAsk ? Silencing(directory, hook) : null,
                "post-edit" => settings.PostEdit ? await PostEditAsync(repo, directory, hook, cancellationToken).ConfigureAwait(false) : null,
                _ => null,
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException)
        {
            await env.Error.WriteLineAsync($"sagaro-rules hook {name}: {e.Message}").ConfigureAwait(false);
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

        return Specific("SessionStart", new JsonObject { ["additionalContext"] = RulesSummary.Render(inventory) });
    }

    // ---- pre-PR --------------------------------------------------------------------------------------------------

    /// <summary>
    /// True for a PR being created: <c>gh pr create</c> in a shell command (Claude Code's Bash tool, or its PowerShell tool
    /// on Windows), or a PR-creation tool (any MCP server).
    /// </summary>
    public static bool IsPullRequestCreation(JsonObject hook)
    {
        string tool = hook["tool_name"]?.GetValue<string>() ?? "";
        if (tool is "Bash" or "PowerShell")
        {
            return GhPrCreate().IsMatch(hook["tool_input"]?["command"]?.GetValue<string>() ?? "");
        }

        return PrTool().IsMatch(tool);
    }

    private static async Task<JsonObject?> PrePrAsync(CliEnvironment env, StoreSettings settings, RepoIdentity repo, string directory, JsonObject hook, TimeSpan deadline, CancellationToken cancellationToken)
    {
        string mode = settings.PrePr;
        if (mode == "off" || !IsPullRequestCreation(hook))
        {
            return null;
        }

        using CancellationTokenSource timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timer.CancelAfter(deadline);
        string baseRef = "the base branch";
        HookReport? report;
        string? error;
        try
        {
            baseRef = await BaseRefAsync(directory, hook, timer.Token).WaitAsync(timer.Token).ConfigureAwait(false);
            (report, error) = await CheckChangesAsync(env, repo, directory, baseRef, deadline, timer.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (timer.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            (report, error) = (null, null);
        }

        if (report is null && error is null)
        {
            return Unfinished(mode, baseRef, deadline);
        }

        if (report is null)
        {
            return new JsonObject { ["systemMessage"] = $"Sagaro Rules couldn't check this PR's changes: {error}" };
        }

        int errors = report.Findings.Count(f => f.Severity == "error");
        bool block = (mode == "blockErrors" && errors > 0) || (mode == "blockNew" && report.Findings.Count > 0);
        string listing = Listing(report, directory);
        string headline = report.Findings.Count == 0
            ? $"Sagaro Rules: no rule violations in the changes since {baseRef}."
            : $"Sagaro Rules: {report.Findings.Count} rule violation{(report.Findings.Count == 1 ? "" : "s")} in the changes since {baseRef}{(errors > 0 ? $" ({errors} error{(errors == 1 ? "" : "s")})" : "")}.";
        if (block)
        {
            string why = mode == "blockErrors" ? "error findings block PRs here (claude.prePr: blockErrors)" : "new findings block PRs here (claude.prePr: blockNew)";
            return new JsonObject
            {
                ["systemMessage"] = headline + " The PR wasn't created: " + why + ".",
                ["hookSpecificOutput"] = new JsonObject
                {
                    ["hookEventName"] = "PreToolUse",
                    ["permissionDecision"] = "deny",
                    ["permissionDecisionReason"] = $"{headline} The PR wasn't created because {why}. Fix them (the check tool re-checks), then create the PR again. Don't silence the rules.\n{listing}",
                },
            };
        }

        JsonObject answer = new() { ["systemMessage"] = report.Findings.Count == 0 ? headline : headline + "\n" + listing };
        if (report.Findings.Count > 0)
        {
            answer["hookSpecificOutput"] = new JsonObject
            {
                ["hookEventName"] = "PreToolUse",
                ["additionalContext"] = $"{headline} (Report only: the PR is created anyway; tell the user, and offer to fix them.)\n{listing}",
            };
        }

        return answer;
    }

    /// <summary>The answer when the check didn't finish by the deadline: a blocking mode denies the PR, report mode says so.</summary>
    private static JsonObject Unfinished(string mode, string baseRef, TimeSpan deadline)
    {
        string what = $"Sagaro Rules couldn't finish checking the changes since {baseRef} within {deadline.TotalSeconds:0} seconds";
        if (mode is "blockErrors" or "blockNew")
        {
            return new JsonObject
            {
                ["systemMessage"] = $"{what}. The PR wasn't created: PRs are only created after the check here (claude.prePr: {mode}).",
                ["hookSpecificOutput"] = new JsonObject
                {
                    ["hookEventName"] = "PreToolUse",
                    ["permissionDecision"] = "deny",
                    ["permissionDecisionReason"] = $"{what}, so the PR wasn't created (claude.prePr: {mode}). "
                        + $"Run the check tool with changedSince: {baseRef} (the MCP server keeps the solution loaded, so the next try is fast), fix what it finds, then create the PR again. "
                        + "If the check can't finish, tell the user; they can switch to report mode with: sagaro-rules config set claude.prePr report",
                },
            };
        }

        return new JsonObject { ["systemMessage"] = $"{what}, so the PR is created unchecked. Run the check tool (or sagaro-rules check --changed-since {baseRef}) to see the findings." };
    }

    /// <summary>
    /// The check, through the warm MCP server when one is listening, else a fresh <c>check</c> (loads the solution). A
    /// server that took the request but didn't answer in time isn't retried with a fresh check: that would only be slower.
    /// (null, null) means the deadline passed.
    /// </summary>
    private static async Task<(HookReport? Report, string? Error)> CheckChangesAsync(CliEnvironment env, RepoIdentity repo, string directory, string baseRef, TimeSpan deadline, CancellationToken cancellationToken)
    {
        PipeReply warm = await HookPipe.AskAsync(repo.Root, new JsonObject { ["changedSince"] = baseRef }, deadline, cancellationToken).ConfigureAwait(false);
        switch (warm.Status)
        {
            case PipeStatus.TimedOut:
                return (null, null);
            case PipeStatus.Answered when warm.Answer!["ok"]?.GetValue<bool>() == true:
                return (warm.Answer["report"].Deserialize<HookReport>(CliJson.Options), null);
            case PipeStatus.Answered:
                return (null, "the running MCP server's check failed: " + (warm.Answer!["error"]?.GetValue<string>() ?? "no reason given"));
        }

        StringWriter output = new();
        StringWriter error = new();
        CliEnvironment child = new(output, error, directory, storeHome: env.StoreHome);

        // WaitAsync: answer at the deadline even if the solution load doesn't stop at once (the process exits after the answer).
        int exit = await CliApp.RunAsync(["check", "--changed-since", baseRef, "--fail-on", "none", "--format", "json"], child, cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested(); // a check stopped by the deadline isn't a check failure
        if (exit != ExitCodes.Ok)
        {
            return (null, error.ToString().Split('\n').LastOrDefault(l => l.Trim().Length > 0)?.Trim() ?? $"check exited {exit}");
        }

        JsonObject json = JsonNode.Parse(output.ToString())!.AsObject();
        List<HookFinding> findings = [.. json["findings"]!.AsArray().Select(f => new HookFinding(
            f!["path"]!.GetValue<string>(), f["line"]!.GetValue<int>(), f["column"]!.GetValue<int>(), f["severity"]!.GetValue<string>(),
            f["ruleId"]!.GetValue<string>(), f["message"]!.GetValue<string>(), f["layer"]!.GetValue<string>()))];
        return (new HookReport(findings, json["baselined"]?.GetValue<int>() ?? 0, [.. json["warnings"]!.AsArray().Select(w => w!.GetValue<string>())]), null);
    }

    /// <summary><c>--base X</c> / <c>-B X</c> from the command, a PR tool's <c>base</c>, else origin's default branch.</summary>
    private static async Task<string> BaseRefAsync(string directory, JsonObject hook, CancellationToken cancellationToken)
    {
        string? named = hook["tool_input"]?["base"]?.GetValue<string>();
        if (named is null && BaseOption().Match(hook["tool_input"]?["command"]?.GetValue<string>() ?? "") is { Success: true } m)
        {
            named = m.Groups["base"].Value.Trim('"', '\'');
        }

        if (named is not null)
        {
            ProcessResult remote = await ProcessRunner.GitAsync(directory, cancellationToken, "rev-parse", "--verify", "--quiet", "origin/" + named).ConfigureAwait(false);
            return remote.Succeeded ? "origin/" + named : named;
        }

        ProcessResult head = await ProcessRunner.GitAsync(directory, cancellationToken, "symbolic-ref", "--short", "refs/remotes/origin/HEAD").ConfigureAwait(false);
        return head.Succeeded ? head.Output.Trim() : "origin/main";
    }

    // ---- silencing -----------------------------------------------------------------------------------------------

    /// <summary>
    /// An edit that silences an SR rule: more <c>#pragma warning disable SR...</c> or <c>[SuppressMessage]</c> for an SR id,
    /// SR ids added to <c>NoWarn</c>, <c>dotnet_diagnostic.SR....severity = none/silent</c>, or a baseline that grows.
    /// </summary>
    public static JsonObject? Silencing(string directory, JsonObject hook)
    {
        string tool = hook["tool_name"]?.GetValue<string>() ?? "";
        JsonObject? input = hook["tool_input"] as JsonObject;
        string? file = input?["file_path"]?.GetValue<string>();
        if (input is null || file is null || tool is not ("Edit" or "Write" or "MultiEdit"))
        {
            return null;
        }

        string path = Path.GetFullPath(file, directory);
        string before = File.Exists(path) ? File.ReadAllText(path) : "";
        string after = tool switch
        {
            "Write" => input["content"]?.GetValue<string>() ?? "",
            "Edit" => Apply(before, input),
            _ => (input["edits"] as JsonArray ?? []).OfType<JsonObject>().Aggregate(before, Apply),
        };

        List<string> found = [.. Silencers(path, before, after)];
        if (found.Count == 0)
        {
            return null;
        }

        string what = string.Join("; ", found);
        return Specific("PreToolUse", new JsonObject
        {
            ["permissionDecision"] = "ask",
            ["permissionDecisionReason"] = $"Sagaro Rules: this edit silences a team rule ({what}) in {Path.GetFileName(path)}. Allow it only if the rule really doesn't apply here; otherwise fix the code. (claude.silencing: ask)",
        });
    }

    /// <summary>Each way <paramref name="after"/> silences an SR rule more than <paramref name="before"/> did.</summary>
    public static IEnumerable<string> Silencers(string path, string before, string after)
    {
        string name = Path.GetFileName(path).ToLowerInvariant();
        string normalized = path.Replace('\\', '/');
        IEnumerable<(string Label, Regex Pattern)> checks = name switch
        {
            _ when name.EndsWith(".cs", StringComparison.Ordinal) => [("#pragma warning disable", PragmaDisable()), ("[SuppressMessage]", SuppressMessage())],
            _ when name.EndsWith(".csproj", StringComparison.Ordinal) || name.EndsWith(".props", StringComparison.Ordinal) || name.EndsWith(".targets", StringComparison.Ordinal) => [("NoWarn", NoWarn())],
            _ when name == ".editorconfig" || name.EndsWith(".globalconfig", StringComparison.Ordinal) => [("severity none", EditorConfigOff())],
            _ => [],
        };
        foreach ((string label, Regex pattern) in checks)
        {
            Dictionary<string, int> was = Ids(pattern, before);
            foreach ((string id, int count) in Ids(pattern, after))
            {
                if (count > was.GetValueOrDefault(id))
                {
                    yield return $"{label} {id}";
                }
            }
        }

        bool baseline = name.EndsWith(".json", StringComparison.Ordinal)
            && (normalized.Contains("/.sagaro/baseline/", StringComparison.OrdinalIgnoreCase) || normalized.Contains("/baseline/", StringComparison.OrdinalIgnoreCase) && normalized.Contains("/repos/", StringComparison.OrdinalIgnoreCase));
        if (baseline && Fingerprint().Count(after) > Fingerprint().Count(before))
        {
            yield return $"baseline {Path.GetFileNameWithoutExtension(path).ToUpperInvariant()} grows from {Fingerprint().Count(before)} to {Fingerprint().Count(after)} entries";
        }
    }

    private static Dictionary<string, int> Ids(Regex pattern, string text)
    {
        Dictionary<string, int> ids = new(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in pattern.Matches(text))
        {
            foreach (Match id in SrId().Matches(match.Value))
            {
                ids[id.Value.ToUpperInvariant()] = ids.GetValueOrDefault(id.Value.ToUpperInvariant()) + 1;
            }
        }

        return ids;
    }

    private static string Apply(string text, JsonObject edit)
    {
        string old = edit["old_string"]?.GetValue<string>() ?? "";
        string replacement = edit["new_string"]?.GetValue<string>() ?? "";
        if (old.Length == 0)
        {
            return text + replacement;
        }

        if (edit["replace_all"]?.GetValue<bool>() == true)
        {
            return text.Replace(old, replacement, StringComparison.Ordinal);
        }

        int at = text.IndexOf(old, StringComparison.Ordinal);
        return at < 0 ? text + replacement : text[..at] + replacement + text[(at + old.Length)..];
    }

    // ---- post-edit -----------------------------------------------------------------------------------------------

    private static async Task<JsonObject?> PostEditAsync(RepoIdentity repo, string directory, JsonObject hook, CancellationToken cancellationToken)
    {
        string? file = hook["tool_input"]?["file_path"]?.GetValue<string>();
        if (file is null || !file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string path = Path.GetFullPath(file, directory);
        JsonObject? warm = await HookPipe.CheckAsync(repo.Root, new JsonObject { ["files"] = new JsonArray(path), ["ifReady"] = true }, TimeSpan.FromSeconds(15), cancellationToken).ConfigureAwait(false);
        if (warm?["ok"]?.GetValue<bool>() != true || warm["report"].Deserialize<HookReport>(CliJson.Options) is not { } report || report.Findings.Count == 0)
        {
            return null; // no warm server (or nothing found): stay quiet and cheap
        }

        return Specific("PostToolUse", new JsonObject
        {
            ["additionalContext"] = $"Sagaro Rules found {report.Findings.Count} rule violation{(report.Findings.Count == 1 ? "" : "s")} in {Path.GetFileName(path)} after this edit:\n{Listing(report, directory)}",
        });
    }

    // ---- shared --------------------------------------------------------------------------------------------------

    private static string Listing(HookReport report, string directory)
    {
        StringBuilder sb = new();
        foreach (HookFinding f in report.Findings.Take(40))
        {
            sb.Append("- ").Append(RepoPath.Relative(directory, f.Path)).Append('(').Append(f.Line).Append(',').Append(f.Column).Append("): ")
              .Append(f.Severity).Append(' ').Append(f.RuleId).Append(": ").Append(f.Message).Append('\n');
        }

        if (report.Findings.Count > 40)
        {
            sb.Append("- ...and ").Append(report.Findings.Count - 40).Append(" more (sagaro-rules check).\n");
        }

        return sb.ToString().TrimEnd();
    }

    private static JsonObject Specific(string eventName, JsonObject fields)
    {
        JsonObject specific = new() { ["hookEventName"] = eventName };
        foreach ((string key, JsonNode? value) in fields.ToList())
        {
            fields.Remove(key);
            specific[key] = value;
        }

        return new JsonObject { ["hookSpecificOutput"] = specific };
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

    [GeneratedRegex(@"\bgh(\.exe)?\s+pr\s+create\b")]
    private static partial Regex GhPrCreate();

    [GeneratedRegex(@"(create_pull_request|pull_request_create|create_pr)$", RegexOptions.IgnoreCase)]
    private static partial Regex PrTool();

    [GeneratedRegex(@"\s(?:--base|-B)[ =](?<base>""[^""]+""|'[^']+'|\S+)")]
    private static partial Regex BaseOption();

    [GeneratedRegex(@"#\s*pragma\s+warning\s+disable\b[^\r\n]*", RegexOptions.IgnoreCase)]
    private static partial Regex PragmaDisable();

    [GeneratedRegex(@"SuppressMessage\s*\([^)]*\)", RegexOptions.IgnoreCase)]
    private static partial Regex SuppressMessage();

    [GeneratedRegex(@"<NoWarn>[^<]*</NoWarn>", RegexOptions.IgnoreCase)]
    private static partial Regex NoWarn();

    [GeneratedRegex(@"dotnet_diagnostic\.SR\d{4}\.severity\s*=\s*(none|silent)\b", RegexOptions.IgnoreCase)]
    private static partial Regex EditorConfigOff();

    [GeneratedRegex(@"\bSR\d{4}\b", RegexOptions.IgnoreCase)]
    private static partial Regex SrId();

    [GeneratedRegex(@"""fingerprint""\s*:")]
    private static partial Regex Fingerprint();
}
