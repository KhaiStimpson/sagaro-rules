using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Authoring;
using Sagaro.Rules.Cli.Discovery;
using Sagaro.Rules.Cli.Serve.Protocol;
using Sagaro.Rules.Cli.Testing;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Discovery;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Core.Scoping;
using StreamJsonRpc;

namespace Sagaro.Rules.Cli.Serve;

/// <summary>
/// What can be done with rules on a loaded workspace: preview, validate, test and create a draft, list and read the rule
/// files, discover and dismiss suggestions. serve's requests and the MCP tools both come here. A request that can't be
/// met throws the <see cref="LocalRpcException"/> the client gets.
/// </summary>
internal sealed class RuleWorkbench(WorkspaceSession session)
{
    private readonly Lock _gate = new();
    private IReadOnlyList<Suggestion> _lastSuggestions = [];

    public async Task<PreviewMatchesResult> PreviewMatchesAsync(PreviewMatchesParams parameters, CancellationToken cancellationToken)
    {
        LoadedWorkspace workspace = await session.WorkspaceAsync(cancellationToken);
        (Solution solution, int version) = session.Current;
        RuleDraftDto draft = parameters.Rule ?? DraftRule.FromPattern(parameters.Pattern ?? "", parameters.Replace);
        if (parameters.Rule is not null && parameters.Replace is not null)
        {
            draft.Replace = parameters.Replace;
        }

        if (string.IsNullOrWhiteSpace(draft.Match) && draft.Require is null && draft.Forbid is null)
        {
            return new PreviewMatchesResult { SolutionVersion = version, Errors = [new ProtocolError { Field = "match", Message = "Type the code to look for, e.g. string.IsNullOrWhiteSpace($value$)." }] };
        }

        string baseDirectory = parameters.ProjectPath is { Length: > 0 } project ? Path.GetDirectoryName(Path.GetFullPath(project))! : workspace.Root;
        DraftRule rule = DraftRule.Create(draft, baseDirectory);
        IReadOnlyList<Project> projects = Filter(workspace.ProjectsIn(solution), parameters.Projects);
        return await PreviewEngine.RunAsync(rule, projects, version, parameters.MaxResults is > 0 ? parameters.MaxResults.Value : PreviewEngine.DefaultMaxResults, cancellationToken);
    }

    public ValidateRuleResult ValidateRule(ValidateRuleParams parameters, CancellationToken cancellationToken)
    {
        string root = session.IsLoaded ? session.Workspace.Root : Directory.GetCurrentDirectory();
        cancellationToken.ThrowIfCancellationRequested();
        DraftRule draft = DraftRule.Create(parameters.Rule, root);
        return new ValidateRuleResult { Valid = draft.Errors.Count == 0, Errors = [.. draft.Errors], Warnings = [.. draft.Warnings], Content = draft.File.Text };
    }

    public async Task<RunExamplesResult> RunExamplesAsync(RunExamplesParams parameters, CancellationToken cancellationToken)
    {
        LoadedWorkspace workspace = await session.WorkspaceAsync(cancellationToken);
        IReadOnlyList<Project> projects = workspace.ProjectsIn(session.Current.Solution);
        string baseDirectory = parameters.ProjectPath is { Length: > 0 } p ? Path.GetDirectoryName(Path.GetFullPath(p))! : workspace.Root;
        DraftRule draft = DraftRule.Create(parameters.Rule, baseDirectory);
        if (draft.Rule is null || draft.Errors.Count > 0)
        {
            return new RunExamplesResult { Status = "failed", Errors = [.. draft.Errors], Reasons = [.. draft.Errors.Select(e => e.Message)] };
        }

        Project? project = RuleTestRunner.ProjectFor(draft.Rule, projects, parameters.ProjectPath is { } wanted ? Path.GetFullPath(wanted) : null);
        if (project is null)
        {
            return new RunExamplesResult { Status = "skipped", Reasons = ["There's no C# project to compile the examples against."] };
        }

        RuleTestOutcome outcome = await RuleTestRunner.RunRuleAsync(draft.Rule, project, cancellationToken);
        return new RunExamplesResult { Status = ProtocolMapper.Camel(outcome.Status.ToString()), Reasons = [.. outcome.Reasons], Project = outcome.Project };
    }

