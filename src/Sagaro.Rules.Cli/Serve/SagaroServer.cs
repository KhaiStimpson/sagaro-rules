using System.Diagnostics;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Sagaro.Rules.Cli.Authoring;
using Sagaro.Rules.Cli.Discovery;
using Sagaro.Rules.Cli.Serve.Protocol;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Cli.Testing;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Discovery;
using Sagaro.Rules.Core.Evaluation;
using Sagaro.Rules.Core.Inference;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Core.Scoping;
using StreamJsonRpc;

namespace Sagaro.Rules.Cli.Serve;

/// <summary>
/// <c>sagaro-rules serve</c>: protocol v1 (docs/protocol.md) over JSON-RPC 2.0 with LSP <c>Content-Length</c> framing.
/// <c>initialize</c> answers at once and the workspace loads in the background; every other request waits for it.
/// The server exits on <c>exit</c> or when its input closes.
/// </summary>
internal sealed class SagaroServer : IDisposable
{
    /// <summary>2 adds the user store's layers (docs/protocol.md, "Version 2"); a v1 client still gets v1 behaviour.</summary>
    public const int ProtocolVersion = 2;

    /// <summary>JSON-RPC error code for a draft that isn't valid (<c>data.errors</c> holds ProtocolError[]).</summary>
    public const int InvalidDraftCode = -32001;

    /// <summary>JSON-RPC error code for a request made when the workspace failed to load.</summary>
    public const int WorkspaceNotLoadedCode = -32002;

    private static readonly string[] Methods =
        ["initialize", "shutdown", "previewMatches", "inferRule", "generalizeSelection", "discover", "dismissSuggestion", "createRule", "listRules", "listProjects", "readRule", "runExamples", "validateRule"];

    private static readonly string[] Notifications =
        ["exit", "sagaro/progress", "sagaro/workspaceLoaded", "sagaro/solutionChanged", "sagaro/rulesChanged", "sagaro/didChange", "sagaro/didChangeWatchedFiles"];

    /// <summary>The JSON-RPC connection; null for a headless server (the MCP server calls the handlers in-process).</summary>
    private readonly JsonRpc? _rpc;
    private readonly ServerLog _log;
    private readonly WorkspaceHost _host = new();
    private readonly TaskCompletionSource _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Lock _gate = new();
    private IReadOnlyList<Suggestion> _lastSuggestions = [];
    private InitializeParams? _initialize;
    private ServeFileWatcher? _watcher;
    private ServeFileWatcher? _storeWatcher;
    private int _reloadsWanted;

    private readonly UserStore? _store;

    private SagaroServer(Stream input, Stream output, ServerLog log, UserStore? store)
    {
        _log = log;
        _store = store;
        JsonMessageFormatter formatter = new();
        formatter.JsonSerializer.ContractResolver = new DefaultContractResolver { NamingStrategy = new CamelCaseNamingStrategy { ProcessDictionaryKeys = false } };
        formatter.JsonSerializer.NullValueHandling = NullValueHandling.Ignore;
        _rpc = new JsonRpc(new HeaderDelimitedMessageHandler(output, input, formatter));
        _rpc.AddLocalRpcTarget(this, new JsonRpcTargetOptions { DisposeOnDisconnect = false });
    }

    private SagaroServer(ServerLog log, UserStore? store)
    {
        _log = log;
        _store = store;
    }

    /// <summary>
    /// The same handlers without a JSON-RPC connection, for <c>sagaro-rules mcp</c>: the workspace loads in the background
    /// and stays warm, and the server watches the files itself (nobody forwards edits). Notifications go nowhere.
    /// </summary>
    internal static SagaroServer StartHeadless(string workspace, TextWriter log, UserStore? store, string clientName = "mcp")
    {
        SagaroServer server = new(new ServerLog(log), store);
        server.Initialize(new InitializeParams { Workspace = workspace, ClientName = clientName, ProtocolVersion = ProtocolVersion, WatchFiles = true, WarmUp = true });
        return server;
    }

    /// <summary>The loaded workspace (waits for the load; throws the load error as a <see cref="LocalRpcException"/>).</summary>
    internal Task<LoadedWorkspace> WorkspaceAsync(CancellationToken cancellationToken) => ReadyAsync(cancellationToken);

