using System.CommandLine;
using System.Globalization;
using System.Text.Json.Nodes;
using Sagaro.Rules.Cli.Authoring;
using Sagaro.Rules.Cli.PrScan;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Discovery;
using Sagaro.Rules.Core.Inference;
using Sagaro.Rules.Core.Rules;

namespace Sagaro.Rules.Cli.Commands;

/// <summary>
/// <c>sagaro-rules pr-scan</c>: finds review suggestions made again and again ("Suggested 7 times by 3 reviewers.
/// Create a rule?"), from an exported JSON file or straight from GitHub; <c>--create &lt;n&gt;</c> writes cluster n as a rule.
/// </summary>
internal static class PrScanCommand
{
    public static Command Create(CliEnvironment env)
    {
        Option<string?> input = new("--input") { Description = "A JSON array of review comments (GitHub's \"list review comments\" format, see docs/cli.md)." };
        Option<string?> github = new("--github") { Description = "owner/repo: fetch review comments of PRs merged since --since (needs GITHUB_TOKEN for private repos)." };
        Option<DateTimeOffset?> since = new("--since") { Description = "With --github: only PRs merged on or after this date (default: 90 days ago)." };
        Option<string?> save = new("--save") { Description = "With --github: also save the fetched comments to this file (reusable with --input)." };
        Option<string?> repo = new("--repo") { Description = "The local clone, for the commented files at each commit (git show) and where --create writes (default: the current folder)." };
        Option<int> minCount = new("--min-count") { Description = "Only show fixes suggested at least this many times.", DefaultValueFactory = _ => 2 };
        Option<int?> create = new("--create") { Description = "Write cluster n (as numbered in the list) as a repo rule with the next free id." };
        Option<string> format = CommandSupport.FormatOption("text", "json");
        Option<string> layer = new("--layer") { Description = "With --create: repo (the default), or a layer of your user store: global or user-repo.", DefaultValueFactory = _ => "repo" };
        layer.AcceptOnlyFromAmong("repo", "global", "user-repo");
        Command command = new("pr-scan", "Find review suggestions that keep coming back, and turn them into rules.");
        foreach (Option option in new Option[] { input, github, since, save, repo, minCount, create, format, layer })
        {
            command.Options.Add(option);
        }

        command.SetAction((parse, cancellationToken) => RunAsync(
            env,
            new Request(parse.GetValue(input), parse.GetValue(github), parse.GetValue(since), parse.GetValue(save), parse.GetValue(repo), parse.GetValue(minCount), parse.GetValue(create), parse.GetValue(format)!, CommandSupport.ParseLayer(parse.GetValue(layer))),
            cancellationToken));
        return command;
    }

