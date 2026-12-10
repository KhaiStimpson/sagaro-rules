using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json.Nodes;
using Sagaro.Rules.Cli.Commands;
using Sagaro.Rules.Cli.Mcp;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Cli.Tests.Infrastructure;

namespace Sagaro.Rules.Cli.Tests;

/// <summary>The Claude Code hooks (docs/claude-code.md): each reads the settings and answers in Claude Code's hook JSON.</summary>
public sealed class HookCommandTests
{
    [Theory]
    [InlineData("Bash", "gh pr create --fill", true)]
    [InlineData("Bash", "git push && gh  pr create -B main --title x", true)]
    [InlineData("PowerShell", "git push; gh pr create --base main --title 'x'", true)]
    [InlineData("Bash", "gh pr view 12", false)]
    [InlineData("Bash", "echo gh pr creator", false)]
    [InlineData("mcp__github__create_pull_request", null, true)]
    [InlineData("mcp__plugin_t3_t3-code__pull_request_create", null, true)]
    [InlineData("mcp__github__list_pull_requests", null, false)]
    [InlineData("Edit", null, false)]
    public void Given_a_tool_call_When_asked_if_it_creates_a_pr_Then_only_pr_creation_counts(string tool, string? command, bool expected)
    {
        JsonObject hook = new() { ["tool_name"] = tool, ["tool_input"] = new JsonObject { ["command"] = command } };

        HookCommand.IsPullRequestCreation(hook).ShouldBe(expected);
    }

    [Theory]
    [InlineData("Code.cs", "class C { }", "#pragma warning disable SR0002\nclass C { }", "#pragma warning disable SR0002")]
    [InlineData("Code.cs", "class C { }", "[System.Diagnostics.CodeAnalysis.SuppressMessage(\"SagaroRules\", \"SR4001:No console\")]\nclass C { }", "[SuppressMessage] SR4001")]
    [InlineData("App.csproj", "<PropertyGroup><NoWarn>CS1591</NoWarn></PropertyGroup>", "<PropertyGroup><NoWarn>CS1591;SR0003</NoWarn></PropertyGroup>", "NoWarn SR0003")]
    [InlineData(".editorconfig", "[*.cs]\n", "[*.cs]\ndotnet_diagnostic.SR0001.severity = none\n", "severity none SR0001")]
    [InlineData("Shop.globalconfig", "", "dotnet_diagnostic.SR0001.severity = silent\n", "severity none SR0001")]
    public void Given_an_edit_that_silences_a_rule_When_checked_Then_it_is_named(string file, string before, string after, string expected)
    {
        HookCommand.Silencers(Path.Combine(Path.GetTempPath(), file), before, after).ShouldBe([expected]);
    }