    public async Task<CreateRuleResult> CreateRuleAsync(CreateRuleParams parameters, CancellationToken cancellationToken)
    {
        LoadedWorkspace workspace = await session.WorkspaceAsync(cancellationToken);
        if (!RuleLayers.TryParse(parameters.Layer, out RuleLayer layer) || layer == RuleLayer.Pack || (RuleLayers.IsStore(layer) && !session.SeesStore))
        {
            throw InvalidDraft([new ProtocolError { Field = "layer", Message = layer == RuleLayer.Pack ? "A rule pack's files belong to its package. Override the rule in the repo or project layer." : session.SeesStore ? $"'{parameters.Layer}' isn't a layer." : "The user store is off, so the rule can go in the repo or a project only." }]);
        }

        if (RuleLayers.IsProjectLayer(layer) && string.IsNullOrWhiteSpace(parameters.ProjectPath))
        {
            throw InvalidDraft([new ProtocolError { Field = "projectPath", Message = "Pick the project this rule is for." }]);
        }

        string baseDirectory = RuleLayers.IsProjectLayer(layer) ? Path.GetDirectoryName(Path.GetFullPath(parameters.ProjectPath!))! : workspace.Rules.Repo is { } repo && RuleLayers.IsStore(layer) ? repo.Root : workspace.Root;
        DraftRule draft = DraftRule.Create(parameters.Draft, baseDirectory);
        if (draft.Errors.Count > 0)
        {
            throw InvalidDraft(draft.Errors);
        }

        RuleCreation created = RuleCreator.Create(parameters.Draft, layer, parameters.ProjectPath, workspace.Root, workspace.ProjectsIn(session.Current.Solution), parameters.DryRun == true, headerComment: null, session.SeesStore ? workspace.Rules : null);
        if (created.Error is not null)
        {
            throw InvalidDraft([new ProtocolError { Message = created.Error }]);
        }

        if (parameters.DryRun != true)
        {
            session.Notify("sagaro/rulesChanged", new RulesChangedParams { Paths = [created.Path] });
        }

        return new CreateRuleResult { Id = created.Id, Path = created.Path, Content = created.Content, ProjectsToReload = [.. created.ProjectsToReload] };
    }

    public async Task<ListRulesResult> ListRulesAsync(CancellationToken cancellationToken)
    {
        LoadedWorkspace workspace = await session.WorkspaceAsync(cancellationToken);
        Dictionary<string, RuleSummary> byPath = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, RuleFileError> errors = new(StringComparer.Ordinal);
        foreach (Project project in workspace.ProjectsIn(session.Current.Solution))
        {
            IReadOnlyList<RuleFile> files = session.SeesStore ? workspace.Rules.FilesFor(project) : ProjectRules.FilesFor(project);
            RuleLoadResult loaded = RuleLoader.Load(files);
            foreach (RuleLoadError error in CompiledRuleSet.Create(loaded).Errors)
            {
                errors.TryAdd(error.Key, ProtocolMapper.ToFileError(error));
            }

            Dictionary<string, Rule> effective = loaded.Rules.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);
            foreach (Rule rule in loaded.All)
            {
                RuleFile file = files.First(f => string.Equals(f.Path, rule.Path, StringComparison.OrdinalIgnoreCase));

                string id = RuleIds.Normalize(rule.Id);
                if (!byPath.TryGetValue(file.Path, out RuleSummary? summary))
                {
                    summary = new RuleSummary
                    {
                        Id = id,
                        Title = rule.Title,
                        Severity = rule.Severity,
                        Path = file.Path,
                        Layer = RuleLayers.ToName(rule.Layer),
                        Pack = rule.Pack,
                        ShadowedBy = loaded.Shadowed.FirstOrDefault(x => string.Equals(x.Shadowed.Path, rule.Path, StringComparison.OrdinalIgnoreCase))?.By.Path,
                        Enabled = rule.Enabled,
                        Kind = ProtocolMapper.Camel(rule.Kind.ToString()),
                        Projects = [],
                        OverriddenBy = [],
                    };
                    byPath[file.Path] = summary;
                }

                // Another project may have switched an off-by-default pack rule on.
                summary.Enabled |= rule.Enabled;
                summary.TurnsOn ??= rule.TurnsOn?.Path;

                if (effective.TryGetValue(id, out Rule? winner) && string.Equals(winner.Path, file.Path, StringComparison.OrdinalIgnoreCase))
                {
                    if (CompiledScope.Create(rule).AppliesToProject(project.AssemblyName) && !summary.Projects!.Contains(project.AssemblyName))
                    {
                        summary.Projects.Add(project.AssemblyName);
                    }
                }
                else if (rule.TurnsOn is null && (winner ?? SwitchedOffBy(rule, loaded)) is { } other && !summary.OverriddenBy!.Contains(other.Path, StringComparer.OrdinalIgnoreCase))
                {
                    summary.OverriddenBy!.Add(other.Path);
                }
            }
        }

