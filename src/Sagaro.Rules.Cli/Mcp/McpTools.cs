using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using Sagaro.Rules.Cli.Commands;
using Sagaro.Rules.Cli.Fixing;
using Sagaro.Rules.Cli.Git;
using Sagaro.Rules.Cli.PrScan;
using Sagaro.Rules.Cli.Serve;
using Sagaro.Rules.Cli.Serve.Protocol;
using Sagaro.Rules.Cli.Store;
using Sagaro.Rules.Cli.Workspace;
using Sagaro.Rules.Core.Authoring;
using Sagaro.Rules.Core.Inference;
using Sagaro.Rules.Core.Rules;
using Sagaro.Rules.Core.Store;
using StreamJsonRpc;

namespace Sagaro.Rules.Cli.Mcp;

/// <summary>
/// The MCP tools (docs/claude-code.md): each calls the same handler serve uses, on a headless <see cref="SagaroServer"/> whose
/// workspace stays loaded. <c>create_rule</c> only writes a rule the engine has checked: its examples must pass and the
/// same draft must have been previewed with <c>preview_matches</c> first. <c>claude.mcp: off</c> hides every tool.
/// </summary>
internal sealed class McpTools : IDisposable
{
    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Tool results: as <see cref="CliJson"/>, with \n line ends.</summary>
    private static readonly JsonSerializerOptions TextOptions = new(CliJson.Options) { NewLine = "\n" };

    private readonly SagaroServer _server;
    private readonly CliEnvironment _env;
    private readonly string _directory;
    private readonly ConcurrentDictionary<string, byte> _previewed = new(StringComparer.Ordinal);

    public McpTools(CliEnvironment env, string directory, SagaroServer? server = null)
    {
        _env = env;
        _directory = directory;
        _server = server ?? SagaroServer.StartHeadless(directory, env.Error, env.Store);
    }

    /// <summary>The headless server (the hook pipe shares it).</summary>
    internal SagaroServer Server => _server;

    public void Dispose() => _server.Dispose();

    /// <summary>The settings for this repo (defaults when the store is off).</summary>
    public StoreSettings Settings => _env.Store is { } store ? store.SettingsFor(RepoIdentity.Resolve(_directory).Key) : StoreSettings.Defaults;

