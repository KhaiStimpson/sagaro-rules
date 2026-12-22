using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Authoring;
using Sagaro.Rules.Cli.Checking;
using Sagaro.Rules.Cli.Commands;
using Sagaro.Rules.Cli.Fixing;
using Sagaro.Rules.Cli.Git;
using Sagaro.Rules.Cli.Serve;
using Sagaro.Rules.Cli.Serve.Protocol;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Core.Store;
using StreamJsonRpc;

namespace Sagaro.Rules.Cli.Mcp;

/// <summary>
/// The MCP tools (docs/claude-code.md): most call the same <see cref="RuleWorkbench"/> serve uses, on a workspace that
/// stays loaded. <c>create_rule</c> only writes a rule the engine has checked: its examples must pass and the
/// same draft must have been previewed with <c>preview_matches</c> first. <c>claude.mcp: off</c> hides every tool.
/// </summary>
internal sealed class McpTools : IDisposable
{
    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Tool results: as <see cref="CliJson"/>, with \n line ends.</summary>
    private static readonly JsonSerializerOptions TextOptions = new(CliJson.Options) { NewLine = "\n" };

    private readonly WorkspaceSession _session;
    private readonly RuleWorkbench _workbench;
    private readonly RuleDrafter _drafter;
    private readonly CliEnvironment _env;
    private readonly string _directory;
    private readonly ConcurrentDictionary<string, byte> _previewed = new(StringComparer.Ordinal);

    public McpTools(CliEnvironment env, string directory)
    {
        _env = env;
        _directory = directory;
        _session = new WorkspaceSession(new ServerLog(env.Error), env.Store, notify: (_, _) => { });
        _workbench = new RuleWorkbench(_session);
        _drafter = new RuleDrafter(_session);

        // Nobody forwards edits here, so the session watches the files itself.
        _session.Start(new InitializeParams { Workspace = directory, ClientName = "mcp", ProtocolVersion = SagaroServer.ProtocolVersion, WatchFiles = true, WarmUp = true });
    }

    /// <summary>The warm workspace.</summary>
    internal WorkspaceSession Session => _session;

    public void Dispose() => _session.Dispose();

    /// <summary>The settings for this repo (defaults when the store is off).</summary>
    public StoreSettings Settings => _env.Store is { } store ? store.SettingsFor(RepoIdentity.Resolve(_directory).Key) : StoreSettings.Defaults;

    public JsonArray List() => Settings.Mcp ? McpToolCatalogue.All() : [];

    public async Task<JsonNode> CallAsync(string name, JsonObject args, CancellationToken cancellationToken)
    {
        if (!Settings.Mcp)
        {
            return Fail("The Sagaro Rules MCP tools are switched off (claude.mcp: off). Turn them on with: sagaro-rules config set claude.mcp on");
        }

        try
        {
            object result = name switch
            {
                "check" => await CheckAsync(args, cancellationToken),
                "list_rules" => ListCommand.ToJson(RuleInventory.Scan(_directory, _env.Store)),
                "explain_rule" => Explain(Required(args, "id")),
                "preview_matches" => await PreviewAsync(args, cancellationToken),
                "infer_rule" => await InferAsync(args, cancellationToken),
                "validate_rule" => _workbench.ValidateRule(new ValidateRuleParams { Rule = DraftOf(args) }, cancellationToken),
                "run_examples" => await _workbench.RunExamplesAsync(new RunExamplesParams { Rule = DraftOf(args), ProjectPath = args["projectPath"]?.GetValue<string>() }, cancellationToken),
                "create_rule" => await CreateAsync(args, cancellationToken),
                "discover" => await _workbench.DiscoverAsync(new DiscoverParams { Kinds = args["kinds"] is JsonArray k ? [.. k.Select(x => x!.GetValue<string>())] : null }, cancellationToken),
                "fix_all" => await FixAllAsync(args, cancellationToken),
                "promote" => await PromoteAsync(args, cancellationToken),
                "mine_reviews" => await MineReviewsAsync(args, cancellationToken),
                "settings" => SettingsJson(),
                _ => throw new McpException(-32602, $"There's no tool '{name}'."),
            };
            return result is ToolFailure failure ? Fail(failure.Message, failure.Data) : Ok(result);
        }
        catch (LocalRpcException e)
        {
            return Fail(e.Message, e.ErrorData);
        }
        catch (Exception e) when (IsToolFailure(e))
        {
            return Fail(e.Message);
        }
    }