    [Theory]
    [InlineData("Code.cs", "#pragma warning disable SR0002\n", "#pragma warning disable SR0002\nclass C { }")]
    [InlineData("Code.cs", "", "#pragma warning disable CS0618\n")]
    [InlineData("Code.cs", "#pragma warning disable SR0002\n", "#pragma warning restore SR0002\n")]
    [InlineData(".editorconfig", "", "dotnet_diagnostic.SR0001.severity = error\n")]
    [InlineData("App.csproj", "<NoWarn>SR0003</NoWarn>", "<NoWarn>SR0003</NoWarn><Foo/>")]
    public void Given_an_edit_that_doesnt_add_silencing_When_checked_Then_nothing_is_named(string file, string before, string after)
    {
        HookCommand.Silencers(Path.Combine(Path.GetTempPath(), file), before, after).ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_baseline_that_grows_When_checked_Then_it_is_named_and_a_shrinking_one_isnt()
    {
        string path = Path.Combine(Path.GetTempPath(), "repo", ".sagaro", "baseline", "SR0002.json");
        string one = "{ \"ruleId\": \"SR0002\", \"entries\": [ { \"file\": \"a.cs\", \"fingerprint\": \"1\" } ] }";
        string two = "{ \"ruleId\": \"SR0002\", \"entries\": [ { \"file\": \"a.cs\", \"fingerprint\": \"1\" }, { \"file\": \"b.cs\", \"fingerprint\": \"2\" } ] }";

        HookCommand.Silencers(path, one, two).ShouldBe(["baseline SR0002 grows from 1 to 2 entries"]);
        HookCommand.Silencers(path, two, one).ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_an_edit_adding_a_pragma_When_the_silencing_hook_runs_Then_it_asks_the_user()
    {
        string dir = Directory.CreateTempSubdirectory("sagaro-hook-").FullName;
        await File.WriteAllTextAsync(Path.Combine(dir, "Code.cs"), "class C\n{\n}\n", TestContext.Current.CancellationToken);
        using StoreHome store = new();
        JsonObject hook = new()
        {
            ["cwd"] = dir,
            ["tool_name"] = "Edit",
            ["tool_input"] = new JsonObject { ["file_path"] = "Code.cs", ["old_string"] = "class C", ["new_string"] = "#pragma warning disable SR0004\nclass C" },
        };

        JsonObject? answer = await HookCommand.RunAsync(Env(dir, store.Home), "silencing", hook, TestContext.Current.CancellationToken);
        store.Write("config.yaml", "claude:\n  silencing: off\n");
        JsonObject? off = await HookCommand.RunAsync(Env(dir, store.Home), "silencing", hook, TestContext.Current.CancellationToken);

        answer!["hookSpecificOutput"]!["permissionDecision"]!.GetValue<string>().ShouldBe("ask");
        answer["hookSpecificOutput"]!["permissionDecisionReason"]!.GetValue<string>().ShouldContain("#pragma warning disable SR0004");
        off.ShouldBeNull();
    }

    [Fact]
    public async Task Given_post_edit_off_by_default_When_a_cs_file_is_edited_Then_the_hook_says_nothing()
    {
        using StoreHome store = new();
        JsonObject hook = new() { ["cwd"] = Path.GetTempPath(), ["tool_name"] = "Edit", ["tool_input"] = new JsonObject { ["file_path"] = "x.cs" } };

        (await HookCommand.RunAsync(Env(Path.GetTempPath(), store.Home), "post-edit", hook, TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Theory]
    [InlineData("blockErrors")]
    [InlineData("blockNew")]
    public async Task Given_a_server_that_takes_the_request_but_never_answers_When_a_pr_is_created_in_a_blocking_mode_Then_the_hook_denies_it_at_its_deadline(string mode)
    {
        using StoreHome store = new();
        store.Write("config.yaml", $"claude:\n  prePr: {mode}\n");
        string dir = Directory.CreateTempSubdirectory("sagaro-hook-").FullName;
        using CancellationTokenSource stop = new();
        Task server = SilentServerAsync(RepoIdentity.Resolve(dir).Root, stop.Token);
        Stopwatch watch = Stopwatch.StartNew();

        JsonObject? answer = await HookCommand.RunAsync(Env(dir, store.Home), "pre-pr", PrHook(dir), TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        watch.Stop();
        await stop.CancelAsync();
        await server;

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30));
        answer!["hookSpecificOutput"]!["permissionDecision"]!.GetValue<string>().ShouldBe("deny");
        answer["hookSpecificOutput"]!["permissionDecisionReason"]!.GetValue<string>().ShouldContain("couldn't finish checking");
        answer["hookSpecificOutput"]!["permissionDecisionReason"]!.GetValue<string>().ShouldContain($"claude.prePr: {mode}");
    }

    [Fact]
    public async Task Given_a_server_that_never_answers_When_a_pr_is_created_in_report_mode_Then_the_hook_says_the_check_didnt_finish_and_lets_it_through()
    {
        using StoreHome store = new();
        string dir = Directory.CreateTempSubdirectory("sagaro-hook-").FullName;
        using CancellationTokenSource stop = new();
        Task server = SilentServerAsync(RepoIdentity.Resolve(dir).Root, stop.Token);

        JsonObject? answer = await HookCommand.RunAsync(Env(dir, store.Home), "pre-pr", PrHook(dir), TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        await stop.CancelAsync();
        await server;

        answer!["hookSpecificOutput"].ShouldBeNull();
        answer["systemMessage"]!.GetValue<string>().ShouldContain("couldn't finish checking");
        answer["systemMessage"]!.GetValue<string>().ShouldContain("created unchecked");
    }

    [Fact]
    public void Given_the_pre_pr_deadline_When_compared_with_the_hook_timeout_Then_it_leaves_time_to_start_and_answer()
    {
        (TimeSpan.FromSeconds(HookCommand.PrePrHookTimeoutSeconds) - HookCommand.PrePrDeadline).ShouldBeGreaterThanOrEqualTo(TimeSpan.FromSeconds(20));
    }

    [Theory]
    [InlineData("Bash", "dotnet test")]
    [InlineData("PowerShell", "git status")]
    public async Task Given_a_shell_command_that_isnt_a_pr_When_the_pre_pr_hook_runs_Then_it_answers_before_looking_up_the_repo(string tool, string command)
    {
        // A folder no repo lookup could resolve: the hook only gets through by not looking.
        const string NoFolder = "no\0folder";
        JsonObject hook = new() { ["tool_name"] = tool, ["tool_input"] = new JsonObject { ["command"] = command } };

        JsonObject? answer = await HookCommand.RunAsync(new CliEnvironment(new StringWriter(), new StringWriter(), NoFolder, storeHome: null), "pre-pr", hook, TestContext.Current.CancellationToken);

        answer.ShouldBeNull();
    }

    internal static JsonObject PrHook(string directory) =>
        new() { ["cwd"] = directory, ["tool_name"] = "Bash", ["tool_input"] = new JsonObject { ["command"] = "gh pr create --base main --fill" } };

    /// <summary>A hook pipe server for <paramref name="repoRoot"/> that reads requests and never answers.</summary>
    private static async Task SilentServerAsync(string repoRoot, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream pipe = new(HookPipe.NameFor(repoRoot), PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await pipe.WaitForConnectionAsync(cancellationToken);
                using StreamReader reader = new(pipe, leaveOpen: true);
                await reader.ReadLineAsync(cancellationToken);
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            finally
            {
                await pipe.DisposeAsync();
            }
        }
    }

    internal static CliEnvironment Env(string directory, string? storeHome) => new(new StringWriter(), new StringWriter(), directory, storeHome: storeHome);
}

[Trait("Category", "Integration")]
public sealed class HookRepoTests(SharedStoreShop shop) : IClassFixture<SharedStoreShop>
{
    [Fact]
    public async Task Given_rules_at_every_layer_and_rules_set_to_session_start_When_a_session_starts_Then_their_summary_is_added_as_context()
    {
        string config = Path.Combine(shop.Store.Home, "config.yaml");
        string? before = File.Exists(config) ? File.ReadAllText(config) : null;
        File.WriteAllText(config, "claude:\n  rules: sessionStart\n");
        JsonObject? answer;
        try
        {
            answer = await HookCommand.RunAsync(HookCommandTests.Env(shop.Repo.Root, shop.Store.Home), "session-start", new JsonObject { ["cwd"] = shop.Repo.Root, ["source"] = "startup" }, TestContext.Current.CancellationToken);
        }
        finally
        {
            if (before is null)
            {
                File.Delete(config);
            }
            else
            {
                File.WriteAllText(config, before);
            }
        }

        JsonNode specific = answer!["hookSpecificOutput"]!;
        specific["hookEventName"]!.GetValue<string>().ShouldBe("SessionStart");
        string context = specific["additionalContext"]!.GetValue<string>();
        context.ShouldContain("- **SR4001** (warning, global (store)): Store rule SR4001.");
        context.ShouldContain("- **SR0003** (error, only in src/Shop.Web)");
        context.Length.ShouldBeLessThan(10_000);
        context.ShouldContain("don't offer to turn the correction into a rule (they run /sagaro-rule when they want one)");
    }

    [Fact]
    public async Task Given_the_default_settings_When_a_session_starts_Then_no_rules_are_put_in_the_prompt()
    {
        using StoreHome store = new();
        store.Write("global/rules/SR4001-x.yaml", "id: SR4001\ntitle: Store rule SR4001.\nmatch: System.DateTime.Now\nmessage: m\n");

        (await HookCommand.RunAsync(HookCommandTests.Env(shop.Repo.Root, store.Home), "session-start", new JsonObject { ["cwd"] = shop.Repo.Root }, TestContext.Current.CancellationToken)).ShouldBeNull();
    }

    [Fact]
    public async Task Given_a_change_with_findings_When_a_pr_is_created_Then_report_mode_tells_and_block_mode_denies()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop");
        await repo.InitGitAsync();
        (await repo.GitAsync("update-ref", "refs/remotes/origin/main", "HEAD")).ExitCode.ShouldBe(0);
        using StoreHome store = new();
        store.Rule("global/rules", "SR4001", "System.Console.WriteLine($x$)", severity: "error");
        repo.Write("src/Shop.Web/Added.cs", "namespace Shop.Web;\n\npublic static class Added\n{\n    public static void Say() => System.Console.WriteLine(1);\n}\n");
        JsonObject hook = new() { ["cwd"] = repo.Root, ["tool_name"] = "Bash", ["tool_input"] = new JsonObject { ["command"] = "gh pr create --base main --fill" } };

        JsonObject? report = await HookCommand.RunAsync(HookCommandTests.Env(repo.Root, store.Home), "pre-pr", hook, TestContext.Current.CancellationToken);
        store.Write("config.yaml", "claude:\n  prePr: blockErrors\n");
        JsonObject? blocked = await HookCommand.RunAsync(HookCommandTests.Env(repo.Root, store.Home), "pre-pr", hook, TestContext.Current.CancellationToken);
        store.Write("config.yaml", "claude:\n  prePr: off\n");
        JsonObject? off = await HookCommand.RunAsync(HookCommandTests.Env(repo.Root, store.Home), "pre-pr", hook, TestContext.Current.CancellationToken);

        report!["systemMessage"]!.GetValue<string>().ShouldStartWith("Sagaro Rules: 1 rule violation in the changes since origin/main (1 error).");
        report["hookSpecificOutput"]!["permissionDecision"].ShouldBeNull();
        report["hookSpecificOutput"]!["additionalContext"]!.GetValue<string>().ShouldContain("src/Shop.Web/Added.cs(5,33): error SR4001");
        blocked!["hookSpecificOutput"]!["permissionDecision"]!.GetValue<string>().ShouldBe("deny");
        off.ShouldBeNull();
    }

    [Fact]
    public async Task Given_no_server_and_a_fresh_check_slower_than_the_deadline_When_a_pr_is_created_under_blockErrors_Then_the_hook_denies_it_in_time()
    {
        await using FixtureRepo repo = await FixtureRepo.CreateAsync("Shop", restore: false);
        using StoreHome store = new();
        store.Write("config.yaml", "claude:\n  prePr: blockErrors\n");
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();

        JsonObject? answer = await HookCommand.RunAsync(HookCommandTests.Env(repo.Root, store.Home), "pre-pr", HookCommandTests.PrHook(repo.Root), TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);
        watch.Stop();

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30));
        answer!["hookSpecificOutput"]!["permissionDecision"]!.GetValue<string>().ShouldBe("deny");
        answer["hookSpecificOutput"]!["permissionDecisionReason"]!.GetValue<string>().ShouldContain("couldn't finish checking");
    }
}