    private static async Task<int> RunAsync(CliEnvironment env, Request request, CancellationToken cancellationToken)
    {
        if ((request.Input is null) == (request.GitHub is null))
        {
            await env.Error.WriteLineAsync("Give either --input comments.json or --github owner/repo.").ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        string repository = Path.GetFullPath(Path.Combine(env.CurrentDirectory, request.Repository ?? "."));
        string json;
        if (request.Input is { } inputPath)
        {
            string full = Path.Combine(env.CurrentDirectory, inputPath);
            if (!File.Exists(full))
            {
                await env.Error.WriteLineAsync($"{full} doesn't exist.").ConfigureAwait(false);
                return ExitCodes.UsageError;
            }

            json = await File.ReadAllTextAsync(full, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            DateTimeOffset since = request.Since ?? DateTimeOffset.UtcNow.AddDays(-90);
            await env.Error.WriteLineAsync($"Fetching review comments of {request.GitHub} PRs merged since {since:yyyy-MM-dd}...").ConfigureAwait(false);
            try
            {
                using HttpClient http = GitHubReviewComments.CreateClient(Environment.GetEnvironmentVariable("GITHUB_TOKEN"));
                JsonArray fetched = await new GitHubReviewComments(http).FetchAsync(request.GitHub!, since, cancellationToken).ConfigureAwait(false);
                json = GitHubReviewComments.Serialize(fetched);
            }
            catch (HttpRequestException e)
            {
                await env.Error.WriteLineAsync($"Couldn't fetch from GitHub: {e.Message}").ConfigureAwait(false);
                return ExitCodes.LoadFailed;
            }

            if (request.Save is { } savePath)
            {
                await File.WriteAllTextAsync(Path.Combine(env.CurrentDirectory, savePath), json, cancellationToken).ConfigureAwait(false);
            }
        }

        (IReadOnlyList<ReviewComment>? comments, string? error) = PrScanner.Parse(json);
        if (comments is null)
        {
            await env.Error.WriteLineAsync(error).ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        GitFiles git = new(repository);
        PrScanResult result = PrScanner.Scan(comments, git.FileAt);
        List<SuggestionCluster> shown = [.. result.Clusters.Where(c => c.Count >= request.MinCount)];
        if (request.Create is { } n)
        {
            return await CreateAsync(env, shown, n, repository, request.Layer).ConfigureAwait(false);
        }

        if (request.Format == "json")
        {
            CliJson.Write(env.Output, new
            {
                comments = result.Comments,
                withSuggestions = result.CommentsWithSuggestions,
                clusters = shown.Select((c, i) => new
                {
                    number = i + 1,
                    count = c.Count,
                    reviewers = c.Reviewers,
                    summary = c.Summary,
                    match = c.Draft.Match,
                    replace = c.Draft.Replace,
                    pullRequests = c.Suggestions.Select(s => s.PullRequest).Distinct().Order(),
                    yaml = RuleFileWriter.Render(DiscoveryReport.PreviewRuleId, c.Draft),
                }),
                skipped = result.Skipped,
            });
            return ExitCodes.Ok;
        }

        await WriteTextAsync(env, result, shown, request.MinCount).ConfigureAwait(false);
        return ExitCodes.Ok;
    }

    private static async Task WriteTextAsync(CliEnvironment env, PrScanResult result, List<SuggestionCluster> shown, int minCount)
    {
        TextWriter o = env.Output;
        string headline = shown.Count switch
        {
            0 => $"No fix was suggested {minCount} or more times",
            1 => "1 fix keeps coming back",
            _ => $"{shown.Count} fixes keep coming back",
        };
        await o.WriteLineAsync(string.Format(CultureInfo.InvariantCulture, "{0} ({1} review comments, {2} with suggestions).", headline, result.Comments, result.CommentsWithSuggestions)).ConfigureAwait(false);
        for (int i = 0; i < shown.Count; i++)
        {
            SuggestionCluster cluster = shown[i];
            await o.WriteLineAsync().ConfigureAwait(false);
            await o.WriteLineAsync($"{i + 1}. {cluster.Summary}. Create a rule?  sagaro-rules pr-scan ... --create {i + 1}").ConfigureAwait(false);
            await o.WriteLineAsync($"   {cluster.Draft.Match}  ->  {cluster.Draft.Replace}").ConfigureAwait(false);
            await o.WriteLineAsync($"   Reviewers: {string.Join(", ", cluster.Reviewers)}. PRs: {string.Join(", ", cluster.Suggestions.Select(s => "#" + s.PullRequest).Distinct())}.").ConfigureAwait(false);
            foreach (string line in RuleFileWriter.Render(DiscoveryReport.PreviewRuleId, cluster.Draft).TrimEnd('\n').Split('\n'))
            {
                await o.WriteLineAsync("   | " + line).ConfigureAwait(false);
            }
        }

        if (result.Skipped.Count > 0)
        {
            await o.WriteLineAsync().ConfigureAwait(false);
            await o.WriteLineAsync($"{result.Skipped.Count} suggestions couldn't become rules:").ConfigureAwait(false);
            foreach (string skipped in result.Skipped)
            {
                await o.WriteLineAsync("  " + skipped).ConfigureAwait(false);
            }
        }
    }

    private static async Task<int> CreateAsync(CliEnvironment env, List<SuggestionCluster> shown, int number, string repository, RuleLayer layer)
    {
        if (number < 1 || number > shown.Count)
        {
            await env.Error.WriteLineAsync(shown.Count == 0 ? "There are no clusters to create a rule from." : $"Pick a cluster from 1 to {shown.Count}.").ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        SuggestionCluster cluster = shown[number - 1];
        string root = SagaroRoot.Find(repository) ?? repository;
        RuleDraft draft = cluster.Draft;
        draft.CreatedFrom ??= $"review suggestions ({cluster.Summary}; PRs {string.Join(", ", cluster.Suggestions.Select(s => "#" + s.PullRequest).Distinct())})";
        RuleSources sources = RuleSources.For(env.Store, root);
        RuleCreation created = RuleCreator.Create(draft, layer, null, root, [], dryRun: false, sources);
        if (created.Error is not null)
        {
            await env.Error.WriteLineAsync(created.Error).ConfigureAwait(false);
            return ExitCodes.UsageError;
        }

        string where = RuleLayers.IsStore(layer) ? "user store: " + Path.GetRelativePath(sources.Store!.Home, created.Path).Replace('\\', '/') : RepoPath.Relative(root, created.Path);
        string next = RuleLayers.IsStore(layer) ? "Run sagaro-rules test to check it; sagaro-rules promote " + created.Id + " moves it into the repo." : "Run sagaro-rules test to check it, then open a PR.";
        await env.Output.WriteLineAsync($"Created {created.Id} in {where}. {next}").ConfigureAwait(false);
        return ExitCodes.Ok;
    }

    private sealed record Request(string? Input, string? GitHub, DateTimeOffset? Since, string? Save, string? Repository, int MinCount, int? Create, string Format, RuleLayer Layer);
}