    /// <summary>
    /// Failures a tool call can expect, which the model should read as the tool's answer: bad or missing arguments
    /// (wrong JSON types included), files that aren't there or can't be read, and a workspace that isn't ready. Anything
    /// else is a bug, and McpServer answers it as a JSON-RPC error (the server keeps running either way).
    /// </summary>
    private static bool IsToolFailure(Exception e) =>
        e is ArgumentException or FormatException or JsonException or IOException or UnauthorizedAccessException or InvalidOperationException;

    /// <summary>The same check the CLI runs, on the warm snapshot (used by the tool and by the hooks' pipe).</summary>
    internal async Task<CheckReport> RunCheckAsync(string[]? files, string? changedSince, bool wholeFiles, CancellationToken cancellationToken)
    {
        ChangedLines? changes = null;
        if (changedSince is not null)
        {
            (changes, string? error) = await ChangedLines.SinceAsync(_directory, changedSince, cancellationToken);
            if (changes is null)
            {
                throw new ArgumentException(error);
            }
        }
        else if (files is { Length: > 0 })
        {
            changes = ChangedLines.WholeFiles(files.Select(f => Path.GetFullPath(f, _directory)));
        }

        LoadedWorkspace workspace = await _session.WorkspaceAsync(cancellationToken);
        Solution solution = _session.Current.Solution;
        if (files is { Length: > 0 })
        {
            solution = WithDiskText(solution, files.Select(f => Path.GetFullPath(f, _directory)));
        }

        return await SolutionCheck.RunAsync(workspace, solution, changes, wholeFiles || files is { Length: > 0 }, cancellationToken);
    }

    /// <summary>
    /// <paramref name="solution"/> with the named files as they are on disk now. The file watcher catches up only after a
    /// quiet period, and a check right after an edit (the post-edit hook) must see the edit.
    /// </summary>
    internal static Solution WithDiskText(Solution solution, IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            if (!File.Exists(path))
            {
                continue;
            }

            string? text = null;
            foreach (DocumentId id in solution.GetDocumentIdsWithFilePath(path))
            {
                text ??= File.ReadAllText(path);
                if (solution.GetDocument(id)?.TryGetText(out Microsoft.CodeAnalysis.Text.SourceText? current) == true && current.ToString() == text)
                {
                    continue;
                }

                solution = solution.WithDocumentText(id, Microsoft.CodeAnalysis.Text.SourceText.From(text));
            }
        }

        return solution;
    }

    private async Task<object> CheckAsync(JsonObject args, CancellationToken cancellationToken)
    {
        string[]? files = args["files"] is JsonArray f ? [.. f.Select(x => x!.GetValue<string>())] : null;
        CheckReport report = await RunCheckAsync(files, args["changedSince"]?.GetValue<string>(), args["wholeFiles"]?.GetValue<bool>() == true, cancellationToken);
        return new
        {
            summary = report.Findings.Count == 0 ? "No rule violations." : $"{report.Findings.Count} rule violation(s), {report.Findings.Count(x => x.Severity == "error")} error(s).",
            findings = report.Findings.Select(x => new { file = RepoPath.Relative(_directory, x.Path), x.Line, x.Column, x.Severity, x.RuleId, x.Message, layer = RuleLayers.ToName(x.Layer), fix = x.Replacement }),
            baselined = report.Baselined,
            report.Warnings,
        };
    }

#pragma warning disable CA1859 // returns either the explanation or a failure
    private object Explain(string id)
    {
        RuleInventory inventory = RuleInventory.Scan(_directory, _env.Store);
        List<InventoryRule> entries = [.. inventory.Rules.Where(r => r.Rule.Id == RuleIds.Normalize(id))];
        if (entries.Count == 0)
        {
            return new ToolFailure($"There's no rule {RuleIds.Normalize(id)} here. list_rules shows them.");
        }

        return new
        {
            id = RuleIds.Normalize(id),
            files = entries.Select(e => new
            {
                layer = RuleLayers.ToName(e.Rule.Layer),
                pack = e.Rule.Pack,
                layerLabel = RuleLayers.ToLabel(e.Rule.Layer),
                status = e.Status.ToString().ToLowerInvariant(),
                hiddenBy = e.HiddenBy is null ? null : inventory.Display(e.HiddenBy),
                turnsOn = e.TurnsOn is null ? null : inventory.Display(e.TurnsOn),
                file = inventory.Display(e.Rule),
                path = e.Rule.Path,
                appliesTo = inventory.AppliesTo(e),
                text = File.Exists(e.Rule.Path) ? File.ReadAllText(e.Rule.Path) : null,
                inStore = e.Rule.IsFromStore,
                promote = e.Rule.IsFromStore ? $"sagaro-rules promote {e.Rule.Id} (or the promote tool) moves it into the repo." : null,
            }),
            help = RuleIds.DefaultHelpUrl(id),
        };
    }