    /// <summary>True once the workspace has loaded (a check would answer without waiting for the load).</summary>
    internal bool IsLoaded => _initialize is not null && _host.Loaded.IsCompletedSuccessfully;

    /// <summary>The current snapshot (files changed since the load included).</summary>
    internal Solution CurrentSolution => _host.Current.Solution;

    /// <summary>Serves until <c>exit</c> or until <paramref name="input"/> ends.</summary>
    public static async Task<int> RunAsync(Stream input, Stream output, TextWriter log, CancellationToken cancellationToken) =>
        await RunAsync(input, output, log, store: null, cancellationToken).ConfigureAwait(false);

    /// <summary>Serves until <c>exit</c> or until <paramref name="input"/> ends, with <paramref name="store"/>'s rules (null: repo rules only).</summary>
    public static async Task<int> RunAsync(Stream input, Stream output, TextWriter log, UserStore? store, CancellationToken cancellationToken)
    {
        using SagaroServer server = new(new Utf8BomSkippingStream(input), output, new ServerLog(log), store);
        server._log.Info($"sagaro-rules serve {ServerVersion} (protocol {ProtocolVersion})");
        server._rpc!.StartListening();
        using CancellationTokenRegistration registration = cancellationToken.Register(() => server._exit.TrySetResult());
        await Task.WhenAny(server._rpc.Completion, server._exit.Task).ConfigureAwait(false);
        server._log.Info("exiting");
        return ExitCodes.Ok;
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _watcher?.Dispose();
        _storeWatcher?.Dispose();
        _rpc?.Dispose();
        _host.Dispose();
        _lifetime.Dispose();
    }

    [JsonRpcMethod("initialize", UseSingleObjectParameterDeserialization = true)]
    public InitializeResult Initialize(InitializeParams parameters)
    {
        lock (_gate)
        {
            if (_initialize is not null)
            {
                throw new LocalRpcException("The server is already initialized.") { ErrorCode = -32600 };
            }

            _initialize = parameters;
        }

        _log.Info($"initialize from {parameters.ClientName}: {parameters.Workspace} (watchFiles: {parameters.WatchFiles})");
        _ = Task.Run(() => LoadAsync(parameters, _lifetime.Token));
        bool store = _store is not null && parameters.ProtocolVersion >= 2;
        return new InitializeResult
        {
            ProtocolVersion = Math.Clamp(parameters.ProtocolVersion, 1, ProtocolVersion),
            ServerVersion = ServerVersion,
            MsBuildVersion = MSBuildSetup.Version,
            RoslynVersion = typeof(Compilation).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "",
            Capabilities = new ServerCapabilities
            {
                Methods = [.. Methods],
                Notifications = [.. Notifications],
                StoreLayers = store,
                Layers = [.. (store ? RuleLayers.All : [RuleLayer.Repo, RuleLayer.Project]).Select(RuleLayers.ToName)],
            },
        };
    }

    [JsonRpcMethod("shutdown")]
    public object? Shutdown()
    {
        _log.Info("shutdown");
        _watcher?.Dispose();
        _watcher = null;
        _storeWatcher?.Dispose();
        _storeWatcher = null;
        return null;
    }

    [JsonRpcMethod("exit")]
    public void Exit() => _exit.TrySetResult();

    [JsonRpcMethod("sagaro/didChange", UseSingleObjectParameterDeserialization = true)]
    public void DidChange(DidChangeParams parameters)
    {
        if (_host.SetBuffer(parameters.Path, parameters.Text) is { } version)
        {
            Notify("sagaro/solutionChanged", new SolutionChangedParams { Version = version, Paths = [parameters.Path], Reason = "didChange" });
        }
    }

    [JsonRpcMethod("sagaro/didChangeWatchedFiles", UseSingleObjectParameterDeserialization = true)]
    public void DidChangeWatchedFiles(DidChangeWatchedFilesParams parameters) =>
        OnFilesChanged([.. parameters.Changes.Select(c => (c.Path, NormalizeType(c.Type)))]);

