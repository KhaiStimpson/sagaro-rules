# Sagaro Rules — design

> Make your team's unwritten coding rules into real Roslyn analyzers and code fixes, without writing analyzer code.

What Sagaro Rules is, how it fits together, and the decisions behind it. What has shipped is in the [changelog](../CHANGELOG.md). IDEs: Visual Studio 2026, VS Code (C# Dev Kit).

## Decisions (2026-12-10)

| Question | Decision |
|---|---|
| Name | **Sagaro Rules**, part of the Sagaro dev-tools brand (Sagaro + product name). Package `Sagaro.Rules`, diagnostic prefix `SR`, CLI `sagaro-rules`. |
| Rule location | `.sagaro/rules/*.yaml` (not `.rules/`: Zed already uses a `.rules` file at repo root). `.sagaro/` also holds `baseline/` and `dismissed.yaml`. |
| PR platform | **GitHub** (GitHub App for the PR bot). |
| Rule packs | **Built** ([packs.md](packs.md)): a NuGet package of rule files, ranked between the user store and the repo. `pack diff` isn't built. |
| NuGet feed / repo layout | **NuGet.org**, from 0.2.0, for `Sagaro.Rules` and `Sagaro.Rules.Essentials`, published by the release workflow ([releasing.md](releasing.md)). |
| Brand surfaces (README, docs site, icon, Marketplace listing) | Sagaro brand: cream `#F4EFE5`, slate `#34495A`, sand, rust `#A4513B`; Georgia headlines; no Gauge sky blue. Icon: the Sagaro kelpie crop with its own product symbol and tile colour (symbol still to be chosen). |
| UI inside the tool (extension panels, rule editor, discovery list) | **Gauge** (`KhaiStimpson/gauge-design-kit`): dark-first greys, sky-blue accent only for links, focus and the primary action, severity always written as text, **no rust**. Webview panels load Gauge's `theme.css`/`components.css`. Native IDE UI (lightbulb, Error List) stays the host's own. The IDE owns the window, settings, About, theme and keybindings: see [the webview README, "Sagaro standard: host-owned parts"](../extensions/webview/README.md#sagaro-standard-host-owned-parts). |
| Voice | Sagaro's: a plain answer first, the evidence one click away. For example, a diagnostic says what to do and names the rule file it came from. |

### Decisions made while building 0.1.0

| Question | Decision |
|---|---|
| How the extensions reach Roslyn | **A local JSON-RPC server, `sagaro-rules serve`, bundled in each extension.** JSON-RPC 2.0 over stdio with LSP `Content-Length` framing; no port, no firewall prompt, lifetime tied to the IDE. Framework-dependent, launched as `dotnet server/sagaro-rules.dll serve`; resolution order: setting → bundled → `sagaro-rules` on PATH. ([why](#71-the-server), [protocol](protocol.md)) |
| Extension UI | **One webview for both IDEs** (`extensions/webview`, Preact + Gauge): a VS Code webview panel, and WebView2 in a VS tool window. The VS host serves the page and assets itself from `WebResourceRequested` on `https://sagaro-rules.local/`. |
| New rule files in the IDE | **Touch each affected `.csproj` (timestamp only) after creating a rule**, so the project system re-evaluates the `.sagaro/rules/**` glob. Verified in VS Code (the new rule fires about a second later; without it, never) and in VS 2026 (a new repo-layer rule shows within seconds of the touch). VS Code offers a C# server restart if the rule still isn't showing after ~10 s. |
| Server start in VS 2026 | **Start when a solution has fully loaded, but only if it uses Sagaro Rules**: a `.sagaro` folder at or above the solution folder (up to the repo root) or up to three levels below. Other solutions start it on the first command or when the tool window opens. Options: *When the solution uses a `.sagaro` folder* (default), *Always*, *On demand*. Loading a solution costs memory like a build (eShop ≈ 700 MB). |
| One team rule, several spellings | **`match` can be a list** of patterns sharing one id, message, severity, scope and examples (Bookings F1). One `replace` applies to all of them; per-pattern `replace` is not supported (F10). |
| Typed placeholders | **Match by conversion**: identity, reference or boxing, so `$t:System.Threading.Tasks.Task$` covers `Task<T>`; open generics (`Task<>`, `IEnumerable<>`) match any construction. A type that doesn't resolve is an SR9999 per rule per project (F2). |
| Baseline identity | **Fingerprint** = SHA-256 of rule id, repo-relative file, enclosing member, the matched code's tokens, and its occurrence index among identical matches. Survives line shifts and reformatting; moving code makes it new, so errors lean towards showing. ([cli](cli.md#fingerprints)) |
| Dismissed suggestions | **`.sagaro/dismissed.yaml`**, a sorted list in the rule-file YAML subset (id, title, optional `dismissedBy` and `reason`), read by the CLI and, as an AdditionalFile, by SR9000. Suggestion ids are a hash of what the suggestion is about, never of its counts. |
| Name of the compiled rules type | **`CompiledRuleSet`**, not `RuleSet`, to avoid the clash with `Microsoft.CodeAnalysis.RuleSet`. |
| YAML schema in VS 2026 | VS 2026's YAML editor runs Red Hat's yaml-language-server with fixed settings and **has no schema hook except the `# yaml-language-server: $schema=` modeline** in the file. Rule files that Sagaro Rules writes start with that line (`RuleFileWriter.SchemaModeline`), and the VS extension's *Add YAML Schema Line to Rule Files* adds it to existing ones. VS Code also gets the schema through the Red Hat YAML extension. |
| Help links | Every diagnostic has one: `SR9000` and `SR9999` link to their own pages, every rule id to the shared [rule page](diagnostics/rule.md), and a rule's `helpUrl` wins. |

### Decisions for the user store and Claude Code (2026-12-10)

The full design is [store.md](store.md); the Claude Code side is [extensions/claude](../extensions/claude/README.md).

| Question | Decision |
|---|---|
| Rules without the package or a `.sagaro` folder | **A user store at `~/.sagaro`** (`SAGARO_HOME` overrides it) with three layers under the repo's two: global → user repo → user project → (rule packs) → repo → project. A higher layer replaces the same id. Baselines and `dismissed.yaml` get store equivalents, merged with the repo's. |
| Precedence | **Explicit layers, not path depth.** Every rule file is loaded with its layer (`RuleFile.Layer`; `SagaroLayer` metadata on `AdditionalFiles` for the analyzer). Files without a layer keep the old depth rule, and among in-repo files the deepest `.sagaro` folder still wins. `SagaroRoot` and its `.git` boundary are unchanged: the store is a separate lookup by repo key. |
| Repo key | **The normalized `origin` URL** (`github.com/owner/repo`), so clones and worktrees share rules; a hash of the root path without a remote. `~/.sagaro/repos.yaml` indexes keys to names and paths. |
| Ids | New repo and project rules take `SR0001`–`SR3999`; new store rules `SR4000`–`SR4999`; rule packs `SR5000`–`SR8999`, in blocks of 100. `promote` renumbers into the repo range. |
| Shadowing | A repo rule with a store rule's id shadows it, and `check` warns. A store rule identical to a repo rule is skipped (no double reports after `promote --pr` or `adopt`). |
| Settings | **`~/.sagaro/config.yaml`, overridden per repo by `~/.sagaro/repos/<key>/config.yaml`.** Nothing in the repo. Every feature can be switched off. Defaults: findings reach Claude mechanically (the post-edit check is on, the pre-PR check reports only) and the rules stay out of the prompt (MCP tools only; a SessionStart summary is the alternative); silencing an SR rule asks the user. |
| Local builds | The package adds the store's rules to local builds (opt out: `SagaroRulesUseStore=false`). `sagaro-rules install-local` adds them, and the analyzer, to repos without the package through MSBuild's per-user `ImportBefore` folder, only in repos linked to the store and never twice. CI has no store. |
| Claude Code | **A plugin in `extensions/claude`** (the repo is also its marketplace) that bundles the published CLI: the MCP server (`sagaro-rules mcp`, a thin layer over serve's handlers), hooks (session rules, pre-PR check, silencing guard, optional post-edit check), and the skills `/sagaro-from-reviews` and `/sagaro-rule`. Rules Claude creates go to the store after the engine has checked them, with an offer to promote. |
| Personal rules capped at `info` (section 6, earlier plan) | **Dropped.** Store rules keep their severity and can fail a local build; CI can't see them, which is the point of `promote`. |

---

## 1. Problem

Every team has rules that live in people's heads and in PR comments:

- "We have `IsBlank()`, stop calling `string.IsNullOrWhiteSpace` directly."
- "Don't use `DateTime.Now`, inject `IClock`."
- "Never `new HttpClient()`, use `IHttpClientFactory`."
- "The Domain project must not touch EF Core."

Roslyn can enforce all of these, but writing an analyzer means syntax trees, the semantic model, descriptors, a code fix provider, a separate project, packaging and test harnesses. That's too much ceremony for a one-line rule, so the rule never gets written and reviewers keep leaving the same comment.

**Sagaro Rules makes a rule cost about as much as the PR comment it replaces.**

## 2. Goals and non-goals

### Goals

1. **Create a rule from code you can see.** Highlight `string.IsNullOrWhiteSpace(x)` → *Create Sagaro rule* → done.
2. **Rules are data, not code.** Small YAML files in the repo that are reviewed in PRs, with no recompile and no IDE restart.
3. **Runs everywhere Roslyn runs.** VS 2026, VS Code (C# Dev Kit), Rider and `dotnet build` in CI. The engine is a normal analyzer NuGet package.
4. **Warn, error or fix.** A rule can flag only (ban) or flag and offer a code fix (replace), and fix-all works across the solution.
5. **Grows over time.** Discovery suggests rules from the codebase, the PR bot proposes rules from review comments, and rule packs share rules across repos.
6. **Layers:** rule packs → repo (global) → project, with `.editorconfig` for overrides.
7. **Deterministic.** No LLM, no API keys and no subscriptions. The same input always produces the same rule.

### Non-goals (decided)

- **Rules declared in code** (e.g. `[PreferOver]` attributes on methods). They pollute production code, so rules live only in rule files.
- **Time-bombed severity** (warning becomes error on a date).
- **LLM-assisted authoring.** Not required, and not part of the core. Could be an optional plugin one day, never a dependency.
- Replacing general-purpose analyzer suites (Roslynator, the .NET analyzers). Sagaro Rules is for *your* rules.

## 3. Concepts

| Term | Meaning |
|---|---|
| **Rule** | One YAML file: id, title, severity, `match` pattern, optional `replace` template. |
| **Pattern** | A C# expression with **placeholders**, e.g. `string.IsNullOrWhiteSpace($value:string$)`. |
| **Placeholder** | `$name$` (any expression) or `$name:Type$` (expression of that type). The same name used twice must bind to equivalent code. |
| **Ban rule** | A rule without `replace`. It only reports. |
| **Replace rule** | A rule with `replace`. It reports and offers a code fix. |
| **Layer** | Where a rule comes from: the user store, a pack, the repo or the project. |
| **Rule pack** | A NuGet package that contains only rule files ([packs.md](packs.md)). |
| **Suggestion** | A rule that discovery or the PR bot proposes but nobody has accepted yet. |

## 4. Rule file format

Rules live in `.sagaro/rules/` folders, one rule per file, named `<id>-<slug>.yaml`.

**The full format (v1) is specified in [rule-format.md](rule-format.md)**: `examples`, `scope`, `helpUrl`, `enabled`, and the `require` / `forbid` rule kinds, plus the YAML subset the engine reads and the SR9999 problems it reports. Editors validate rule files with [`schema/sagaro-rule.schema.json`](../schema/sagaro-rule.schema.json). The short version:

```yaml
id: SR0001
title: Use IsBlank() instead of string.IsNullOrWhiteSpace
severity: warning            # error | warning | info | hidden
message: "Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace"
match: "string.IsNullOrWhiteSpace($value:string$)"
replace: "$value$.IsBlank()" # optional: omit for a ban rule
usings:                      # namespaces the replacement needs; added only when missing
  - Contoso.Orders.Extensions
```

### Diagnostic IDs: a deliberate constraint

Roslyn requires an analyzer to declare **every diagnostic ID up front** (`SupportedDiagnostics`), before it has seen any rule files. The engine therefore declares a **fixed pool of IDs**, and each rule claims one ID from the pool (`SR0001`–`SR8999`; the prototype used `SR0001`–`SR0999`).

- Why not a single shared ID? Per-rule IDs are what make `.editorconfig` overrides, `#pragma warning disable SR0042` and `<NoWarn>` work the way developers expect.
- `SR0001`–`SR4999` are for repo, project and store rules, and `SR5000`–`SR8999` for rule packs, where each pack reserves a block of 100 in [`packs/registry.yaml`](../packs/registry.yaml) so packs never collide with each other or with repo rules.
- Reserved: `SR9000` = rule suggestion (discovery), `SR9999` = invalid rule file.

## 5. Pattern language and matching

Patterns are **parsed as real C#** (placeholders are swapped for identifiers first), and matching is **semantic, not textual**:

1. **Index:** each pattern is indexed by its root kind and key name (`Invocation:IsNullOrWhiteSpace`, `MemberAccess:Now`, `ObjectCreation:HttpClient`). The analyzer only looks at syntax nodes whose name matches, which keeps keystroke-time cost near zero for unrelated code.
2. **Structural match:** the pattern and candidate trees are walked together. Placeholders bind to sub-expressions. Callee receivers are *not* compared textually, so `string.`, `String.`, `System.String.` and `using static` all reach step 3.
3. **Type constraints:** `$x:string$` checks that the bound expression's type converts to the type (identity, reference or boxing conversion; open generics match any construction).
4. **Symbol check:** the pattern, with bound code substituted in, is **speculatively bound at the candidate's position**, and the resulting symbol must equal the candidate's symbol. This is what makes matching robust against aliases, `using static` and extension-vs-static call forms, and it rejects an unrelated `MyThing.IsNullOrWhiteSpace`.

`match` can also be a list of patterns that share the rule (see [rule-format.md](rule-format.md#several-patterns-one-rule)). Supported pattern roots: method invocations, member access (properties and fields), object creation (also target-typed `new()`), identifiers, `?.` access, `await`, binary and unary operators and literals (e.g. `$s$.Count() > 0`, `""`), one statement, and one attribute. Besides `match` there are "must have" rules (`require`: every controller has `[Authorize]`) and layer rules (`forbid`: "Domain must not use EF"). Index keys: binary patterns by operator family plus the name (or literal kind) of an operand, unary by operator plus operand name, literals by literal kind, statements by statement kind (plus the called name for an expression statement), attributes by attribute name without the suffix; target-typed `new()` and aliased attributes are the only candidates that need the semantic model to find their key. Step 4 checks every call, member access, `new` and attribute the structural walk pairs up, not just the root. The matching rules (`?.`, named arguments, lambdas, constants) are in [rule-format.md](rule-format.md#how-patterns-match).

### Replacement

- The template is filled with the bound code. Complex expressions are parenthesised automatically (`(a ?? b).IsBlank()`).
- Trivia (comments, whitespace) of the replaced node is preserved, and the result is formatted.
- `usings` are added only if the replacement doesn't already bind at that position (so global usings are respected).
- **Self-reference guard:** a match inside the very method the replacement calls is skipped. The `IsBlank()` wrapper is not told to call itself.

## 6. Layers: global and project rules

```
Rule packs (NuGet)            company-wide, versioned            e.g. Contoso.Rules.Core
  └─ Repo root  /.sagaro/rules/      every project in the repo          wired in by Directory.Build.props
       └─ Project /.sagaro/rules/    only this project                  e.g. Domain bans HttpClient
            └─ .editorconfig  per-folder severity / disable      standard dotnet_diagnostic.SRxxxx.severity
```

- Rule files reach the analyzer as `AdditionalFiles`. The engine package ships a `buildTransitive` `.props` that globs `$(RepoRoot)/.sagaro/rules/**/*.yaml` and `$(MSBuildProjectDirectory)/.sagaro/rules/**/*.yaml`, so no csproj edits are needed.
- **Same id at two layers: the most specific wins** (project beats repo beats pack). A project can also set `enabled: false` to switch an inherited rule off, or, with only the `id`, `enabled: true` to switch on one that is off.
- **Severity overrides use `.editorconfig`**, which every tool and every developer already understands, so there's no custom override system to learn.
- **Personal rules** live in the user store (`~/.sagaro`, [store.md](store.md)): global, user repo and user project layers below the repo's two. CI can't see them, so anything that should fail CI must be promoted into the repo (or a pack).

## 7. Architecture

```
┌──── Sagaro.Rules package (NuGet: analyzers/dotnet/cs + buildTransitive props/targets) ───────────────────┐
│ Sagaro.Rules.Engine (netstandard2.0, Roslyn 4.8)                                                         │
│   SagaroRulesAnalyzer            rules, dismissed.yaml, baselines (AdditionalFiles); SR0001-8999, SR9999 │
│   SagaroRulesCodeFixProvider     replace (one-pass Fix All), require "Add [X]"                           │
│   CreateRuleRefactoringProvider  Ctrl+. on selected code → writes .sagaro/rules/SRxxxx-<slug>.yaml       │
│   DiscoveryAnalyzer              SR9000 (unused wrapper, wrapper nullability) + its code fixes           │
│ Sagaro.Rules.Core (netstandard2.0, Roslyn only)                                                          │
│   rules: YAML subset parser, validation, layers, scope · CompiledRuleSet + cache · pattern compiler,     │
│   matcher, RuleFixer · examples runner · inference (before/after, selection, PR suggestions) ·           │
│   discovery (whole solution) · baselines + fingerprints · RuleFileWriter · RuleDocsRenderer              │
└───────────────┬──────────────────────────────────────────────────────────────────────────────────────────┘
                │ the same engine in VS 2026, VS Code (C# Dev Kit), dotnet build / CI
                │
   ┌────────────┴────────────────┐            ┌─────────────────────────────────────────┐
   │ Sagaro.Rules.Cli (net10.0)  │            │ Sagaro.Rules.PrBot (ASP.NET Core)       │
   │ sagaro-rules, a dotnet tool │            │ GitHub App: /rule comments, suggestion  │
   │ test · discover · fix-all   │            │ blocks, mining merged suggestions;      │
   │ baseline · pr-scan · bench  │            │ opens rule PRs, never commits rules     │
   │ serve: JSON-RPC over stdio, │            └─────────────────────────────────────────┘
   │ MSBuildWorkspace snapshot   │
   └────────────┬────────────────┘
                │ stdio, LSP framing, protocol v2 (bundled: dotnet server/sagaro-rules.dll serve)
      ┌─────────┴──────────────────────────┐
      │                                    │
┌─────┴──────────────────────┐   ┌─────────┴───────────────────────────┐
│ extensions/vscode          │   │ extensions/vs (VS 2026 VSIX, net48) │
│ webview panel, commands,   │   │ WebView2 tool window, commands,     │
│ forwards edits and file    │   │ server watches the files itself,    │
│ events, touches csproj     │   │ touches csproj, start policy        │
└─────┬──────────────────────┘   └─────────┬───────────────────────────┘
      └───────────────┬────────────────────┘
          extensions/webview (Preact + Gauge): rule editor with live preview and inference,
          discovery panel, server status; talks only to its host
```

**Key decision: put as much as possible inside the analyzer package.** A `CodeRefactoringProvider` shows up in the Ctrl+. menu in *both* VS and VS Code, so highlight → create rule works with **zero extensions**. The extensions only add the richer UI that Roslyn's lightbulb can't show (text prompts, previews, panels). That gives one engine, two thin UIs, and no logic duplicated between them. The extensions add only the webview and IDE glue, and the server is the CLI project.

### 7.1 The server

`sagaro-rules serve` is what the extensions talk to ([protocol.md](protocol.md)). These choices look arbitrary in the code, so here's why they were made. All were measured on `samples/` and eShop (32 projects) before the real server was built.

- **Stdio, not localhost HTTP.** No port, no firewall prompt, and the server dies with the IDE. Stdout belongs to the protocol: the real stream is opened first, then `Console.Out` is pointed at stderr so a stray write can't corrupt a message.
- **StreamJsonRpc no newer than the one VS ships** (2.26.66 in VS 2026 18.11). The VSIX compiles against VS's own copies of StreamJsonRpc and WebView2 and doesn't ship them.
- **`initialize` returns at once** and the solution loads in the background; requests wait for it. `workspaceLoaded` always arrives, with `error` set when the load failed, or clients would wait forever.
- **One immutable `Solution` snapshot**, swapped on each change. After an edit to a widely used eShop file, the first preview takes about 130 ms and the next about 10 ms.
- **The workspace's `global.json` picks the MSBuild**, as it does for `dotnet build`. A repo that pins an SDK newer than the server's runtime depends on roll-forward.
- **Never restore or build.** Projects that don't load fully are reported so the user can run `dotnet build`.
- **Touch the `.csproj`, not `Directory.Build.props`.** VS Code's C# extension only re-reads the rule file glob when a project file changes, and has no "reload project" command. Touches are batched, because a repo rule affects every project.
- **Projects referenced as analyzers are left out of previews**, since MSBuildWorkspace loads them too.
- **VS Code forwards its own file events; VS doesn't**, so the server watches the files itself there and does a full refresh if the watcher overflows.

## 8. Authoring flows

### 8.1 Highlight → rule (the core flow)

1. Select `string.IsNullOrWhiteSpace(customer.Name)` and press Ctrl+.
2. **Generalise:** resolve the symbol and turn arguments into typed placeholders named after the method's parameters (`$value:string$`). Fully qualify the type so the pattern works from any file.
3. Offer:
   - *Warn on every `string.IsNullOrWhiteSpace(...)`* (ban rule)
   - *Replace with `value.IsBlank()` everywhere* (when a known replacement exists, see discovery)
   - each as a **repo rule** or a **project rule**
4. The rule file is created with the next free id. Squiggles appear across the solution.
5. *(Extension)* Live preview: "Matches 312 places in 48 files" with a clickable list *before* saving, and a prompt to type the replacement.

### 8.2 Before → after inference (no LLM)

Given a *before* and *after* snippet (typed by the user, or taken from a PR suggestion), parse both, find the shared sub-expressions (anti-unification), and turn them into placeholders:

```
before: string.IsNullOrWhiteSpace(customer.Name)
after:  customer.Name.IsBlank()
             └──────────┘ shared → $value$
rule:   string.IsNullOrWhiteSpace($value$)  →  $value$.IsBlank()
```

Constants that differ between the two become the edit. Constants that are the same stay literal. Ambiguous cases (the same sub-expression appears twice) are shown to the user to choose from.

How it works (`Sagaro.Rules.Core.Inference`):

1. **Parse.** `RuleInference.Infer(before, after, context?)` parses each side as an expression, else as one or more statements. Bad input, mixed kinds and identical code come back as result values (`Invalid`, `NoChange`), never exceptions.
2. **Shared code.** Walk *before* top-down. The first expression whose whitespace-normalized text also appears in *after* becomes a placeholder, and the walk doesn't descend into it, so the largest shared expression wins. Literals, constants, types, member names, method groups and the whole snippet never become placeholders. If *after* also uses part of a shared expression on its own (`F(a.B)` → `G(a.B, a)`), that expression is split, so `a` becomes the placeholder. Shared code that appears more than once in *before* uses one placeholder (all occurrences must be equal), and `Ambiguities` lists the other readings.
3. **Names.** With an `InferenceContext` (a semantic model plus a position in a method body), each snippet is bound speculatively there. A placeholder takes the name of the parameter it's passed to (`value`, or `source` for an extension receiver), and gets a type constraint when that type is sealed or a value type. Types and static receivers in `match` are fully qualified, and `usings` come from the types and extension methods that the replacement names. Without a context, names come from the code (`customer.Name` → `name`), then `x`, `y`, … are used. Upper-case receivers (`Console.`) are assumed to be types.
4. **Output.** A `RuleDraft` (title, message, match, replace, usings), bindings with before/after spans for highlighting, notes, and a canonical form (`$p1$`, `$p2$`, normalized whitespace) that `SuggestionMiner` clusters on. Tests check the round trip: filling `replace` with the code bound from *before* gives back *after*.

`SuggestionPairExtractor` turns a PR suggestion (file + line range + `` ```suggestion `` body) into the minimal pair before inference. It drops the common leading and trailing tokens, then widens the rest to the smallest whole expression or statement run on both sides. `SelectionGeneralizer` is flow 8.1 (selection → typed pattern), shared with the Ctrl+. refactoring.

### 8.3 Discovery (rules you didn't know you had)

Deterministic heuristics run by the CLI (whole solution) and, cheaply, by the analyzer (`SR9000` on the declaration):

| Heuristic | Example finding |
|---|---|
| **Unused wrapper** | `IsBlank()` just wraps `string.IsNullOrWhiteSpace`, yet 312 call sites call it directly. |
| **Inconsistency** | 85% of code uses `string.Empty`, 15% uses `""` → suggest enforcing the majority. Also `.Any()` vs `.Count() > 0`, `UtcNow` vs `Now`. |
| **Layer leak** | `Contoso.Domain` references `Microsoft.EntityFrameworkCore` in only 2 files → suggest a forbid-in-context rule. |
| **Known footguns** | Built-in packs (async void, `.Result`, `new HttpClient()`): "you have 14 of these, adopt the rule?" |

Suggestions show counts and are accepted (writes the rule) or **dismissed** (written to `.sagaro/dismissed.yaml` so they don't come back).

In code (`Sagaro.Rules.Core/Discovery`): `DiscoveryRunner.RunAsync` takes a Roslyn `Solution` plus `DiscoveryOptions`, and returns `Suggestion`s: a stable id (`<kind>-<16 hex>`, a SHA-256 of the kind and the identifying facts, never counts), a title and one-line explanation, evidence (counts, a summary line, file/line/column/snippet locations) and a ready `RuleDraft`. `DiscoveryReport.ToText/ToMarkdown` formats them for the CLI. Heuristics and default thresholds:

| Heuristic | Rule |
|---|---|
| Unused wrapper | Direct calls are counted in every project that can see the wrapper (its own, or one referencing its assembly when the wrapper is public). If some projects can't, the draft gets `scope.projects`. |
| Wrapper nullability | Compares `[NotNullWhen]`, `[MaybeNullWhen]`, `[NotNull]`, `[MaybeNull]`, `[AllowNull]`, `[DisallowNull]`, `[NotNullIfNotNull]`, `[DoesNotReturnIf]` on each wrapped parameter (and the return value) with the wrapper parameter passed to it; a negated wrapper flips the bool. Its own suggestion (no rule draft, the attribute text to copy), and the unused-wrapper suggestion says "first copy ...". SR9000 offers a code fix that adds the attribute. |
| Inconsistency | `""` vs `string.Empty` (not in attribute arguments, const initializers, case labels/patterns or default parameter values), `Enumerable.Count() > 0 / != 0 / >= 1` (with or without a predicate) vs `.Any()` (only ever suggests `Any`), `DateTime`/`DateTimeOffset` `Now` vs `UtcNow`. Majority ≥ 70% of ≥ 5 uses, solution-wide. |
| Layer leak | A `*.Domain`/`*.Core`/`*.Contracts`/`*.Abstractions` project using EF Core, ASP.NET Core, SqlClient or `System.Net.Http`, or any project using a package namespace (not `System.*`) its same-suffix siblings never use, in ≤ 2 files and ≤ 10% of its files → `forbid` + `scope.projects`. |

Suggestions an existing rule covers (same `match`, or a `replace` that already calls the wrapper) are skipped. `.sagaro/dismissed.yaml` is a sorted list in the rule-file YAML subset, read by the CLI and, as an AdditionalFile, by SR9000:

```yaml
- id: layer-leak-cfe513855a77ace0
  title: "Keep Microsoft.EntityFrameworkCore out of Contoso.Orders.Domain"
  dismissedBy: "khail"         # optional
  reason: "the mapping lives here on purpose"   # optional
```

### 8.4 Rules from PR comments

Three entry points, all deterministic:

1. **Command:** a reviewer comments `/rule warn "Use IClock instead"` on a line. The bot infers a ban pattern from the code under the comment (flow 8.1) and opens a PR that adds the rule file.
2. **Suggestion blocks:** GitHub ` ```suggestion ` / Azure DevOps suggested changes are before/after pairs, so they go through 8.2 to produce a replace rule plus code fix.
3. **Repetition mining:** `sagaro-rules pr-scan` reads merged review suggestions, normalises each before→after pair to a pattern, and clusters the identical ones: *"This fix was suggested 7 times by 3 reviewers. Create a rule?"*

The bot never commits rules directly. It always opens a PR, because rules are code-reviewed like everything else.

## 9. Rule packs

How to use and write one: **[packs.md](packs.md)**.

- A pack is **a NuGet package of YAML files** plus a `buildTransitive/*.props` that adds them as `AdditionalFiles`. It contains no DLLs, so it can't run code.
- Versioned like any other dependency, on whichever feed the team uses.
- **Packs rank above the user store and below the repo.** The repo references a pack in committed files, so CI runs it; a personal store that outranked it would make local builds and CI disagree.
- **A pack can ship a rule off** (`enabled: false`). A repo switches it on with a file that has only `id` and `enabled: true`, and gets the pack's rule, not a copy. Such a file used to be an error, so no existing file changes meaning. Partial overrides (only a new `message`, say) stay an error: severity has `.editorconfig`, and anything else is a new rule.
- Packs carry their `examples`, and `sagaro-rules test` runs them in CI for the pack itself.
- **Upgrade preview (not built):** `sagaro-rules pack diff Contoso.Rules.Core 1.3 1.4` → "adds 2 rules, 41 new warnings in this repo".
- Candidate packs: *Sagaro Rules Core* (company standards), *EF Core footguns*, *ASP.NET security*, *Async hygiene*.

## 10. Baselines (legacy code)

Turning on a rule in a big codebase must not produce 2,000 warnings at once. `sagaro-rules baseline SR0001` records the current violations (file + fingerprint of the matched code, so the baseline survives line shifts) in `.sagaro/baseline/SR0001.json`. Baselined hits are reported as `hidden`, and new ones at full severity. The baseline only shrinks, and the CLI prints a burn-down.

Commands: `sagaro-rules baseline <id> | --all | --update | status` ([cli.md](cli.md#baseline)); the model is `Sagaro.Rules.Core.Baselines`, and the fingerprint is described in [cli.md](cli.md#fingerprints). Not yet: limiting a baseline to a folder (Bookings F9).

## 11. Testing rules

- Each rule's `examples` become tests: `bad` must produce exactly one diagnostic, `good` must produce none, and `bad` + fix must equal `good`.
- `sagaro-rules test` runs every rule in the repo. It's cheap, so it runs in CI (this repo's CI runs it on the Contoso and Bookings samples).

## 12. Performance

- Rules are parsed once per compilation (cached on the content hash of the rule files).
- Syntax node actions are filtered by key name *before* any semantic work, so code with no matching names pays only a dictionary lookup.
- Speculative binding only runs on structural matches.
- Discovery in the analyzer is limited to source extension methods. Full discovery runs in the CLI.

## 13. Risks and open questions

| Risk / question | Notes |
|---|---|
| Distribution | The packages go to NuGet.org. Should `Sagaro.Rules.Cli` go there too? **Open.** Until then the CLI installs from a GitHub release's file. |
| Marketplace publisher | VS Code `publisher: "sagaro"` and VSIX `Publisher="Sagaro"` are placeholders. **Open.** |
| PR bot: GitHub App registration and hosting | Built and tested on replayed payloads and a local REST stub; never contacted GitHub. Registering the App, its key and secret, and the host (App Service, Container Apps or a VM) aren't done yet. **Open.** ([pr-bot.md](pr-bot.md#setting-up-a-real-github-app-not-done)) |
| Dogfood on a real team repo | Bookings is a realistic stand-in, written to the team's standards. Running on a real team repo is deferred. **Open.** |
| Rule packs | The format and the id registry are built. `pack diff`, and the PR bot seeing packs, aren't. **Open.** |
| A rule's examples are often written as whole methods (Bookings F3) | The examples runner turns an undeclared name into a parameter only when its placeholder has a type; `$x$` examples need a method-shaped snippet. Open: infer a type from use, or at least say so in the failure. |
| One error-severity rule hides the rest of the build (F5) | `dotnet build` stops at the first project with an error. The CLI already analyzes every project's compilation and sees past it; what's left is docs advice (warnings in rule files, errors through a CI-only `.globalconfig`). |
| Discovery misses wrappers that fix an argument (F8) | `EqualsIgnoreCase(a, b) => string.Equals(a, b, OrdinalIgnoreCase)` isn't found, because a constant argument disqualifies the wrapper. Open. |
| A baseline can't be limited to a folder (F9) | `baseline --include/--exclude` globs, and "not baselined" rather than "new" in `status`. Open. |
| One `replace` per `match` list (F10) | `.Where(p).Count() > 0` → `.Any(p)` needs its own replacement, so today it's a second rule. Open: per-pattern `replace`, or most-specific-pattern-wins. |
| YAML schema in VS 2026 | Works only through the modeline in each rule file (no schema hook in VS's YAML editor). Registering the schema with SchemaStore would remove the need for the line. |
| SR9999 repeats once per project (F4) | Roslyn has no per-solution diagnostics. Kept (the IDE needs it per project); whole-solution tools dedupe on `RuleLoadError.Key`. |
| Server load time and memory | eShop.Web: 6 s to load, ~700 MB. Mitigated by background load, warm-up and `.slnf`; VS starts the server only for solutions that use Sagaro Rules. |
| Pattern language too weak for real rules | Statements, attributes, `require`, `forbid` and `match` lists covered every standard in the Bookings dogfood except F10. Keep collecting. |
| Diagnostic ID pool size | 8,999 declared descriptors cost nothing measurable ([performance.md](performance.md#declaring-the-rule-pack-ids)), and 4,999 repo rules is plenty. Packs reserve blocks. |

## 14. Lessons behind the design

Found by running the first prototype in VS Code and Visual Studio 2026. Each explains code that would otherwise look like over-engineering.

- **VS Code doesn't see a new rule file until its project reloads**, though it does see edits to existing ones. That's why both extensions touch the affected `.csproj` files after creating a rule.
- **Roslyn's `BatchFixer` silently dropped one of three fixes**, because each added the same `using` and the edits overlapped. That's why Fix All is our own: it rewrites a document in one pass and adds each `using` once.
- **Rewriting to a wrapper can lose nullable flow analysis.** `string.IsNullOrWhiteSpace` has `[NotNullWhen(false)]`; a team's `IsBlank()` often doesn't, so the fix caused CS8604. That's why discovery compares nullability attributes before it suggests a rule.
- **A "Fix All" entry makes no sense on the one-off "create rule" action**, so suggestions have their own code fix provider without one.