#pragma warning restore CA1859

    private async Task<object> PreviewAsync(JsonObject args, CancellationToken cancellationToken)
    {
        RuleDraftDto? draft = args["rule"] is JsonObject ? DraftOf(args) : null;
        PreviewMatchesParams parameters = new()
        {
            Rule = draft,
            Pattern = draft is null ? args["pattern"]?.GetValue<string>() : null,
            Replace = draft is null ? args["replace"]?.GetValue<string>() : null,
            ProjectPath = args["projectPath"]?.GetValue<string>(),
            MaxResults = args["maxResults"]?.GetValue<int>() ?? 50,
        };
        PreviewMatchesResult result = await _workbench.PreviewMatchesAsync(parameters, cancellationToken);
        if (result.Errors.Count == 0)
        {
            _previewed[PreviewKey(draft ?? new RuleDraftDto { Match = parameters.Pattern, Replace = parameters.Replace })] = 0;
        }

        return result;
    }

    private async Task<object> InferAsync(JsonObject args, CancellationToken cancellationToken)
    {
        InferRuleParams parameters = new() { Before = Required(args, "before"), After = Required(args, "after") };
        if (args["path"]?.GetValue<string>() is { } path)
        {
            parameters.Context = new InferenceContextDto
            {
                Path = Path.GetFullPath(path, _directory),
                Position = new PositionDto { Line = args["line"]?.GetValue<int>() ?? 0, Character = args["character"]?.GetValue<int>() ?? 0 },
            };
        }

        return await _drafter.InferRuleAsync(parameters, cancellationToken);
    }

    private async Task<object> CreateAsync(JsonObject args, CancellationToken cancellationToken)
    {
        RuleDraftDto draft = DraftOf(args);
        StoreSettings settings = Settings;
        string layerName = args["layer"]?.GetValue<string>() ?? RuleLayers.ToName(settings.NewRuleLayer);
        if (!RuleLayers.TryParse(layerName, out RuleLayer layer) || layer == RuleLayer.Pack)
        {
            return new ToolFailure($"'{layerName}' isn't a layer: use userRepo, userProject, global, repo or project.");
        }

        if (!_previewed.ContainsKey(PreviewKey(draft)))
        {
            return new ToolFailure("Preview this draft with preview_matches first (same match, replace and scope) and show the user where it matches; then create it.");
        }

        if (string.IsNullOrWhiteSpace(draft.Examples?.Bad) || string.IsNullOrWhiteSpace(draft.Examples?.Good))
        {
            return new ToolFailure("Give the rule examples: examples.bad (code it must flag exactly once) and examples.good (the right way, which it must not flag). They are its tests.");
        }

        string? projectPath = args["projectPath"]?.GetValue<string>() is { } p ? Path.GetFullPath(p, _directory) : null;
        RunExamplesResult examples = await _workbench.RunExamplesAsync(new RunExamplesParams { Rule = draft, ProjectPath = projectPath }, cancellationToken);
        if (examples.Status != "passed")
        {
            return new ToolFailure("The rule's examples don't pass, so it wasn't written: " + string.Join(" ", examples.Reasons), examples);
        }

        CreateRuleResult created = await _workbench.CreateRuleAsync(
            new CreateRuleParams { Draft = draft, Layer = RuleLayers.ToName(layer), ProjectPath = projectPath, DryRun = args["dryRun"]?.GetValue<bool>() == true },
            cancellationToken);
        bool store = RuleLayers.IsStore(layer);
        return new
        {
            created.Id,
            created.Path,
            layer = RuleLayers.ToName(layer),
            examples = $"passed against {examples.Project}",
            created.Content,
            next = store && settings.OfferPromote
                ? $"It's in the user's store, so it applies only on their machine. Offer to promote it into the repo (promote tool, id {created.Id}) so the team and CI get it."
                : store ? "It's in the user's store." : "It's in the repo: commit it and open a PR.",
        };
    }

    private async Task<object> FixAllAsync(JsonObject args, CancellationToken cancellationToken)
    {
        bool dryRun = args["dryRun"]?.GetValue<bool>() ?? true;
        LoadedWorkspace workspace = await _session.WorkspaceAsync(cancellationToken);
        IReadOnlyList<FileFix> fixes = await SolutionFixer.FixAsync(workspace, _session.Current.Solution, args["rule"]?.GetValue<string>(), cancellationToken);
        if (!dryRun)
        {
            SolutionFixer.Write(fixes);
        }

        return SolutionFixer.ToJson(workspace.Root, fixes, dryRun);
    }

    private async Task<object> PromoteAsync(JsonObject args, CancellationToken cancellationToken)
    {
        string id = Required(args, "id");
        RuleLayer? layer = null;
        if (args["layer"]?.GetValue<string>() is { } layerName)
        {
            if (layerName is not ("repo" or "project"))
            {
                return new ToolFailure($"'{layerName}' isn't a layer a rule can be promoted to: use repo or project.");
            }

            layer = layerName == "project" ? RuleLayer.Project : RuleLayer.Repo;
        }

        StringWriter output = new();
        StringWriter error = new();
        int exit = await RulePromoter.PromoteAsync(_env.With(output, error, _directory), new PromoteRequest(id, _directory, layer, PullRequest: args["pr"]?.GetValue<bool>() == true), cancellationToken);
        string text = (output.ToString() + error.ToString()).Replace("Loading ", "", StringComparison.Ordinal).Trim();
        return exit == ExitCodes.Ok ? new { promoted = true, output = text } : new ToolFailure(text);
    }

    private async Task<object> MineReviewsAsync(JsonObject args, CancellationToken cancellationToken)
    {
        if (args["text"]?.GetValue<string>() is { } text)
        {
            return ReviewMining.FromText(text);
        }

        string json = args["json"]?.GetValue<string>() ?? await File.ReadAllTextAsync(Path.GetFullPath(Required(args, "file"), _directory), cancellationToken);
        return ReviewMining.FromJson(json, args["repo"]?.GetValue<string>() is { } r ? Path.GetFullPath(r, _directory) : _directory);
    }

    private object SettingsJson()
    {
        StoreSettings settings = Settings;
        return new
        {
            store = _env.Store?.Home,
            storeEnabled = _env.Store is not null,
            settings = StoreSettings.Known.ToDictionary(s => s.Key, s => settings.Get(s.Key)),
            problems = settings.Problems,
        };
    }

    /// <summary>What a preview has to have covered for create_rule to accept the draft: what it matches, not how it is worded.</summary>
    private static string PreviewKey(RuleDraftDto draft) => JsonSerializer.Serialize(new
    {
        match = Squash(draft.Match),
        replace = Squash(draft.Replace),
        draft.Require,
        draft.Forbid,
        draft.Scope,
    });

    private static string Squash(string? s) => new([.. (s ?? "").Where(c => !char.IsWhiteSpace(c))]);

    private static RuleDraftDto DraftOf(JsonObject args) =>
        args["rule"] is JsonObject rule
            ? rule.Deserialize<RuleDraftDto>(ReadOptions) ?? throw new ArgumentException("'rule' is empty.")
            : throw new ArgumentException("Give the rule draft as 'rule': { title, severity, message, match, replace, examples: { bad, good }, ... }.");

    private static string Required(JsonObject args, string name) =>
        args[name]?.GetValue<string>() is { Length: > 0 } value ? value : throw new ArgumentException($"'{name}' is required.");

    private static JsonObject Ok(object value) => new()
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = JsonSerializer.Serialize(value, TextOptions) }),
        ["isError"] = false,
    };

    private static JsonObject Fail(string message, object? data = null) => new()
    {
        ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = data is null ? message : message + "\n" + JsonSerializer.Serialize(data, TextOptions) }),
        ["isError"] = true,
    };
}

/// <summary>A tool result that is an error the model should read (isError: true).</summary>
internal sealed record ToolFailure(string Message, object? Data = null);
