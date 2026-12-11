# Changelog

All notable changes to Sagaro Rules are recorded here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html). The `Sagaro.Rules` package's release notes are taken from this file (the section for the version being packed, else `Unreleased`).

## [Unreleased]

### Added

- **Open Settings** in both IDEs: *Sagaro Rules: Open Settings* in VS Code's command palette (the Settings UI filtered to Sagaro Rules) and *Extensions > Sagaro Rules > Open Settings* in Visual Studio.
- **J / K** move through the Rules and Suggestions lists in the webview.

- **Install the Claude Code plugin from GitHub**: `claude plugin marketplace add KhaiStimpson/sagaro-rules`. A release workflow publishes the built plugin, with the CLI bundled, to the `claude-plugin-dist` branch, which the marketplace points at.
- **User rule store** (`~/.sagaro`, `SAGARO_HOME` overrides it; [docs/store.md](docs/store.md)): global, user repo and user project layers below the repo's two, keyed by the repo's normalized `origin` URL so clones and worktrees share them. Store baselines and `dismissed.yaml` merge with the repo's. Settings in `~/.sagaro/config.yaml`, overridden per repo; JSON schemas for `config.yaml` and `repos.yaml`.
- **CLI**: every command reads the store (`--no-store`, `SAGARO_NO_STORE=1` or `store.enabled: false` to switch it off). New `check` (the solution, `--files`, or `--changed-since <ref>`; text or JSON; baselines respected), `list` (every rule with its layer and whether it runs), `promote` (store → repo with a repo id, examples checked; `--pr` opens a rule PR), `adopt` (repo → store), `export --format claude-md`, and `config`. `discover --accept`, `pr-scan --create` and `baseline` can target the store.
- **Claude Code plugin** ([docs/claude-code.md](docs/claude-code.md)) in `extensions/claude`, with this repo as its marketplace. It bundles the CLI and adds `sagaro-rules mcp` (an MCP server over serve's handlers, with the workspace kept warm: `check`, `list_rules`, `explain_rule`, `preview_matches`, `infer_rule`, `create_rule` (only after a preview and passing examples), `validate_rule`, `run_examples`, `discover`, `fix_all`, `promote`, `mine_reviews`) and `sagaro-rules hook` (a post-edit check through the warm server, a pre-PR check that reports or blocks, a permission prompt before a rule is silenced, and an optional SessionStart rules summary). Every part has an off switch.
- **Claude Code skills**: `/sagaro-from-reviews` (PR review comments via `gh`, or pasted → grouped → rules checked by the engine → your store, with an offer to promote) and `/sagaro-rule` (a correction from the session → a rule; only when you run it).
- **The store in local builds**: the package adds the store's rules for this repo to local builds (`SagaroRulesUseStore=false` opts out), and `sagaro-rules install-local` / `uninstall-local` add them, with the analyzer, to repos without the package through MSBuild's per-user ImportBefore folder (only in repos the store has entries for, never twice).
- **Serve protocol v2**: store layers in `listRules`, `createRule` and `readRule`, `shadowedBy`, and the store's key in `workspaceLoaded`; v1 clients keep v1 behaviour.

### Fixed

- The live preview (`previewMatches`, the rule editor) found nothing for operator, unary and statement patterns: its text pre-filter looked for the index key (`Equality:ToLower`) instead of the name (`ToLower`). Found by Claude Code while drafting a rule from review comments.

### Changed

- **Webview UI matches the Sagaro app standard** (Gauge 6189364): the rule opened from a diagnostic is shown as selected, code boxes use Gauge's text-area size, the layer is plain text instead of a pill, matches use Gauge's find colours, and type sizes follow Gauge's roles. View names are the same in both IDEs: *Rules*, *Rule suggestions*, *New rule*, *Edit SR0004* (VS tool-window captions keep the *Sagaro Rules:* prefix).
- **Visual Studio keeps WebView2's profile in `%LOCALAPPDATA%\Sagaro\Rules\WebView2`.** It starts empty; the old `%LOCALAPPDATA%\SagaroRules` folder can be deleted.
- **The icon's tile is the final heather `#CDB9D6`**, copied from the Sagaro brand set.
- **CLI**: passing states (`runs`, `PASS`) are printed in the default colour instead of green.

- **Layering is by explicit layer, not folder depth.** The analyzer reads each rule file's layer from `AdditionalFiles` metadata (`SagaroLayer`); files without it are layered as before. Inside the repo the deepest `.sagaro` folder still wins, in the CLI and the analyzer alike. A repo rule with a store rule's id shadows it (and `check` warns); a store rule identical to a repo rule is skipped.
- New repo and project rules take ids from `SR0001`–`SR3999`; `SR4000`–`SR4999` are for the store. Existing rules anywhere in `SR0001`–`SR4999` keep working.

## [0.1.0] - Unreleased

The first release: rules as YAML files, run by a Roslyn analyzer package, with a CLI, extensions for VS Code and Visual Studio 2026, and a GitHub PR bot. Built and verified; not yet published to a feed or a Marketplace.

### Added

- **Rule format v1** ([docs/rule-format.md](docs/rule-format.md)): one rule per `.sagaro/rules/<id>-<slug>.yaml`, with `id`, `title`, `severity`, `message`, `enabled`, `helpUrl`, `examples` and `scope` (file globs and project names). A JSON schema (`schema/sagaro-rule.schema.json`) gives editors completion and validation.
- **`match` rules** for expressions (calls, member access, `new` including target-typed `new()`, `?.`, `await`, binary and unary operators, literals), one statement, or one attribute; with `replace` and `usings` for a code fix. `match` can be a list of patterns that share one rule.
- **Typed placeholders** (`$x:Type$`) that match by conversion, so `Task` covers `Task<T>`; open generics (`Task<>`, `IEnumerable<>`) match any construction.
- **`require` rules** ("every controller has `[Authorize]` or `[AllowAnonymous]`") with an *Add [X]* fix, and **`forbid` rules** ("the Domain doesn't use EF Core"). Their messages can name what was found (`$target$`, `$attributes$`, `$symbol$`, `$namespace$`, `$project$`).
- **Analyzer** with repo and project layers (the project's rule wins for the same id), a fixed id pool `SR0001`–`SR4999` so `.editorconfig`, `#pragma` and `NoWarn` work per rule, and help links for every diagnostic.
- **Code fixes**: replace with a single-pass Fix All that adds each `using` once; create-rule refactoring (Ctrl+. on selected code, statement or attribute) for a repo or project rule.
- **Discovery**: `SR9000` for wrappers that call sites bypass and wrappers that drop the wrapped API's nullability attributes (with a fix that copies them); whole-solution inconsistency and layer-leak suggestions in the CLI. Dismissed suggestions go in `.sagaro/dismissed.yaml`.
- **`SR9999`** for rule files that can't be used, on the offending line, with a page listing every message and its fix.
- **Baselines**: `.sagaro/baseline/<id>.json` records a rule's current violations by a line-shift-stable fingerprint; the analyzer reports them as hidden and new ones at full severity.
- **Rule examples as tests**: `bad` gives exactly one finding, `good` none, and `fix(bad) == good`.
- **Before → after inference** and selection generalization in Core: a rule worked out from two snippets or a PR suggestion, deterministically.
- **`Sagaro.Rules` NuGet package** (local `.nupkg`): Engine and Core as analyzers, and `buildTransitive` props/targets that add `.sagaro/rules/**/*.yaml` (repo root and project), `.sagaro/dismissed.yaml` and `.sagaro/baseline/*.json` as `AdditionalFiles` with no csproj edits. Verified from a clean consumer and on the Roslyn 4.8 compiler.
- **`sagaro-rules` .NET tool**: `test`, `discover` (with `--accept` and `--dismiss`), `fix-all` (with `--dry-run`), `baseline` (record, `--update`, `status`), `pr-scan` (mine repeated review suggestions, from a file or GitHub) and `serve`. See [docs/cli.md](docs/cli.md).
- **`sagaro-rules serve`**: a JSON-RPC 2.0 server over stdio for the IDE extensions (protocol v1, [docs/protocol.md](docs/protocol.md)): live match previews, inference, discovery, rule creation, examples and validation.
- **VS Code extension**: rule editor with a live "matches N places" preview and inference from a before/after example, discovery panel, commands, CodeLens on rule files, bundled server, and new rules picked up without a reload.
- **Visual Studio 2026 extension**: the same rule editor and discovery panel in a WebView2 tool window, bundled server started for solutions that use Sagaro Rules, and new rules picked up within seconds. *Add YAML Schema Line to Rule Files* gives VS's YAML editor the rule schema.
- **PR bot** (GitHub App, not yet registered): `/rule warn|error|info "message"` on a review comment, or a suggestion block with `/rule replace`, opens a PR that adds the rule; fixes suggested again and again in merged PRs become rule PRs. A replay tool runs recorded webhooks against it in-process.
- **Docs**: a page per diagnostic, a generated docs page per rule (`RuleDocsRenderer`), a static docs site, design, packaging, releasing, performance and PR bot docs.
- **Samples**: Contoso.Orders and Contoso.Orders.Api; the Bookings dogfood app with ten team rules, 38 pinned diagnostics, a baseline and a dismissed suggestion; a package-only consumer.
- **Product icon**: the Sagaro kelpie giving eye to a set square, used by the package and both extensions.
- **CI** (GitHub Actions): format, build, test, pack and consumer verification, `sagaro-rules test` on the samples, and both extensions.

### Changed

- **Webview UI matches the Sagaro app standard** (Gauge 6189364): the rule opened from a diagnostic is shown as selected, code boxes use Gauge's text-area size, the layer is plain text instead of a pill, matches use Gauge's find colours, and type sizes follow Gauge's roles. View names are the same in both IDEs: *Rules*, *Rule suggestions*, *New rule*, *Edit SR0004* (VS tool-window captions keep the *Sagaro Rules:* prefix).
- **Visual Studio keeps WebView2's profile in `%LOCALAPPDATA%\Sagaro\Rules\WebView2`.** It starts empty; the old `%LOCALAPPDATA%\SagaroRules` folder can be deleted.
- **The icon's tile is the final heather `#CDB9D6`**, copied from the Sagaro brand set.
- **CLI**: passing states (`runs`, `PASS`) are printed in the default colour instead of green.

- Renamed from the working name House Rules: package `Sagaro.Rules`, ids `SR`, rules in `.sagaro/rules/`, CLI `sagaro-rules`.
- The id pool grew from the prototype's `SR0001`–`SR0999` to `SR0001`–`SR4999`; `SR5000`–`SR8999` are kept for rule packs.
- `RuleSet` is now `CompiledRuleSet`, to avoid the clash with `Microsoft.CodeAnalysis.RuleSet`.
- Rule example checks compare `fix(bad)` and `good` by tokens, ignoring whitespace and comments.

### Fixed

- Fix All dropped one of several fixes when each added the same `using` (Roslyn's batch fixer); replaced by a one-pass fixer.
- A "Fix All" entry appeared for the one-off *create rule* action.
- Method-shaped rule examples failed `fix(bad) == good` even when the code was identical.
- Discovery's layer-leak drafts now follow the v1 rule model and skip leaks an existing `forbid` rule covers.
- The VS extension serves its webview page and assets itself, which fixes a "File not found" tool window, and starts the server when the solution has loaded.
- The server publish profile and the VS Code extension's `src/server` folder were hidden by ignore patterns and are now committed.

[Unreleased]: https://github.com/KhaiStimpson/sagaro-rules/compare/v0.1.0...HEAD
[0.1.0]: https://github.com/KhaiStimpson/sagaro-rules/releases/tag/v0.1.0