        return new ListRulesResult
        {
            Rules = [.. byPath.Values.OrderBy(r => r.Id, StringComparer.Ordinal).ThenBy(r => r.Path, StringComparer.OrdinalIgnoreCase)],
            Errors = [.. errors.Values],
        };
    }

    /// <summary>The higher layer's <c>enabled: false</c> file that keeps <paramref name="rule"/> from running, when nothing with its id runs.</summary>
    private static Rule? SwitchedOffBy(Rule rule, RuleLoadResult loaded) =>
        loaded.All
            .Where(r => !r.Enabled && RuleLayers.Precedence(r.Layer) > RuleLayers.Precedence(rule.Layer) && string.Equals(r.Id, rule.Id, StringComparison.OrdinalIgnoreCase))
            .MaxBy(r => RuleLayers.Precedence(r.Layer));

    public async Task<ReadRuleResult> ReadRuleAsync(ReadRuleParams parameters, CancellationToken cancellationToken)
    {
        LoadedWorkspace workspace = await session.WorkspaceAsync(cancellationToken);
        string path = Path.GetFullPath(parameters.Path);
        if (!File.Exists(path))
        {
            throw new LocalRpcException($"{Path.GetFileName(path)} doesn't exist any more.") { ErrorCode = ErrorCodes.InvalidParams };
        }

        string text = await File.ReadAllTextAsync(path, cancellationToken);
        RuleParseResult parsed = RuleParser.Parse(path, text);
        if (parsed.Rule is not { } rule)
        {
            throw new LocalRpcException($"{Path.GetFileName(path)} has no id, so it can't be edited here. Add a line like 'id: SR0001'.") { ErrorCode = ErrorCodes.InvalidParams };
        }

        // Where the file is decides its layer: a store folder, a project's .sagaro, or the root's. A pack's file reads as a repo
        // rule: saving the draft writes the repo's override of it.
        IReadOnlyList<Project> all = workspace.ProjectsIn(session.Current.Solution);
        RuleFile? known = session.SeesStore ? all.SelectMany(workspace.Rules.FilesFor).FirstOrDefault(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)) : null;
        string baseDirectory = (known?.BaseDirectory ?? rule.BaseDirectory).Replace('/', Path.DirectorySeparatorChar).TrimEnd(Path.DirectorySeparatorChar);
        RuleLayer layer = known?.Layer is { } storeLayer && RuleLayers.IsStore(storeLayer) ? storeLayer : RuleLayer.Repo;
        Project? project = (layer == RuleLayer.Repo || layer == RuleLayer.UserProject)
            ? all.FirstOrDefault(p => p.FilePath is not null && string.Equals(Path.GetDirectoryName(p.FilePath), baseDirectory, StringComparison.OrdinalIgnoreCase))
            : null;
        if (layer == RuleLayer.Repo && project is not null)
        {
            layer = RuleLayer.Project;
        }

        return new ReadRuleResult
        {
            Draft = ProtocolMapper.FromRule(rule),
            Layer = RuleLayers.ToName(layer),
            ProjectPath = project?.FilePath,
            Errors = [.. parsed.Errors.Select(e => ProtocolMapper.ToError(e, text))],
        };
    }

    public async Task<ListProjectsResult> ListProjectsAsync(CancellationToken cancellationToken)
    {
        LoadedWorkspace workspace = await session.WorkspaceAsync(cancellationToken);
        return new ListProjectsResult
        {
            Projects = [.. workspace.ProjectsIn(session.Current.Solution)
                .Where(p => p.FilePath is not null)
                .DistinctBy(p => p.FilePath, StringComparer.OrdinalIgnoreCase)
                .Select(p => new ProjectInfoDto { Name = p.AssemblyName, Path = p.FilePath! })],
        };
    }

    public async Task<DiscoverResult> DiscoverAsync(DiscoverParams? parameters, CancellationToken cancellationToken)
    {
        LoadedWorkspace workspace = await session.WorkspaceAsync(cancellationToken);
        bool includeDismissed = parameters?.IncludeDismissed == true;
        session.Notify("sagaro/progress", new ProgressParams { Stage = "discover", Message = "Looking for rules your code already follows" });
        IReadOnlyList<Suggestion> suggestions = await DiscoveryService.RunAsync(workspace, session.Current.Solution, includeDismissed: true, cancellationToken);
        lock (_gate)
        {
            _lastSuggestions = suggestions;
        }

        IReadOnlySet<string> dismissed = DiscoveryService.Dismissed(workspace);
        HashSet<string>? kinds = parameters?.Kinds is { Count: > 0 } k ? new HashSet<string>(k, StringComparer.OrdinalIgnoreCase) : null;
        return new DiscoverResult
        {
            Suggestions = [.. suggestions
                .Where(s => includeDismissed || !dismissed.Contains(s.Id))
                .Select(s => ProtocolMapper.FromSuggestion(s, dismissed.Contains(s.Id)))
                .OfType<SuggestionDto>()
                .Where(s => kinds is null || kinds.Contains(s.Kind))],
        };
    }

    public async Task<DismissSuggestionResult> DismissSuggestionAsync(DismissSuggestionParams parameters, CancellationToken cancellationToken)
    {
        LoadedWorkspace workspace = await session.WorkspaceAsync(cancellationToken);
        Suggestion? suggestion;
        lock (_gate)
        {
            suggestion = _lastSuggestions.FirstOrDefault(s => s.Id == parameters.Id);
        }

        suggestion ??= (await DiscoveryService.RunAsync(workspace, session.Current.Solution, includeDismissed: true, cancellationToken)).FirstOrDefault(s => s.Id == parameters.Id);
        if (suggestion is null)
        {
            throw new LocalRpcException("That suggestion no longer applies. Run discovery again to refresh the list.") { ErrorCode = ErrorCodes.InvalidParams };
        }

        // A new dismissed.yaml only reaches the analyzer once the projects re-evaluate their AdditionalFiles.
        bool created = !File.Exists(DiscoveryService.DismissalPath(workspace.Root));
        string path = DiscoveryService.Dismiss(workspace, suggestion, parameters.Reason, inStore: false);
        session.Notify("sagaro/rulesChanged", new RulesChangedParams { Paths = [path] });
        return new DismissSuggestionResult
        {
            ProjectsToReload = created ? [.. RuleCreator.ProjectsUnderRoot(workspace.Root, workspace.ProjectsIn(session.Current.Solution))] : [],
        };
    }

    private static LocalRpcException InvalidDraft(IReadOnlyList<ProtocolError> errors) => new(errors.Count == 1
        ? errors[0].Message
        : $"The rule has {errors.Count} problems: {errors[0].Message}")
    {
        ErrorCode = ErrorCodes.InvalidDraft,
        ErrorData = new { errors },
    };

    private static IReadOnlyList<Project> Filter(IReadOnlyList<Project> projects, List<string>? wanted)
    {
        if (wanted is not { Count: > 0 })
        {
            return projects;
        }

        return [.. projects.Where(p => wanted.Any(w =>
            string.Equals(w, p.AssemblyName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(w, p.Name, StringComparison.OrdinalIgnoreCase)
            || (p.FilePath is not null && string.Equals(Path.GetFullPath(w), p.FilePath, StringComparison.OrdinalIgnoreCase))))];
    }
}
