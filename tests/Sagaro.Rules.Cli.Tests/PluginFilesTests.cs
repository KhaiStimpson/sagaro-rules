using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Sagaro.Rules.Cli.Tests;

/// <summary>The Claude Code plugin (extensions/claude) and the repo's marketplace entry agree with the CLI they bundle.</summary>
public sealed partial class PluginFilesTests
{
    private static readonly string Repo = FindRepo();
    private static readonly string Plugin = Path.Combine(Repo, "extensions", "claude");

    [Fact]
    public void Given_every_hook_When_read_Then_each_runs_a_hook_command_the_cli_has()
    {
        JsonNode hooks = Read(Path.Combine(Plugin, "hooks", "hooks.json"))["hooks"]!;
        string[] known = [.. Sagaro.Rules.Cli.Commands.HookCommand.Create(new CliEnvironment(TextWriter.Null, TextWriter.Null, Repo)).Subcommands.Select(c => c.Name)];
        List<string> used = [];
        foreach ((string eventName, JsonNode? groups) in hooks.AsObject())
        {
            foreach (JsonNode? handler in groups!.AsArray().SelectMany(g => g!["hooks"]!.AsArray()))
            {
                Match command = HookCommandRegex().Match(handler!["command"]!.GetValue<string>());
                command.Success.ShouldBeTrue(eventName);
                known.ShouldContain(command.Groups[1].Value);
                used.Add(command.Groups[1].Value);
            }
        }

        used.Distinct().Order().ShouldBe(["post-edit", "pre-pr", "session-start", "silencing"]);
    }

    [Fact]
    public void Given_the_pre_pr_hooks_When_read_Then_their_timeout_is_the_one_the_hook_keeps_its_deadline_under()
    {
        JsonNode hooks = Read(Path.Combine(Plugin, "hooks", "hooks.json"))["hooks"]!;
        List<int> timeouts = [.. hooks["PreToolUse"]!.AsArray()
            .SelectMany(g => g!["hooks"]!.AsArray())
            .Where(h => h!["command"]!.GetValue<string>().EndsWith(" hook pre-pr", StringComparison.Ordinal))
            .Select(h => h!["timeout"]!.GetValue<int>())];

        timeouts.ShouldNotBeEmpty();
        timeouts.ShouldAllBe(t => t == Sagaro.Rules.Cli.Commands.HookCommand.PrePrHookTimeoutSeconds);
        Sagaro.Rules.Cli.Commands.HookCommand.PrePrDeadline.ShouldBeLessThan(TimeSpan.FromSeconds(Sagaro.Rules.Cli.Commands.HookCommand.PrePrHookTimeoutSeconds));
    }

    [Fact]
    public void Given_the_mcp_config_When_read_Then_it_runs_the_bundled_cli_in_the_project()
    {
        JsonNode server = Read(Path.Combine(Plugin, ".mcp.json"))["mcpServers"]!["sagaro-rules"]!;

        server["command"]!.GetValue<string>().ShouldBe("dotnet");
        server["args"]!.AsArray().Select(a => a!.GetValue<string>()).ShouldBe(["${CLAUDE_PLUGIN_ROOT}/server/sagaro-rules.dll", "mcp", "--workspace", "${CLAUDE_PROJECT_DIR}"]);
    }

    [Fact]
    public void Given_the_manifests_When_read_Then_names_and_versions_match_the_product_version_and_the_marketplace_installs_the_released_build()
    {
        string version = Regex.Match(File.ReadAllText(Path.Combine(Repo, "Directory.Build.props")), "<VersionPrefix>([^<]+)</VersionPrefix>").Groups[1].Value;
        JsonNode plugin = Read(Path.Combine(Plugin, ".claude-plugin", "plugin.json"));
        JsonNode entry = Read(Path.Combine(Repo, ".claude-plugin", "marketplace.json"))["plugins"]!.AsArray().Single()!;

        plugin["name"]!.GetValue<string>().ShouldBe("sagaro-rules");
        entry["name"]!.GetValue<string>().ShouldBe("sagaro-rules");
        // The built plugin (with the CLI in server/) is published to this branch by release-claude-plugin.yml.
        entry["source"]!["source"]!.GetValue<string>().ShouldBe("github");
        entry["source"]!["repo"]!.GetValue<string>().ShouldBe("KhaiStimpson/sagaro-rules");
        entry["source"]!["ref"]!.GetValue<string>().ShouldBe("claude-plugin-dist");
        File.ReadAllText(Path.Combine(Repo, ".github", "workflows", "release-claude-plugin.yml")).ShouldContain("DIST_BRANCH: claude-plugin-dist");
        plugin["version"]!.GetValue<string>().ShouldBe(version);
        entry["version"]!.GetValue<string>().ShouldBe(version);
        File.Exists(Path.Combine(Plugin, ".claude-plugin", "icon.png")).ShouldBeTrue();
    }

    [Theory]
    [InlineData("sagaro-from-reviews", false)]
    [InlineData("sagaro-rule", true)]
    public void Given_the_skills_When_read_Then_each_checks_its_setting_and_the_server_and_only_sagaro_rule_is_user_only(string name, bool userOnly)
    {
        string text = File.ReadAllText(Path.Combine(Plugin, "skills", name, "SKILL.md")).Replace("\r\n", "\n", StringComparison.Ordinal);
        string frontmatter = text.Split("---\n")[1];

        frontmatter.ShouldContain($"name: {name}\n");
        frontmatter.Contains("disable-model-invocation: true", StringComparison.Ordinal).ShouldBe(userOnly);
        text.ShouldContain(name == "sagaro-rule" ? "claude.ruleFromCorrection" : "claude.fromReviews");
        text.ShouldContain("preview_matches");
        text.ShouldContain("create_rule");
        text.ShouldContain("Never write rule files by hand.");
        text.ShouldContain("sagaro-rules config set claude.mcp on");
        text.ShouldContain("`validate_rule`");
    }

    private static JsonNode Read(string path) => JsonNode.Parse(File.ReadAllText(path))!;

    private static string FindRepo()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SagaroRules.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("No SagaroRules.sln above the test output.");
    }

    [GeneratedRegex(@"^dotnet ""\$\{CLAUDE_PLUGIN_ROOT\}/server/sagaro-rules\.dll"" hook ([a-z-]+)$")]
    private static partial Regex HookCommandRegex();
}