    public JsonArray List()
    {
        if (!Settings.Mcp)
        {
            return [];
        }

        return
        [
            Tool("check", "Check code against the repo's and the user's Sagaro rules, like the analyzer would. Without arguments: the whole solution. Use before opening a PR (changedSince: the base branch, e.g. origin/main).",
                Props(("files", ArrayOf("Only these files (every line).")), ("changedSince", Str("Only lines changed since this ref's merge base with HEAD, e.g. origin/main.")), ("wholeFiles", Bool("With changedSince: every finding in a changed file.")))),
            Tool("list_rules", "Every Sagaro rule that applies in this repo with its layer (global, userRepo, userProject from the user's store; repo, project from the repo), status (active, shadowed, duplicate...), message and pattern.", Props()),
            Tool("explain_rule", "One rule in full: its file, layer, what it matches and why, its examples, and whether it runs or is shadowed.", Props(("id", Str("The rule id, e.g. SR0002."))), required: ["id"]),
            Tool("preview_matches", "Run a rule draft (or a bare pattern) over the solution: every place it would flag, with the replacement. Required before create_rule.",
                Props(("rule", Draft()), ("pattern", Str("A bare match pattern, instead of rule.")), ("replace", Str("With pattern: the replacement.")), ("projectPath", Str("For a project rule: its .csproj.")), ("maxResults", Int("At most this many matches (default 50)."))),
                anyOf: ["rule", "pattern"]),
            Tool("infer_rule", "Work out a rule from code before and after a change (deterministic, no LLM): a match/replace draft with placeholders for the shared code.",
                Props(("before", Str("The code as it was.")), ("after", Str("The code as it should be.")), ("path", Str("Optional: a file in the solution, for names and types.")), ("line", Int("With path: zero-based line.")), ("character", Int("With path: zero-based column."))), required: ["before", "after"]),
            Tool("validate_rule", "Parse and compile a rule draft; returns problems by field and the YAML it would write.", Props(("rule", Draft())), required: ["rule"]),
            Tool("run_examples", "Run a draft's examples (bad: exactly one finding, good: none, fix(bad) == good) against a project's references.", Props(("rule", Draft()), ("projectPath", Str("The .csproj (default: the first project the rule applies to)."))), required: ["rule"]),
            Tool("create_rule", "Write a rule file, after the engine has checked it: the same draft must have been previewed with preview_matches, and it needs examples (bad and good) that pass. Default layer: the user's setting (the user repo store layer unless they changed it). Store layers: global, userRepo, userProject; repo layers: repo, project.",
                Props(("rule", Draft()), ("layer", Enum("Where it goes.", "userRepo", "userProject", "global", "repo", "project")), ("projectPath", Str("For project and userProject: the .csproj.")), ("dryRun", Bool("Return the file without writing it."))), required: ["rule"]),
            Tool("discover", "Rules the code already implies: wrappers call sites bypass, inconsistencies, layer leaks. Each suggestion has a ready draft.", Props(("kinds", ArrayOf("unusedWrapper, inconsistency, layerLeak.")))),
            Tool("fix_all", "Apply every replace rule's fix across the solution (one rule with rule). dryRun (default true) returns a diff and changes nothing.", Props(("rule", Str("Only this rule, e.g. SR0001.")), ("dryRun", Bool("Default true.")))),
            Tool("promote", "Move a rule from the user's store into the repo: a repo id (SR0001-SR3999), its examples run, the store copy removed. pr: open a branch and PR instead (needs gh). Only when the user agrees.",
                Props(("id", Str("The store rule, e.g. SR4001.")), ("layer", Enum("repo or project.", "repo", "project")), ("pr", Bool("Open a PR instead of writing into the checkout."))), required: ["id"]),
            Tool("settings", "The user's Sagaro Rules settings for this repo (~/.sagaro/config.yaml with the repo's overrides): which Claude features are on, where new rules go, whether to offer promotion. Skills check this first.", Props()),
            Tool("mine_reviews", "Read PR review comments and group them: suggestion blocks that keep coming back are clustered into ready rule drafts (the PR bot's mining); other comments are listed with the code they're on, and /rule commands are parsed. Give a file of GitHub review comments (gh api repos/O/R/pulls/N/comments --paginate), the same JSON inline, or pasted text.",
                Props(("file", Str("A JSON file of review comments (GitHub's shape).")), ("json", Str("The same JSON, inline.")), ("text", Str("Pasted review comments, one per paragraph or bullet.")), ("repo", Str("The local clone, to read the commented files at their commit (default: the workspace)."))),
                anyOf: ["file", "json", "text"]),
        ];
    }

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
                "check" => await CheckAsync(args, cancellationToken).ConfigureAwait(false),
                "list_rules" => ListCommand.ToJson(RuleInventory.Scan(_directory, _env.Store)),
                "explain_rule" => Explain(Required(args, "id")),
                "preview_matches" => await PreviewAsync(args, cancellationToken).ConfigureAwait(false),
                "infer_rule" => await InferAsync(args, cancellationToken).ConfigureAwait(false),
                "validate_rule" => await _server.ValidateRuleAsync(new ValidateRuleParams { Rule = DraftOf(args) }, cancellationToken).ConfigureAwait(false),
                "run_examples" => await _server.RunExamplesAsync(new RunExamplesParams { Rule = DraftOf(args), ProjectPath = args["projectPath"]?.GetValue<string>() }, cancellationToken).ConfigureAwait(false),
                "create_rule" => await CreateAsync(args, cancellationToken).ConfigureAwait(false),
                "discover" => await _server.DiscoverAsync(new DiscoverParams { Kinds = args["kinds"] is JsonArray k ? [.. k.Select(x => x!.GetValue<string>())] : null }, cancellationToken).ConfigureAwait(false),
                "fix_all" => await FixAllAsync(args, cancellationToken).ConfigureAwait(false),
                "promote" => await PromoteAsync(args, cancellationToken).ConfigureAwait(false),
                "mine_reviews" => await MineAsync(args, cancellationToken).ConfigureAwait(false),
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
            (changes, string? error) = await ChangedLines.SinceAsync(_directory, changedSince, cancellationToken).ConfigureAwait(false);
            if (changes is null)
            {
                throw new ArgumentException(error);
            }
        }
        else if (files is { Length: > 0 })
        {
            changes = ChangedLines.WholeFiles(files.Select(f => Path.GetFullPath(f, _directory)));
        }

        LoadedWorkspace workspace = await _server.WorkspaceAsync(cancellationToken).ConfigureAwait(false);
        Solution solution = _server.CurrentSolution;
        if (files is { Length: > 0 })
        {
            solution = WithDiskText(solution, files.Select(f => Path.GetFullPath(f, _directory)));
        }

        return await CheckCommand.CheckAsync(workspace, solution, changes, wholeFiles || files is { Length: > 0 }, cancellationToken).ConfigureAwait(false);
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
        CheckReport report = await RunCheckAsync(files, args["changedSince"]?.GetValue<string>(), args["wholeFiles"]?.GetValue<bool>() == true, cancellationToken).ConfigureAwait(false);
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
                layerLabel = RuleLayers.ToLabel(e.Rule.Layer),
                status = e.Status.ToString().ToLowerInvariant(),
                hiddenBy = e.HiddenBy is null ? null : inventory.Display(e.HiddenBy),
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
        PreviewMatchesResult result = await _server.PreviewMatchesAsync(parameters, cancellationToken).ConfigureAwait(false);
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

        return await _server.InferRuleAsync(parameters, cancellationToken).ConfigureAwait(false);
    }

    private async Task<object> CreateAsync(JsonObject args, CancellationToken cancellationToken)
    {
        RuleDraftDto draft = DraftOf(args);
        StoreSettings settings = Settings;
        string layerName = args["layer"]?.GetValue<string>() ?? RuleLayers.ToName(settings.NewRuleLayer);
        if (!RuleLayers.TryParse(layerName, out RuleLayer layer))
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
        RunExamplesResult examples = await _server.RunExamplesAsync(new RunExamplesParams { Rule = draft, ProjectPath = projectPath }, cancellationToken).ConfigureAwait(false);
        if (examples.Status != "passed")
        {
            return new ToolFailure("The rule's examples don't pass, so it wasn't written: " + string.Join(" ", examples.Reasons), examples);
        }

        CreateRuleResult created = await _server.CreateRuleAsync(
            new CreateRuleParams { Draft = draft, Layer = RuleLayers.ToName(layer), ProjectPath = projectPath, DryRun = args["dryRun"]?.GetValue<bool>() == true },
            cancellationToken).ConfigureAwait(false);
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
        LoadedWorkspace workspace = await _server.WorkspaceAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<FileFix> fixes = await SolutionFixer.FixAsync(workspace, _server.CurrentSolution, args["rule"]?.GetValue<string>(), cancellationToken).ConfigureAwait(false);
        if (!dryRun)
        {
            SolutionFixer.Write(fixes);
        }

        return new
        {
            dryRun,
            fixes = fixes.Sum(f => f.Total),
            files = fixes.Select(f => new
            {
                path = RepoPath.Relative(workspace.Root, f.Path),
                byRule = f.FixedByRule,
                diff = dryRun ? UnifiedDiff.Create(RepoPath.Relative(workspace.Root, f.Path), f.OldText.ToString(), f.NewText.ToString()) : null,
            }),
        };
    }

    private async Task<object> PromoteAsync(JsonObject args, CancellationToken cancellationToken)
    {
        List<string> argv = ["promote", Required(args, "id"), _directory];
        if (args["layer"]?.GetValue<string>() is { } layer)
        {
            argv.AddRange(["--layer", layer]);
        }

        if (args["pr"]?.GetValue<bool>() == true)
        {
            argv.Add("--pr");
        }

        StringWriter output = new();
        StringWriter error = new();
        CliEnvironment env = new(output, error, _directory, storeHome: _env.StoreHome) { PullRequests = _env.PullRequests };
        int exit = await CliApp.RunAsync([.. argv], env, cancellationToken).ConfigureAwait(false);
        string text = (output.ToString() + error.ToString()).Replace("Loading ", "", StringComparison.Ordinal).Trim();
        return exit == ExitCodes.Ok ? new { promoted = true, output = text } : new ToolFailure(text);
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

    private async Task<object> MineAsync(JsonObject args, CancellationToken cancellationToken)
    {
        if (args["text"]?.GetValue<string>() is { } text)
        {
            List<string> items = [.. text.Replace("\r\n", "\n", StringComparison.Ordinal)
                .Split(["\n\n", "\n- ", "\n* "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(i => i.TrimStart('-', '*', ' '))
                .Where(i => i.Length > 0)];
            return new
            {
                source = "text",
                comments = items.Select(i => new { body = i, command = Command(i) }),
                clusters = System.Array.Empty<object>(),
                next = "Group the comments that ask for the same change, then for each group: infer_rule (before/after) or a match pattern, preview_matches, run_examples, create_rule.",
            };
        }

        string json = args["json"]?.GetValue<string>() ?? await File.ReadAllTextAsync(Path.GetFullPath(Required(args, "file"), _directory), cancellationToken).ConfigureAwait(false);
        (IReadOnlyList<ReviewComment>? comments, string? error) = PrScanner.Parse(json);
        if (comments is null)
        {
            return new ToolFailure(error!);
        }

        string repository = args["repo"]?.GetValue<string>() is { } r ? Path.GetFullPath(r, _directory) : _directory;
        PrScanResult result = PrScanner.Scan(comments, new GitFiles(repository).FileAt);
        return new
        {
            source = "reviewComments",
            total = result.Comments,
            withSuggestions = result.CommentsWithSuggestions,
            clusters = result.Clusters.Select((c, i) => new
            {
                number = i + 1,
                summary = c.Summary,
                c.Reviewers,
                pullRequests = c.Suggestions.Select(s => s.PullRequest).Distinct(),
                before = c.Suggestions[0].Before,
                after = c.Suggestions[0].After,
                draft = ProtocolMapper.FromDraft(c.Draft),
            }),
            comments = comments.Where(c => SuggestionBlocks.Extract(c.Body).Count == 0).Select(c => new
            {
                reviewer = c.User?.Login,
                pullRequest = c.PullRequest,
                file = c.Path,
                line = c.Line ?? c.OriginalLine,
                code = PrScanner.CommentedLines(c.DiffHunk, 1),
                body = c.Body,
                command = Command(c.Body),
            }),
            skipped = result.Skipped,
            next = "Clusters are ready drafts. Group the other comments that ask for the same change and draft a rule per group (match/replace, require or forbid). For every draft: preview_matches, run_examples, then create_rule.",
        };
    }

    private static object? Command(string body) =>
        RuleCommandParser.Parse(body) is { IsCommand: true } parsed
            ? new { severity = parsed.Command?.Severity, message = parsed.Command?.Message, error = parsed.Error }
            : null;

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

    private static JsonObject Tool(string name, string description, JsonObject properties, string[]? required = null, string[]? anyOf = null)
    {
        JsonObject schema = new() { ["type"] = "object", ["properties"] = properties };
        if (required is { Length: > 0 })
        {
            schema["required"] = new JsonArray([.. required.Select(r => JsonValue.Create(r))]);
        }

        string text = anyOf is null ? description : description + $" Give one of: {string.Join(", ", anyOf)}.";
        return new JsonObject { ["name"] = name, ["description"] = text, ["inputSchema"] = schema };
    }

    private static JsonObject Props(params (string Name, JsonObject Schema)[] properties)
    {
        JsonObject result = [];
        foreach ((string name, JsonObject schema) in properties)
        {
            result[name] = schema;
        }

        return result;
    }

    private static JsonObject Str(string description) => new() { ["type"] = "string", ["description"] = description };

    private static JsonObject Bool(string description) => new() { ["type"] = "boolean", ["description"] = description };

    private static JsonObject Int(string description) => new() { ["type"] = "integer", ["description"] = description };

    private static JsonObject ArrayOf(string description) => new() { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["description"] = description };

    private static JsonObject Enum(string description, params string[] values) =>
        new() { ["type"] = "string", ["enum"] = new JsonArray([.. values.Select(v => JsonValue.Create(v))]), ["description"] = description };

    /// <summary>A rule draft (rule format v1, docs/rule-format.md), as serve's RuleDraft.</summary>
    private static JsonObject Draft() => new()
    {
        ["type"] = "object",
        ["description"] = "A rule draft (docs/rule-format.md). Exactly one of match (+ replace, usings), require or forbid.",
        ["properties"] = new JsonObject
        {
            ["title"] = Str("Short name."),
            ["severity"] = Enum("Default warning.", "error", "warning", "info", "hidden"),
            ["message"] = Str("What the diagnostic says: what to do instead. $placeholders$ from match are filled in."),
            ["match"] = Str("A C# pattern with $placeholders$, e.g. string.IsNullOrWhiteSpace($value:string$)."),
            ["replace"] = Str("Optional replacement, e.g. $value$.IsBlank() (gives a code fix)."),
            ["usings"] = ArrayOf("Namespaces the replacement needs."),
            ["require"] = new JsonObject { ["type"] = "object", ["description"] = "{ on: class|method, derivesFrom?, withAttribute?, anyAttribute: [...] }" },
            ["forbid"] = new JsonObject { ["type"] = "object", ["description"] = "{ namespaces: [...] }" },
            ["examples"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject { ["bad"] = Str("Code the rule flags exactly once."), ["good"] = Str("The right way; not flagged; equals the fixed bad example for a replace rule.") },
            },
            ["scope"] = new JsonObject { ["type"] = "object", ["description"] = "{ include?: [globs], exclude?: [globs], projects?: [assembly globs] }" },
        },
    };

    /// <summary>A tool result that is an error the model should read (isError: true).</summary>
    private sealed record ToolFailure(string Message, object? Data = null);
}
