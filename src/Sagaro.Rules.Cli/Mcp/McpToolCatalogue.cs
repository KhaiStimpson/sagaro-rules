using System.Text.Json.Nodes;

namespace Sagaro.Rules.Cli.Mcp;

/// <summary>What <c>tools/list</c> answers: each tool's name, description and input schema (docs/claude-code.md).</summary>
internal static class McpToolCatalogue
{
    public static JsonArray All() =>
    [
        Tool("check", "Check code against the repo's and the user's Sagaro rules, like the analyzer would. Without arguments: the whole solution. Use before opening a PR (changedSince: the base branch, e.g. origin/main).",
            Props(("files", ArrayOf("Only these files (every line).")), ("changedSince", Str("Only lines changed since this ref's merge base with HEAD, e.g. origin/main.")), ("wholeFiles", Bool("With changedSince: every finding in a changed file.")))),
        Tool("list_rules", "Every Sagaro rule that applies in this repo with its layer (global, userRepo, userProject from the user's store; pack from a NuGet rule pack; repo, project from the repo), status (active, shadowed, duplicate...), message and pattern.", Props()),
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
}
