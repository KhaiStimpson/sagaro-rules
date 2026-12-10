# Sagaro Rules — design

> Make your team's unwritten coding rules into real Roslyn analyzers and code fixes, without writing analyzer code.

Status: prototype done, MVP next · Audience: me and my work teams · IDEs: Visual Studio 2026, VS Code (C# Dev Kit)

## Decisions (2026-12-10)

| Question | Decision |
|---|---|
| Name | **Sagaro Rules**, part of the Sagaro dev-tools brand (Sagaro + product name). Package `Sagaro.Rules`, diagnostic prefix `SR`, CLI `sagaro-rules`. |
| Rule location | `.sagaro/rules/*.yaml` (not `.rules/`: Zed already uses a `.rules` file at repo root). `.sagaro/` also holds `baseline/` and `dismissed.yaml`. |
| PR platform | **GitHub** (GitHub App for the PR bot). |
| Rule packs / NuGet feed / repo layout | **Deferred.** Not in the MVP. The engine ships as a local `.nupkg` until a feed is chosen. |
| Brand surfaces (README, docs site, icon, Marketplace listing) | Sagaro brand: cream `#F4EFE5`, slate `#34495A`, sand, rust `#A4513B`; Georgia headlines; no Gauge sky blue. Icon: the Sagaro kelpie crop with its own product symbol and tile colour (symbol still to be chosen). |
| UI inside the tool (extension panels, rule editor, discovery list) | **Gauge** (`KhaiStimpson/gauge-design-kit`): dark-first greys, sky-blue accent only for links, focus and the primary action, severity always written as text, **no rust**. Webview panels load Gauge's `theme.css`/`components.css`. Native IDE UI (lightbulb, Error List) stays the host's own. |
| Voice | Sagaro's: a plain answer first, the evidence one click away. For example, a diagnostic says what to do and names the rule file it came from. |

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
| **Layer** | Where a rule comes from: pack, repo or project. |
| **Rule pack** | A NuGet package that contains only rule files. |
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

Roslyn requires an analyzer to declare **every diagnostic ID up front** (`SupportedDiagnostics`), before it has seen any rule files. The engine therefore declares a **fixed pool of IDs**, and each rule claims one ID from the pool (`SR0001`–`SR4999`; the prototype used `SR0001`–`SR0999`).

- Why not a single shared ID? Per-rule IDs are what make `.editorconfig` overrides, `#pragma warning disable SR0042` and `<NoWarn>` work the way developers expect.
- MVP plan: `SR0001`–`SR4999` for repo/project rules, and `SR5000`–`SR8999` for rule packs, where each pack reserves a block of 100 in a registry file so packs never collide with each other or with repo rules.
- Reserved: `SR9000` = rule suggestion (discovery), `SR9999` = invalid rule file.

## 5. Pattern language and matching

Patterns are **parsed as real C#** (placeholders are swapped for identifiers first), and matching is **semantic, not textual**:

1. **Index:** each pattern is indexed by its root kind and key name (`Invocation:IsNullOrWhiteSpace`, `MemberAccess:Now`, `ObjectCreation:HttpClient`). The analyzer only looks at syntax nodes whose name matches, which keeps keystroke-time cost near zero for unrelated code.
2. **Structural match:** the pattern and candidate trees are walked together. Placeholders bind to sub-expressions. Callee receivers are *not* compared textually, so `string.`, `String.`, `System.String.` and `using static` all reach step 3.
3. **Type constraints:** `$x:string$` checks the bound expression's type.
4. **Symbol check:** the pattern, with bound code substituted in, is **speculatively bound at the candidate's position**, and the resulting symbol must equal the candidate's symbol. This is what makes matching robust against aliases, `using static` and extension-vs-static call forms, and it rejects an unrelated `MyThing.IsNullOrWhiteSpace`.

Supported pattern roots: method invocations, member access (properties and fields), object creation (also target-typed `new()`), identifiers, `?.` access, `await`, binary and unary operators and literals (e.g. `$s$.Count() > 0`, `""`), one statement, and one attribute. Besides `match` there are "must have" rules (`require`: every controller has `[Authorize]`) and layer rules (`forbid`: "Domain must not use EF"). Index keys: binary patterns by operator family plus the name (or literal kind) of an operand, unary by operator plus operand name, literals by literal kind, statements by statement kind (plus the called name for an expression statement), attributes by attribute name without the suffix; target-typed `new()` and aliased attributes are the only candidates that need the semantic model to find their key. Step 4 checks every call, member access, `new` and attribute the structural walk pairs up, not just the root. The matching rules (`?.`, named arguments, lambdas, constants) are in [rule-format.md](rule-format.md#how-patterns-match).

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
- **Same id at two layers: the most specific wins** (project beats repo beats pack). A project can also set `enabled: false` to switch an inherited rule off.
- **Severity overrides use `.editorconfig`**, which every tool and every developer already understands, so there's no custom override system to learn.
- **Personal rules** (in the user profile) are *advisory only*. CI can't see them, so they're capped at `info`. Anything that should fail a build must be in the repo or a pack.

## 7. Architecture

```
┌──────────────────────── Sagaro.Rules.Engine (NuGet, netstandard2.0) ─────────────────────────┐
│  SagaroRulesAnalyzer         loads .sagaro/rules/*.yaml from AdditionalFiles, matches, reports       │
│  SagaroRulesCodeFix          applies `replace`; Fix All in doc/project/solution             │
│  CreateRuleRefactoring      Ctrl+. on selected code → writes a new .sagaro/rules/SRxxxx.yaml        │
│  DiscoveryAnalyzer          SR9000 suggestions (e.g. unused wrapper methods)                │
└─────────────────────────────────────────────────────────────────────────────────────────────┘
          ▲ works identically in VS 2026, VS Code (C# Dev Kit), Rider, dotnet build / CI
          │
┌─────────┴──────── SagaroRules.Core (shared library) ───────┐
│ rule model + parser, pattern compiler, matcher,           │
│ rule inference (selection → pattern, before/after diff),  │
│ discovery heuristics, PR-comment mining                   │
└───────────┬───────────────────────┬───────────────────────┘
            │                       │
   sagaro-rules CLI            thin IDE extensions (VS 2026 / VS Code)
   discover | test |         - rule editor with live "matches N places" preview
   fix-all | pr-scan |       - replacement prompt ("tell it the replacement")
   pack                      - discovery panel (accept / dismiss suggestions)
            │
   PR bot (GitHub / Azure DevOps): /rule command, suggestion blocks, repetition mining
```

**Key decision: put as much as possible inside the analyzer package.** A `CodeRefactoringProvider` shows up in the Ctrl+. menu in *both* VS and VS Code, so highlight → create rule works with **zero extensions**. The extensions only add the richer UI that Roslyn's lightbulb can't show (text prompts, previews, panels). That gives one engine, two thin UIs, and no logic duplicated between them.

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

**As built** (`Sagaro.Rules.Core.Inference`):

1. **Parse.** `RuleInference.Infer(before, after, context?)` parses each side as an expression, else as one or more statements. Bad input, mixed kinds and identical code come back as result values (`Invalid`, `NoChange`), never exceptions.
2. **Shared code.** Walk *before* top-down. The first expression whose whitespace-normalized text also appears in *after* becomes a placeholder, and the walk doesn't descend into it, so the largest shared expression wins. Literals, constants, types, member names, method groups and the whole snippet never become placeholders. If *after* also uses part of a shared expression on its own (`F(a.B)` → `G(a.B, a)`), that expression is split, so `a` becomes the placeholder. Shared code that appears more than once in *before* uses one placeholder (all occurrences must be equal), and `Ambiguities` lists the other readings.
3. **Names.** With an `InferenceContext` (a semantic model plus a position in a method body), each snippet is bound speculatively there. A placeholder takes the name of the parameter it's passed to (`value`, or `source` for an extension receiver), and gets a type constraint when that type is sealed or a value type. Types and static receivers in `match` are fully qualified, and `usings` come from the types and extension methods that the replacement names. Without a context, names come from the code (`customer.Name` → `name`), then `x`, `y`, … are used. Upper-case receivers (`Console.`) are assumed to be types.
4. **Output.** A `RuleDraft` (title, message, match, replace, usings), bindings with before/after spans for highlighting, notes, and a canonical form (`$p1$`, `$p2$`, normalized whitespace) that `SuggestionMiner` clusters on. Tests check the round trip: filling `replace` with the code bound from *before* gives back *after*.

`SuggestionPairExtractor` turns a PR suggestion (file + line range + `` ```suggestion `` body) into the minimal pair before inference. It drops the common leading and trailing tokens, then widens the rest to the smallest whole expression or statement run on both sides. `SelectionGeneralizer` is flow 8.1 (selection → typed pattern), shared with the Ctrl+. refactoring.

### 8.3 Discovery (rules you didn't know you had)

Deterministic heuristics run by the CLI (whole solution) and, cheaply, by the analyzer (`SR9000` on the declaration):

| Heuristic | Example finding |
|---|---|
| **Unused wrapper** | `IsBlank()` just wraps `string.IsNullOrWhiteSpace`, yet 312 call sites call it directly. *(prototype)* |
| **Inconsistency** | 85% of code uses `string.Empty`, 15% uses `""` → suggest enforcing the majority. Also `.Any()` vs `.Count() > 0`, `UtcNow` vs `Now`. |
| **Layer leak** | `Contoso.Domain` references `Microsoft.EntityFrameworkCore` in only 2 files → suggest a forbid-in-context rule. |
| **Known footguns** | Built-in packs (async void, `.Result`, `new HttpClient()`): "you have 14 of these, adopt the rule?" |

Suggestions show counts and are accepted (writes the rule) or **dismissed** (written to `.sagaro/dismissed.yaml` so they don't come back).

**What's built** (`Sagaro.Rules.Core/Discovery`): `DiscoveryRunner.RunAsync` takes a Roslyn `Solution` or a list of `DiscoveryProject`s (plain `Compilation`s) plus `DiscoveryOptions`, and returns `Suggestion`s: a stable id (`<kind>-<16 hex>`, a SHA-256 of the kind and the identifying facts, never counts), a title and one-line explanation, evidence (counts, a summary line, file/line/column/snippet locations) and a ready `RuleDraft`. `DiscoveryReport.ToText/ToMarkdown` formats them for the CLI. Heuristics and default thresholds:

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

- A pack is **a NuGet package of YAML files** plus a `buildTransitive/*.props` that adds them as `AdditionalFiles`. It contains no DLLs, so it can't run code.
- Published to the internal feed and versioned like any other dependency.
- Packs carry their `examples`, and `sagaro-rules test` runs them in CI for the pack itself.
- **Upgrade preview:** `sagaro-rules pack diff Contoso.Rules.Core 1.3 1.4` → "adds 2 rules, 41 new warnings in this repo".
- Candidate packs: *Sagaro Rules Core* (company standards), *EF Core footguns*, *ASP.NET security*, *Async hygiene*.

## 10. Baselines (legacy code)

Turning on a rule in a big codebase must not produce 2,000 warnings at once. `sagaro-rules baseline SR0001` records the current violations (file + fingerprint of the matched code, so the baseline survives line shifts) in `.sagaro/baseline/SR0001.json`. Baselined hits are reported as `hidden`, and new ones at full severity. The baseline only shrinks, and the CLI prints a burn-down.

## 11. Testing rules

- Each rule's `examples` become tests: `bad` must produce exactly one diagnostic, `good` must produce none, and `bad` + fix must equal `good`.
- `sagaro-rules test` runs every rule in the repo. It's cheap, so it runs in CI.

## 12. Performance

- Rules are parsed once per compilation (cached on the content hash of the rule files).
- Syntax node actions are filtered by key name *before* any semantic work, so code with no matching names pays only a dictionary lookup.
- Speculative binding only runs on structural matches.
- Discovery in the analyzer is limited to source extension methods. Full discovery runs in the CLI.

## 13. Risks and open questions

| Risk / question | Notes |
|---|---|
| Pattern language too weak for real rules | Collect the team's top 20 rules before going past expressions. |
| IDE caches analyzer DLLs | Only the engine is a DLL. Rules are data and reload live. |
| `AddAdditionalDocument` from a code action | VS and VS Code may behave differently when creating files (e.g. VS writing an explicit csproj item). Verified in the prototype; fall back to the extension writing the file. |
| VS Code Ctrl+. menu is a flat list | Fine for 2–4 actions; richer flows need the extension. |
| PR platform | GitHub vs Azure DevOps decides which bot to build first. **Open.** |
| Distribution | Internal NuGet feed? **Open.** |
| Many repos vs monorepo | Decides how much weight rule packs carry. **Open.** |
| A rule's examples are often written as whole methods (dogfood F3) | The examples runner turns an undeclared name into a parameter only when its placeholder has a type; `$x$` examples need a method-shaped snippet. Open: infer a type from use, or at least say so in the failure. See `samples/Bookings/FINDINGS.md`. |
| One error-severity rule hides the rest of the build (dogfood F5) | `dotnet build` stops at the first project with an error, so downstream projects' diagnostics never appear. Open for the CLI: analyze each project's compilation itself, regardless of severity. |
| SR9999 repeats once per project (dogfood F4) | Roslyn has no per-solution diagnostics, so the analyzer reports a broken repo rule in every project. Kept (the IDE needs it per project); whole-solution tools dedupe on `RuleLoadError.Key`. |
| Diagnostic ID pool size | Thousands of declared descriptors cost little, and 4,999 repo rules is plenty. Packs reserve blocks. |

## 14. Milestones

1. **Prototype** *(this repo, done)*: engine analyzer, YAML rules, invocation/member/ctor patterns, replace code fix, create-rule refactoring, unused-wrapper discovery, repo + project layers. Verified in VS 2026 and VS Code (see section 15 and `docs/screenshots/`).
2. **MVP:** rule `examples` + `sagaro-rules test`, scope include/exclude, baselines, NuGet packaging with `buildTransitive` props (local `.nupkg`; rule packs deferred).
3. **Authoring UI:** VS 2026 and VS Code extensions with live preview, replacement prompt and discovery panel.
4. **Before/after inference + PR bot** as a GitHub App (command, suggestion blocks, repetition mining).
5. **More pattern kinds:** statements, attributes, "must have", project-reference rules.

## 15. What the prototype taught us (2026-12-10)

Tested in VS Code (C# Dev Kit) and Visual Studio 2026 against `samples/`.

| Finding | Status / decision |
|---|---|
| Engine, code fix and Ctrl+. "create rule" work **unchanged in VS 2026 and VS Code**, with no extension. | Confirms the architecture in section 7. |
| Creating a rule from a code action **writes the file correctly in VS Code** (next free id, right folder, no csproj edit). | Good. |
| **VS Code doesn't pick up a *new* rule file until the project reloads**: the `.sagaro/rules/**` glob isn't re-evaluated when a file appears (edits to existing rule files are fine). Touching the csproj fixes it. | MVP: the VS Code extension triggers a project reload after creating a rule. Check VS 2026's behaviour too. |
| Roslyn's built-in `BatchFixer` **silently dropped one of three fixes**, because each fix added the same `using` and the edits overlapped. | Fixed: custom fix-all that rewrites a document in one pass and adds each `using` once. Regression test added. |
| Rewriting to a wrapper can **lose nullable flow analysis**: `string.IsNullOrWhiteSpace` has `[NotNullWhen(false)]` and the team's `IsBlank()` didn't, so the fix produced CS8604. | New discovery check: when a wrapper lacks the wrapped API's nullability attributes, say so (and offer to copy them) before suggesting the rule. |
| A "Fix All" entry appeared for the one-off "create rule" action. | Fixed: suggestions have their own code fix provider with no Fix All. |
| C# Dev Kit's test discovery triggers Windows Firewall prompts for `testhost`. | Unrelated to Sagaro Rules, but worth knowing when demoing. |

## 16. Prototype scope (what's built)

- `src/Sagaro.Rules.Engine`: analyzer, code fix, refactoring, discovery (`SR9000`), config errors (`SR9999`).
- `samples/`: `Contoso.Orders` with a repo-level `.sagaro/rules/` (ban `DateTime.Now`), a project-level `.sagaro/rules/` (error on `new HttpClient()`), and an `IsBlank()` wrapper for discovery to find.
- `src/Sagaro.Rules.Core`: the host-independent part (rules, matcher, discovery heuristics, rule file writer) shared with the future CLI, PR bot and extensions.
- `tests/Sagaro.Rules.Core.Tests` and `tests/Sagaro.Rules.Engine.Tests`: parsing, layering, matching (all call forms), replacement and discovery.