    [JsonRpcMethod("previewMatches", UseSingleObjectParameterDeserialization = true)]
    public async Task<PreviewMatchesResult> PreviewMatchesAsync(PreviewMatchesParams parameters, CancellationToken cancellationToken)
    {
        LoadedWorkspace workspace = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        (Solution solution, int version) = _host.Current;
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
        return await PreviewEngine.RunAsync(rule, projects, version, parameters.MaxResults is > 0 ? parameters.MaxResults.Value : PreviewEngine.DefaultMaxResults, cancellationToken).ConfigureAwait(false);
    }

    [JsonRpcMethod("inferRule", UseSingleObjectParameterDeserialization = true)]
    public async Task<InferRuleResult> InferRuleAsync(InferRuleParams parameters, CancellationToken cancellationToken)
    {
        InferenceContext? context = null;
        if (parameters.Context is { } where)
        {
            await ReadyAsync(cancellationToken).ConfigureAwait(false);
            (Document Document, SourceText Text)? located = await LocateAsync(where.Path, cancellationToken).ConfigureAwait(false);
            if (located is { } found && await found.Document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is { } model)
            {
                context = new InferenceContext(model, Offset(found.Text, where.Position));
            }
        }

        InferenceResult inferred = RuleInference.Infer(parameters.Before, parameters.After, context);
        if (!inferred.IsSuccess || inferred.Draft is null)
        {
            string field = inferred.Error?.Contains("after", StringComparison.OrdinalIgnoreCase) == true && inferred.Error?.Contains("before", StringComparison.OrdinalIgnoreCase) != true ? "after" : "before";
            return new InferRuleResult { Errors = [new ProtocolError { Message = inferred.Error ?? "Before and after are the same code, so there's no rule to make.", Field = field }] };
        }

        RuleDraftDto draft = ProtocolMapper.FromDraft(inferred.Draft);
        return new InferRuleResult
        {
            Draft = draft,
            Placeholders = [.. inferred.Bindings.Select(b => new InferredPlaceholder
            {
                Name = b.Placeholder,
                Type = b.Type,
                Text = b.Code,
                Before = [.. b.BeforeSpans.Select(Span)],
                After = [.. b.AfterSpans.Select(Span)],
            })],
            Ambiguities = [.. inferred.Ambiguities.Select(a => new AmbiguityDto
            {
                Message = $"{a.Code} appears more than once in Before. Which reading is the rule?",
                Options = [.. a.Alternatives.Select(o => new AmbiguityOption
                {
                    Label = o.Description,
                    Draft = new RuleDraftDto { Title = draft.Title, Message = draft.Message, Severity = draft.Severity, Match = o.Match, Replace = o.Replace, Usings = draft.Usings },
                })],
            })],
            Notes = inferred.Notes.Count == 0 ? null : [.. inferred.Notes],
        };
    }

