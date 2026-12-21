using Microsoft.Extensions.Options;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.PrBot.GitHub;

namespace Sagaro.Rules.PrBot.Flows;

/// <summary>
/// Turns a draft into a rule PR, never a direct commit: reads the repo's rules at the base branch (to skip a rule that
/// already exists and pick the next free id, also counting ids on open <c>sagaro-rules/</c> branches), checks the file
/// compiles, then creates the branch from the base, commits the file and opens the PR.
/// </summary>
public sealed partial class RuleProposer(IGitHubApi github, IOptions<PrBotOptions> options, ILogger<RuleProposer> logger)
{
    public async Task<ProposalResult> ProposeAsync(RuleProposal proposal, CancellationToken cancellationToken)
    {
        GitHubRepo repo = proposal.Repo;
        string folder = options.Value.RulesFolder.Trim('/');
        string prefix = options.Value.BranchPrefix;

        GitHubResult<IReadOnlyList<GitRef>> baseBranches = await github.ListBranchesAsync(repo, proposal.BaseBranch, cancellationToken);
        if (!baseBranches.IsSuccess || baseBranches.Value.FirstOrDefault(b => b.Name == proposal.BaseBranch) is not { } baseBranch)
        {
            return ProposalResult.Failed($"I couldn't find the base branch `{proposal.BaseBranch}`.");
        }

        GitHubResult<IReadOnlyList<RepoEntry>> listing = await github.ListDirectoryAsync(repo, folder, baseBranch.Sha, cancellationToken);
        if (!listing.IsSuccess && listing.Error.Kind != GitHubErrorKind.NotFound)
        {
            return ProposalResult.Failed($"I couldn't read `{folder}/`: {listing.Error.Message}");
        }

        IReadOnlyList<RepoEntry> entries = listing.Value ?? [];
        foreach (RepoEntry entry in entries.Where(e => e.IsFile && RuleLoader.IsRuleFile(e.Path)))
        {
            GitHubResult<RepoFile> file = await github.GetFileAsync(repo, entry.Path, baseBranch.Sha, cancellationToken);
            if (file.IsSuccess
                && RuleParser.Parse(entry.Path, file.Value.Text).Rule is { Kind: RuleKind.Match, Enabled: true } existing
                && existing.Matches.FirstOrDefault(m => RuleEquivalence.Covers(m, existing.Replace, proposal.Draft.Match, proposal.Draft.Replace)) is { } covering)
            {
                return new ProposalResult(ProposalStatus.AlreadyExists, Existing: new ExistingRule(RuleIds.Normalize(existing.Id), entry.Path, covering));
            }
        }

        GitHubResult<IReadOnlyList<GitRef>> botBranches = await github.ListBranchesAsync(repo, prefix, cancellationToken);
        IEnumerable<string> claimed = entries.Select(e => e.Name)
            .Concat(botBranches.IsSuccess ? botBranches.Value.Select(b => b.Name[prefix.Length..]) : []);
        string id = RuleFilePlacement.NextFreeId(claimed, RuleLayer.Repo);
        string fileName = RuleFilePlacement.FileName(id, proposal.Draft.Title);
        string path = folder + "/" + fileName;
        string branch = prefix + Path.GetFileNameWithoutExtension(fileName);
        string yaml = Render(id, path, proposal.Draft, proposal.Examples);

        CompiledRuleSet compiled = CompiledRuleSet.Create([new RuleFile(path, yaml)]);
        RuleLoadError? problem = compiled.Errors.FirstOrDefault(e => !e.IsWarning);
        if (compiled.Rules.Length != 1 || problem is not null)
        {
            return ProposalResult.Failed($"The rule I worked out doesn't compile, so I didn't open a PR: {problem?.Message ?? "it doesn't load"}");
        }

        ProposedRule rule = new(id, proposal.Draft.Title, path, branch, proposal.BaseBranch, yaml);
        GitHubResult<GitRef> created = await github.CreateBranchAsync(repo, branch, baseBranch.Sha, cancellationToken);
        if (!created.IsSuccess)
        {
            return ProposalResult.Failed($"I couldn't create the branch `{branch}`: {created.Error.Message}");
        }

        GitHubResult<FileCommit> commit = await github.PutFileAsync(repo, branch, path, yaml, Title(rule), cancellationToken);
        if (!commit.IsSuccess)
        {
            await github.DeleteBranchAsync(repo, created.Value, cancellationToken);
            return ProposalResult.Failed($"I couldn't commit `{path}`: {commit.Error.Message}");
        }

        GitHubResult<PullRequestInfo> pull = await github.OpenPullRequestAsync(repo, new NewPullRequest(Title(rule), proposal.Body(rule), branch, proposal.BaseBranch), cancellationToken);
        if (!pull.IsSuccess)
        {
            // Left behind, the branch would keep claiming the rule's id.
            await github.DeleteBranchAsync(repo, created.Value, cancellationToken);
            return ProposalResult.Failed($"I couldn't open the pull request: {pull.Error.Message}");
        }

        LogOpened(logger, repo.FullName, pull.Value.Number, id);
        return new ProposalResult(ProposalStatus.Opened, rule, pull.Value);
    }

    public static string Title(ProposedRule rule) => $"feat(rules): add {rule.Id} {rule.Title}";

    private static string Render(string id, string path, RuleDraft draft, RuleExamples? examples)
    {
        string yaml = RuleFileWriter.Render(id, draft);
        if (examples is null || RuleParser.Parse(path, yaml).Rule is not { } rule)
        {
            return yaml;
        }

        rule.Examples = examples;
        return RuleFileWriter.Render(rule, RuleFileWriter.CreatedByComment(draft));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Opened rule PR #{Number} in {Repository} for {RuleId}")]
    private static partial void LogOpened(ILogger logger, string repository, int number, string ruleId);
}
