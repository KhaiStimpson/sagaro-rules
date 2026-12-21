using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Sagaro.Rules.Cli.Checking;
using Sagaro.Rules.Cli.Commands;
using Sagaro.Rules.Cli.Git;
using Sagaro.Rules.Cli.Mcp;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Store;

namespace Sagaro.Rules.Cli.Hooks;

/// <summary>
/// The pre-PR hook (<c>claude.prePr</c>): checks the PR's changes before it is created, and reports the findings or, in a
/// blocking mode, denies the PR.
/// </summary>
internal static partial class PrePrHook
{
    /// <summary>The pre-pr hook's <c>timeout</c> in extensions/claude/hooks/hooks.json: Claude Code kills the hook after it.</summary>
    public const int HookTimeoutSeconds = 180;

    /// <summary>
    /// How long pre-pr may take in all (git, the warm server or a fresh check), safely under
    /// <see cref="HookTimeoutSeconds"/>: a killed hook doesn't block, so the hook has to answer itself in time.
    /// </summary>
    public static readonly TimeSpan Deadline = TimeSpan.FromSeconds(HookTimeoutSeconds - 30);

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

    /// <summary>The hook's answer: null when <c>claude.prePr</c> is off. The whole check gets <paramref name="deadline"/>.</summary>
    public static async Task<JsonObject?> CheckAsync(CliEnvironment env, StoreSettings settings, RepoIdentity repo, string directory, JsonObject hook, TimeSpan deadline, CancellationToken cancellationToken)
    {
        string mode = settings.PrePr;
        if (mode == "off")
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
            baseRef = await BaseRefAsync(directory, hook, timer.Token).WaitAsync(timer.Token);
            (report, error) = await CheckChangesAsync(env, repo, directory, baseRef, deadline, timer.Token);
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
        string listing = report.Listing(directory);
        string headline = report.Findings.Count == 0
            ? $"Sagaro Rules: no rule violations in the changes since {baseRef}."
            : $"Sagaro Rules: {report.Findings.Count} rule violation{(report.Findings.Count == 1 ? "" : "s")} in the changes since {baseRef}{(errors > 0 ? $" ({errors} error{(errors == 1 ? "" : "s")})" : "")}.";
        if (block)
        {
            string why = mode == "blockErrors" ? "error findings block PRs here (claude.prePr: blockErrors)" : "new findings block PRs here (claude.prePr: blockNew)";
            return Deny(
                headline + " The PR wasn't created: " + why + ".",
                $"{headline} The PR wasn't created because {why}. Fix them (the check tool re-checks), then create the PR again. Don't silence the rules.\n{listing}");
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
            return Deny(
                $"{what}. The PR wasn't created: PRs are only created after the check here (claude.prePr: {mode}).",
                $"{what}, so the PR wasn't created (claude.prePr: {mode}). "
                    + $"Run the check tool with changedSince: {baseRef} (the MCP server keeps the solution loaded, so the next try is fast), fix what it finds, then create the PR again. "
                    + "If the check can't finish, tell the user; they can switch to report mode with: sagaro-rules config set claude.prePr report");
        }

        return new JsonObject { ["systemMessage"] = $"{what}, so the PR is created unchecked. Run the check tool (or sagaro-rules check --changed-since {baseRef}) to see the findings." };
    }

    private static JsonObject Deny(string systemMessage, string reason) => new()
    {
        ["systemMessage"] = systemMessage,
        ["hookSpecificOutput"] = new JsonObject
        {
            ["hookEventName"] = "PreToolUse",
            ["permissionDecision"] = "deny",
            ["permissionDecisionReason"] = reason,
        },
    };

    /// <summary>
    /// The check, through the warm MCP server when one is listening, else a fresh <c>check</c> (loads the solution). A
    /// server that took the request but didn't answer in time isn't retried with a fresh check: that would only be slower.
    /// (null, null) means the deadline passed.
    /// </summary>
    private static async Task<(HookReport? Report, string? Error)> CheckChangesAsync(CliEnvironment env, RepoIdentity repo, string directory, string baseRef, TimeSpan deadline, CancellationToken cancellationToken)
    {
        PipeReply warm = await HookPipe.AskAsync(repo.Root, new JsonObject { ["changedSince"] = baseRef }, deadline, cancellationToken);
        switch (warm.Status)
        {
            case PipeStatus.TimedOut:
                return (null, null);
            case PipeStatus.Answered when warm.Answer!["ok"]?.GetValue<bool>() == true:
                return (warm.Answer["report"].Deserialize<HookReport>(CliJson.Options), null);
            case PipeStatus.Answered:
                return (null, "the running MCP server's check failed: " + (warm.Answer!["error"]?.GetValue<string>() ?? "no reason given"));
        }

        // WaitAsync: answer at the deadline even if the solution load doesn't stop at once (the process exits after the answer).
        return await FreshCheckAsync(env, directory, baseRef, cancellationToken).WaitAsync(cancellationToken);
    }

    /// <summary>The check <c>sagaro-rules check --changed-since</c> runs, keeping its progress and errors off this hook's output.</summary>
    private static async Task<(HookReport? Report, string? Error)> FreshCheckAsync(CliEnvironment env, string directory, string baseRef, CancellationToken cancellationToken)
    {
        StringWriter log = new();
        try
        {
            (ChangedLines? changes, string? unknownRef) = await ChangedLines.SinceAsync(directory, baseRef, cancellationToken);
            if (changes is null)
            {
                return (null, LastLine(unknownRef!));
            }

            (LoadedWorkspace? workspace, int exitCode) = await CommandSupport.LoadAsync(env.With(TextWriter.Null, log, directory), path: null, cancellationToken);
            if (workspace is null)
            {
                return (null, LastLine(log.ToString()) ?? $"check exited {exitCode}");
            }

            using (workspace)
            {
                return (HookReport.From(await SolutionCheck.RunAsync(workspace, workspace.Solution, changes, wholeFiles: false, cancellationToken)), null);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            cancellationToken.ThrowIfCancellationRequested(); // a check stopped by the deadline isn't a check failure
            return (null, LastLine(e.Message) ?? e.GetType().Name);
        }
    }

    private static string? LastLine(string text) => text.Split('\n').LastOrDefault(l => l.Trim().Length > 0)?.Trim();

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
            ProcessResult remote = await ProcessRunner.GitAsync(directory, cancellationToken, "rev-parse", "--verify", "--quiet", "origin/" + named);
            return remote.Succeeded ? "origin/" + named : named;
        }

        return await ProcessRunner.DefaultBranchAsync(directory, cancellationToken);
    }

    [GeneratedRegex(@"\bgh(\.exe)?\s+pr\s+create\b")]
    private static partial Regex GhPrCreate();

    [GeneratedRegex(@"(create_pull_request|pull_request_create|create_pr)$", RegexOptions.IgnoreCase)]
    private static partial Regex PrTool();

    [GeneratedRegex(@"\s(?:--base|-B)[ =](?<base>""[^""]+""|'[^']+'|\S+)")]
    private static partial Regex BaseOption();
}