    [JsonRpcMethod("generalizeSelection", UseSingleObjectParameterDeserialization = true)]
    public async Task<GeneralizeSelectionResult> GeneralizeSelectionAsync(GeneralizeSelectionParams parameters, CancellationToken cancellationToken)
    {
        await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (await LocateAsync(parameters.Path, cancellationToken).ConfigureAwait(false) is not { } located)
        {
            return new GeneralizeSelectionResult { Errors = [new ProtocolError { Message = $"{Path.GetFileName(parameters.Path)} isn't in the loaded solution." }] };
        }

        SyntaxNode root = (await located.Document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false))!;
        SemanticModel model = (await located.Document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false))!;
        int start = Offset(located.Text, parameters.Range.Start);
        int end = Math.Max(start, Offset(located.Text, parameters.Range.End));
        SyntaxNode covering = root.FindNode(TextSpan.FromBounds(start, end), getInnermostNodeForTie: true);
        string from = $"{Path.GetFileName(parameters.Path)}: {located.Text.ToString(TextSpan.FromBounds(start, end)).Trim()}";
        foreach (SyntaxNode node in covering.AncestorsAndSelf())
        {
            if (node is not (ExpressionSyntax or StatementSyntax or AttributeSyntax) || SelectionGeneralizer.Generalize(node, model, cancellationToken) is not { } pattern)
            {
                if (node is MemberDeclarationSyntax)
                {
                    break;
                }

                continue;
            }

            List<DraftOption> options =
            [
                new DraftOption
                {
                    Label = $"Warn on every {pattern.Display}",
                    Draft = ProtocolMapper.FromDraft(new RuleDraft { Title = $"Don't use {pattern.Display}", Message = $"{pattern.Display} is not allowed here", Match = pattern.Match, CreatedFrom = from }),
                },
            ];
            if (pattern.Symbol is IMethodSymbol method)
            {
                foreach (Wrapper wrapper in WrapperDetector.FindWrappersOf(method, model.Compilation, cancellationToken).Take(1))
                {
                    RuleDraft replace = new()
                    {
                        Title = WrapperMessages.RuleTitle(wrapper),
                        Message = $"Use {wrapper.Replace} instead of {wrapper.WrappedDisplay}",
                        Match = wrapper.Match,
                        Replace = wrapper.Replace,
                        CreatedFrom = from,
                    };
                    if (wrapper.Usings.Length > 0)
                    {
                        replace.Usings.Add(wrapper.Usings);
                    }

                    options.Add(new DraftOption { Label = $"Replace with {wrapper.Replace.Replace("$", "", StringComparison.Ordinal)} everywhere", Draft = ProtocolMapper.FromDraft(replace) });
                }
            }

            return new GeneralizeSelectionResult { Draft = options[0].Draft, Display = pattern.Display, Alternatives = options };
        }

        return new GeneralizeSelectionResult
        {
            Errors = [new ProtocolError { Message = "Select a call, a property or field, a 'new', a statement or an attribute: that's what a rule can match." }],
        };
    }

    [JsonRpcMethod("discover", UseSingleObjectParameterDeserialization = true)]
    public async Task<DiscoverResult> DiscoverAsync(DiscoverParams? parameters, CancellationToken cancellationToken)
    {
        LoadedWorkspace workspace = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        bool includeDismissed = parameters?.IncludeDismissed == true;
        Notify("sagaro/progress", new ProgressParams { Stage = "discover", Message = "Looking for rules your code already follows" });
        IReadOnlyList<Suggestion> suggestions = await DiscoveryService.RunAsync(workspace, _host.Current.Solution, includeDismissed: true, cancellationToken).ConfigureAwait(false);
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

    [JsonRpcMethod("dismissSuggestion", UseSingleObjectParameterDeserialization = true)]
    public async Task<DismissSuggestionResult> DismissSuggestionAsync(DismissSuggestionParams parameters, CancellationToken cancellationToken)
    {
        LoadedWorkspace workspace = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        Suggestion? suggestion;
        lock (_gate)
        {
            suggestion = _lastSuggestions.FirstOrDefault(s => s.Id == parameters.Id);
        }

        suggestion ??= (await DiscoveryService.RunAsync(workspace, _host.Current.Solution, includeDismissed: true, cancellationToken).ConfigureAwait(false)).FirstOrDefault(s => s.Id == parameters.Id);
        if (suggestion is null)
        {
            throw new LocalRpcException("That suggestion no longer applies. Run discovery again to refresh the list.") { ErrorCode = -32602 };
        }

        // A new dismissed.yaml only reaches the analyzer once the projects re-evaluate their AdditionalFiles.
        bool created = !File.Exists(DiscoveryService.DismissalPath(workspace.Root));
        string path = DiscoveryService.Dismiss(workspace.Root, suggestion, parameters.Reason);
        Notify("sagaro/rulesChanged", new RulesChangedParams { Paths = [path] });
        return new DismissSuggestionResult
        {
            ProjectsToReload = created ? [.. RuleCreator.ProjectsUnderRoot(workspace.Root, workspace.ProjectsIn(_host.Current.Solution))] : [],
        };
    }

    [JsonRpcMethod("createRule", UseSingleObjectParameterDeserialization = true)]
    public async Task<CreateRuleResult> CreateRuleAsync(CreateRuleParams parameters, CancellationToken cancellationToken)
    {
        LoadedWorkspace workspace = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        if (!RuleLayers.TryParse(parameters.Layer, out RuleLayer layer) || (RuleLayers.IsStore(layer) && !SeesStore))
        {
            throw InvalidDraft([new ProtocolError { Field = "layer", Message = SeesStore ? $"'{parameters.Layer}' isn't a layer." : "The user store is off, so the rule can go in the repo or a project only." }]);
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

        RuleCreation created = RuleCreator.Create(parameters.Draft, layer, parameters.ProjectPath, workspace.Root, workspace.ProjectsIn(_host.Current.Solution), parameters.DryRun == true, headerComment: null, SeesStore ? workspace.Rules : null);
        if (created.Error is not null)
        {
            throw InvalidDraft([new ProtocolError { Message = created.Error }]);
        }

        if (parameters.DryRun != true)
        {
            Notify("sagaro/rulesChanged", new RulesChangedParams { Paths = [created.Path] });
        }

        return new CreateRuleResult { Id = created.Id, Path = created.Path, Content = created.Content, ProjectsToReload = [.. created.ProjectsToReload] };
    }

    [JsonRpcMethod("listRules", UseSingleObjectParameterDeserialization = true)]
    public async Task<ListRulesResult> ListRulesAsync(object? parameters = null, CancellationToken cancellationToken = default)
    {
        _ = parameters;
        LoadedWorkspace workspace = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        Dictionary<string, RuleSummary> byPath = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, RuleFileError> errors = new(StringComparer.Ordinal);
        HashSet<string> projectDirectories = new(workspace.ProjectsIn(_host.Current.Solution).Select(p => Path.GetDirectoryName(p.FilePath) ?? "").Select(d => d.Replace('\\', '/').TrimEnd('/')), StringComparer.OrdinalIgnoreCase);
        foreach (Project project in workspace.ProjectsIn(_host.Current.Solution))
        {
            IReadOnlyList<RuleFile> files = SeesStore ? workspace.Rules.FilesFor(project) : ProjectRules.FilesFor(project);
            RuleLoadResult loaded = RuleLoader.Load(files);
            foreach (RuleLoadError error in CompiledRuleSet.Create(loaded).Errors)
            {
                errors.TryAdd(error.Path + "|" + error.Line + "|" + error.Message, ProtocolMapper.ToFileError(error));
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
                        ShadowedBy = loaded.Shadowed.FirstOrDefault(x => string.Equals(x.Shadowed.Path, rule.Path, StringComparison.OrdinalIgnoreCase))?.By.Path,
                        Enabled = rule.Enabled,
                        Kind = ProtocolMapper.Camel(rule.Kind.ToString()),
                        Projects = [],
                        OverriddenBy = [],
                    };
                    byPath[file.Path] = summary;
                }

                if (effective.TryGetValue(id, out Rule? winner) && string.Equals(winner.Path, file.Path, StringComparison.OrdinalIgnoreCase))
                {
                    if (CompiledScope.Create(rule).AppliesToProject(project.AssemblyName) && !summary.Projects!.Contains(project.AssemblyName))
                    {
                        summary.Projects.Add(project.AssemblyName);
                    }
                }
                else if (effective.TryGetValue(id, out Rule? other) && !summary.OverriddenBy!.Contains(other.Path, StringComparer.OrdinalIgnoreCase))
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

    [JsonRpcMethod("listProjects", UseSingleObjectParameterDeserialization = true)]
    public async Task<ListProjectsResult> ListProjectsAsync(object? parameters = null, CancellationToken cancellationToken = default)
    {
        _ = parameters;
        LoadedWorkspace workspace = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        return new ListProjectsResult
        {
            Projects = [.. workspace.ProjectsIn(_host.Current.Solution)
                .Where(p => p.FilePath is not null)
                .DistinctBy(p => p.FilePath, StringComparer.OrdinalIgnoreCase)
                .Select(p => new ProjectInfoDto { Name = p.AssemblyName, Path = p.FilePath! })],
        };
    }

    [JsonRpcMethod("readRule", UseSingleObjectParameterDeserialization = true)]
    public async Task<ReadRuleResult> ReadRuleAsync(ReadRuleParams parameters, CancellationToken cancellationToken)
    {
        LoadedWorkspace workspace = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        string path = Path.GetFullPath(parameters.Path);
        if (!File.Exists(path))
        {
            throw new LocalRpcException($"{Path.GetFileName(path)} doesn't exist any more.") { ErrorCode = -32602 };
        }

        string text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        RuleParseResult parsed = RuleParser.Parse(path, text);
        if (parsed.Rule is not { } rule)
        {
            throw new LocalRpcException($"{Path.GetFileName(path)} has no id, so it can't be edited here. Add a line like 'id: SR0001'.") { ErrorCode = -32602 };
        }

        // Where the file is decides its layer: a store folder, a project's .sagaro, or the root's.
        IReadOnlyList<Project> all = workspace.ProjectsIn(_host.Current.Solution);
        RuleFile? known = SeesStore ? all.SelectMany(workspace.Rules.FilesFor).FirstOrDefault(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)) : null;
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

    [JsonRpcMethod("runExamples", UseSingleObjectParameterDeserialization = true)]
    public async Task<RunExamplesResult> RunExamplesAsync(RunExamplesParams parameters, CancellationToken cancellationToken)
    {
        LoadedWorkspace workspace = await ReadyAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<Project> projects = workspace.ProjectsIn(_host.Current.Solution);
        string baseDirectory = parameters.ProjectPath is { Length: > 0 } p ? Path.GetDirectoryName(Path.GetFullPath(p))! : workspace.Root;
        DraftRule draft = DraftRule.Create(parameters.Rule, baseDirectory);
        if (draft.Rule is null || draft.Errors.Count > 0)
        {
            return new RunExamplesResult { Status = "failed", Errors = [.. draft.Errors], Reasons = [.. draft.Errors.Select(e => e.Message)] };
        }

        Project? project = projects.FirstOrDefault(x => parameters.ProjectPath is not null && string.Equals(x.FilePath, Path.GetFullPath(parameters.ProjectPath), StringComparison.OrdinalIgnoreCase))
            ?? projects.FirstOrDefault(x => CompiledScope.Create(draft.Rule).AppliesToProject(x.AssemblyName))
            ?? (projects.Count > 0 ? projects[0] : null);
        if (project is null)
        {
            return new RunExamplesResult { Status = "skipped", Reasons = ["There's no C# project to compile the examples against."] };
        }

        RuleTestOutcome outcome = await RuleTestRunner.RunRuleAsync(draft.Rule, project, cancellationToken).ConfigureAwait(false);
        return new RunExamplesResult { Status = ProtocolMapper.Camel(outcome.Status.ToString()), Reasons = [.. outcome.Reasons], Project = outcome.Project };
    }

    [JsonRpcMethod("validateRule", UseSingleObjectParameterDeserialization = true)]
    public ValidateRuleResult ValidateRule(ValidateRuleParams parameters, CancellationToken cancellationToken)
    {
        string root = _host.Loaded.IsCompletedSuccessfully ? _host.Workspace.Root : Directory.GetCurrentDirectory();
        cancellationToken.ThrowIfCancellationRequested();
        DraftRule draft = DraftRule.Create(parameters.Rule, root);
        return new ValidateRuleResult { Valid = draft.Errors.Count == 0, Errors = [.. draft.Errors], Warnings = [.. draft.Warnings], Content = draft.File.Text };
    }

    /// <summary>A rule, baseline, dismissal or settings file in the store, or a new folder there (not its msbuild/ folder).</summary>
    internal static bool IsStoreRuleFile(string path)
    {
        string p = path.Replace('\\', '/');
        // A new folder counts too: on Linux a file written into a just-created folder can arrive before the folder is watched.
        return !p.Contains("/msbuild/", StringComparison.OrdinalIgnoreCase)
            && (RuleLoader.IsYaml(p) || p.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || Directory.Exists(path));
    }

    /// <summary>True when the user store is on and the client speaks protocol 2 (a v1 client never sees store layers).</summary>
    private bool SeesStore => _store is not null && (_initialize?.ProtocolVersion ?? 0) >= 2;

    private static string ServerVersion =>
        typeof(SagaroServer).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    private static LocalRpcException InvalidDraft(IReadOnlyList<ProtocolError> errors) => new(errors.Count == 1
        ? errors[0].Message
        : $"The rule has {errors.Count} problems: {errors[0].Message}")
    {
        ErrorCode = InvalidDraftCode,
        ErrorData = new { errors },
    };

    private static TextSpanDto Span(TextSpan span) => new() { Start = span.Start, Length = span.Length };

    private static int Offset(SourceText text, PositionDto position)
    {
        int line = Math.Clamp(position.Line, 0, text.Lines.Count - 1);
        TextLine textLine = text.Lines[line];
        return textLine.Start + Math.Clamp(position.Character, 0, textLine.End - textLine.Start);
    }

    private static string NormalizeType(string type) => type switch
    {
        "1" => "created",
        "3" => "deleted",
        "created" or "deleted" => type,
        _ => "changed",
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

    private async Task<(Document Document, SourceText Text)?> LocateAsync(string path, CancellationToken cancellationToken)
    {
        Solution solution = _host.Current.Solution;
        DocumentId? id = solution.GetDocumentIdsWithFilePath(Path.GetFullPath(path)).FirstOrDefault();
        if (id is null || solution.GetDocument(id) is not { } document)
        {
            return null;
        }

        return (document, await document.GetTextAsync(cancellationToken).ConfigureAwait(false));
    }

    private async Task<LoadedWorkspace> ReadyAsync(CancellationToken cancellationToken)
    {
        if (_initialize is null)
        {
            throw new LocalRpcException("Send initialize first.") { ErrorCode = -32002 };
        }

        try
        {
            await _host.Loaded.WaitAsync(cancellationToken).ConfigureAwait(false);
            return _host.Workspace;
        }
        catch (WorkspaceLoadException e)
        {
            throw new LocalRpcException(e.Message) { ErrorCode = WorkspaceNotLoadedCode };
        }
    }

    private async Task LoadAsync(InitializeParams parameters, CancellationToken cancellationToken)
    {
        Stopwatch watch = Stopwatch.StartNew();
        Notify("sagaro/progress", new ProgressParams { Stage = "load", Message = $"Loading {Path.GetFileName(parameters.Workspace.TrimEnd('/', '\\'))}" });
        WorkspaceLoadResult result;
        try
        {
            result = await WorkspaceLoader.LoadAsync(parameters.Workspace, Directory.GetCurrentDirectory(), new Progress(this), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            result = WorkspaceLoadResult.Failure($"The workspace didn't load: {e.Message}", ExitCodes.LoadFailed);
            _log.Error(e.ToString());
        }

        if (result.Workspace is not { } workspace)
        {
            _log.Error(result.Error!);
            _host.SetFailed(result.Error!);
            Notify("sagaro/workspaceLoaded", new WorkspaceLoadedParams { Workspace = parameters.Workspace, LoadMs = watch.ElapsedMilliseconds, Error = result.Error });
            return;
        }

        workspace.Rules = RuleSources.For(_store, workspace.Root);
        _host.SetLoaded(workspace);
        IReadOnlyList<Project> projects = workspace.Projects;
        _log.Info($"loaded {projects.Count} projects in {watch.ElapsedMilliseconds} ms");

        // Watch before saying the workspace loaded, so a change the client makes right after that isn't missed.
        if (parameters.WatchFiles)
        {
            _watcher = new ServeFileWatcher(workspace.Root, OnFilesChanged, () => _ = ReloadAsync("refresh"));
        }

        // Store files live outside the workspace, so no client forwards their changes: the server watches the store itself.
        if (SeesStore && _store is { } userStore && Directory.Exists(userStore.Home))
        {
            _storeWatcher = new ServeFileWatcher(
                userStore.Home,
                changes => Notify("sagaro/rulesChanged", new RulesChangedParams { Paths = [.. changes.Select(c => c.Path)] }),
                () => { },
                IsStoreRuleFile);
        }

        Notify("sagaro/workspaceLoaded", new WorkspaceLoadedParams
        {
            Workspace = workspace.TargetPath,
            ProjectCount = projects.Count,
            DocumentCount = projects.Sum(p => p.DocumentIds.Count),
            LoadMs = watch.ElapsedMilliseconds,
            Diagnostics = [.. workspace.Diagnostics.Select(d => new WorkspaceDiagnosticDto
            {
                Kind = d.StartsWith("error: ", StringComparison.Ordinal) ? "failure" : "warning",
                Message = d[(d.IndexOf(':', StringComparison.Ordinal) + 2)..],
            })],
            ProjectsNotLoaded = workspace.ProjectsNotLoaded.Count == 0 ? null : [.. workspace.ProjectsNotLoaded],
            Store = SeesStore && workspace.Rules is { Store: { } store, Repo: { } repo } ? new StoreInfoDto { Home = store.Home, RepoKey = repo.Key, RepoRoot = repo.Root } : null,
        });

        if (parameters.WarmUp != false)
        {
            await WarmUpAsync(projects, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task WarmUpAsync(IReadOnlyList<Project> projects, CancellationToken cancellationToken)
    {
        Stopwatch watch = Stopwatch.StartNew();
        int done = 0;
        foreach (Project project in projects)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false);
            Notify("sagaro/progress", new ProgressParams { Stage = "warmUp", Message = $"Compiled {project.Name}", Done = ++done, Total = projects.Count });
        }

        _log.Info($"warm-up compiled {projects.Count} projects in {watch.ElapsedMilliseconds} ms");
    }

    private void OnFilesChanged(IReadOnlyList<(string Path, string Type)> changes)
    {
        List<(string Path, string Type)> sources = [.. changes.Where(c => WorkspaceHost.Classify(c.Path) == ChangeKind.Source)];
        List<string> rules = [.. changes.Where(c => WorkspaceHost.Classify(c.Path) == ChangeKind.Rules).Select(c => c.Path)];
        bool reload = changes.Any(c => WorkspaceHost.Classify(c.Path) == ChangeKind.Project);
        if (rules.Count > 0)
        {
            Notify("sagaro/rulesChanged", new RulesChangedParams { Paths = rules });
        }

        if (reload)
        {
            _ = ReloadAsync("projectReloaded");
        }
        else if (sources.Count > 0 && _host.Loaded.IsCompletedSuccessfully && _host.ApplyDiskChanges(sources) is { } version)
        {
            Notify("sagaro/solutionChanged", new SolutionChangedParams { Version = version, Paths = [.. sources.Select(s => s.Path)], Reason = "fileChanged" });
        }
    }

    /// <summary>Reloads the projects in the background (a project file changed, or the watcher overflowed).</summary>
    private async Task ReloadAsync(string reason)
    {
        // One reload at a time: a change during a reload might have come too late for it, so it gets another one after.
        if (!_host.Loaded.IsCompletedSuccessfully || Interlocked.Increment(ref _reloadsWanted) > 1)
        {
            return;
        }

        int handled;
        do
        {
            handled = Volatile.Read(ref _reloadsWanted);
            await ReloadOnceAsync(reason).ConfigureAwait(false);
        }
        while (!_lifetime.IsCancellationRequested && Interlocked.Add(ref _reloadsWanted, -handled) > 0);
    }

    private async Task ReloadOnceAsync(string reason)
    {
        try
        {
            LoadedWorkspace current = _host.Workspace;
            WorkspaceLoadResult reloaded = await WorkspaceLoader.LoadPathAsync(current.TargetPath, progress: null, _lifetime.Token).ConfigureAwait(false);
            if (reloaded.Workspace is { } workspace)
            {
                workspace.Rules = RuleSources.For(_store, workspace.Root);
                int version = _host.Replace(workspace);
                Notify("sagaro/solutionChanged", new SolutionChangedParams { Version = version, Paths = [workspace.TargetPath], Reason = reason });
            }
            else
            {
                _log.Error("reload failed: " + reloaded.Error);
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
        catch (Exception e)
        {
            _log.Error("reload failed: " + e);
        }
    }

    private void Notify(string method, object parameters)
    {
        _ = NotifyAsync(method, parameters);
    }

    private async Task NotifyAsync(string method, object parameters)
    {
        if (_rpc is null)
        {
            return;
        }

        try
        {
            await _rpc.NotifyWithParameterObjectAsync(method, parameters).ConfigureAwait(false);
        }
        catch (Exception e) when (e is ConnectionLostException or ObjectDisposedException)
        {
            _log.Info($"{method} not sent: the client is gone");
        }
    }

    private sealed class Progress(SagaroServer server) : IProgress<string>
    {
        public void Report(string value) => server.Notify("sagaro/progress", new ProgressParams { Stage = "load", Message = value });
    }
}
