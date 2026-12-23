# Changelog

All notable changes to Sagaro Rules are recorded here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html). The release notes of the `Sagaro.Rules` and `Sagaro.Rules.Cli` packages are taken from this file (the section for the version being packed, else `Unreleased`).

## [Unreleased]

## [0.2.1] - 2026-12-23

Baselines now hold when you raise a rule to an error, and the command line leaves out what the build suppresses. Nothing here adds findings to a build.

**Updating can change what the command line reports**: it leaves out suppressed lines, so `check` and `baseline` can count fewer than in 0.2.0. Update `Sagaro.Rules` and `Sagaro.Rules.Cli` together.

To make new findings of any rule fail the build, a pack's included, name the rule in `Directory.Build.props`: `<WarningsAsErrors>$(WarningsAsErrors);SR5000</WarningsAsErrors>`. You no longer need a copy of a pack's rule with `severity: error`. It wins over an `.editorconfig` severity of `none`, and `check`, `baseline status` and the pre-PR hook still go by the severity in the rule file ([docs/cli.md](docs/cli.md#fail-the-build-on-new-findings)).

### Changed

- `check`, `baseline`, `fix-all`, the MCP tools and the pre-PR hook leave out lines the build suppresses: `#pragma warning disable`, `[SuppressMessage]`, global suppression files, `NoWarn` and an `.editorconfig` severity of `none`. So they can report less than before, and `fix-all` no longer changes suppressed lines.
- `baseline --update` drops the entries of lines that are now suppressed. It and `baseline status` count them as `suppressed`, not `fixed`.

### Fixed

- Baselined findings stay hidden when `WarningsAsErrors` or `.editorconfig` raises their rule to an error. They used to fail the build.
- A baseline works for a file that a project links from another folder (`<Compile Include="..\Shared\*.cs" />`). The build used to report its baselined findings.

## [0.2.0] - 2026-12-23

Rule packs, and the first one, `Sagaro.Rules.Essentials`. From this release, `Sagaro.Rules`, `Sagaro.Rules.Essentials` and the command line, `Sagaro.Rules.Cli`, are published to NuGet.org. Both VSIXs are still files on the GitHub release.

**Updating from 0.1.0 can add findings to code you haven't touched**, which matters if a rule is an error or your build treats warnings as errors. Your existing rules report more in two cases:

- A rule without `replace` that matches `new T()` now also reports `new T { ... }`.
- A pattern that is only a method's name (`System.Threading.Thread.Sleep`) now also reports overloaded methods passed as a delegate, which it used to miss.

To keep the build as it was, update, then record the new findings with `sagaro-rules baseline <id>` (add `--force` if the rule already has a baseline). `Sagaro.Rules.Essentials` adds its own warnings, but only in projects that reference it.

### Added

- Rule packs: a NuGet package of rule files that runs in `dotnet build`, the IDEs and the CLI of every repo that references it. Pack rules use `SR5000`–`SR8999`, rank above your user store and below the repo's rules, and findings name the pack ([docs/packs.md](docs/packs.md)).
- `Sagaro.Rules.Essentials`, the first rule pack: no direct system clock reads, no `Thread.Sleep`, no blocking on tasks, no `new HttpClient()` and, when a repo switches it on, no `Console.Write` ([what each rule reports](packs/Sagaro.Rules.Essentials/README.md)).
- A rule file with only `id` and `enabled: true` switches on a rule that a lower layer has switched off, such as one a pack ships off.
- `sagaro-rules list` and `serve`'s `listRules` show each pack rule's pack, and which rule a switch-on file switches on.

### Changed

- A rule without `replace` that matches `new T()` also reports `new T { ... }`, so existing rules can report more.
- The DLLs in `Sagaro.Rules` and the command line include their symbols and source link, so a crash report names the file and line.
- The Rules view says which file switches a rule off, instead of "Runs in no project".

### Fixed

- A pattern that is only a method's name (`System.Threading.Thread.Sleep`), which finds the method passed as a delegate, no longer finds nothing when the method has overloads, so existing rules can report more.
- A project in your home folder that isn't in a git repo no longer treats the user store (`~/.sagaro`) as its repo's `.sagaro`, so `baseline`, `dismiss` and new repo rules no longer write there.
- The "create rule" lightbulb writes repo rules to the root the package reads, not to a nested folder that has a `Directory.Build.props`.
- Editing a rule in VS Code no longer loses `require`, `forbid` or `enabled` when its tab is hidden and shown again, and opening the editor for something new no longer shows the previous draft.
- Dismissing a suggestion no longer multiplies the backslashes in `dismissed.yaml`.
- `serve` and `mcp` use the reloaded projects after a project file changes, and reload again when one changes during a reload.
- `mcp` answers a request whose `method` isn't a string, or that has a key twice, with an error, instead of no answer and a crash when its input ends.
- MCP `fix_all` keeps a file's byte order mark.
- `check --changed-since` and the pre-PR check see files with spaces in their path, and work with git's `diff.mnemonicPrefix`.
- A rule file that is broken, or whose rule can't run, no longer hides the suggestion for the same pattern in `discover` and the IDEs.
- Cancelling a CLI command, or a request to `serve` or `mcp`, stops the `git` or `gh` it started.
- `bench --help` prints its help.
- PR bot: ignores `/rule` inside nested code fences, replies when GitHub times out, no longer counts disabled rules as covering a request, and deletes its branch when a pull request can't be opened.
- Visual Studio: the rule editor no longer opens with the previous solution's projects or draft.
- Rule editor: the Usings field is outlined like the others when the server finds a problem in it.

### Removed

- PR bot: the `UseFakeGitHub` and `FakeGitHubSeedPath` settings. To try the bot without GitHub, use the replay tool ([docs/pr-bot.md](docs/pr-bot.md#replay-payloads)).

## [0.1.0] - 2026-12-16

The first public release. Sagaro Rules turns a recurring code review comment into a C# diagnostic: write a rule once as a YAML file in `.sagaro/rules/`, and a Roslyn analyzer flags the pattern in Visual Studio 2026, VS Code and `dotnet build`, with a code fix when the rule has a replacement. A CLI, extensions for both IDEs and a Claude Code plugin help you write, test and discover rules.

Installed by hand from this GitHub release: the `Sagaro.Rules` package, the `sagaro-rules` CLI tool package and both VSIXs are attached to it, and the Claude Code plugin installs from this repo's marketplace. Not yet on NuGet.org, the Visual Studio Marketplace or Open VSX (the VS Code publisher id `sagaro` is a placeholder). Rule packs (`SR5000`–`SR8999`) are deferred, the PR bot isn't hosted, and open findings from dogfooding are in [samples/Bookings/FINDINGS.md](samples/Bookings/FINDINGS.md).

### Added

#### Rules

- **Rule format v1** ([docs/rule-format.md](docs/rule-format.md)): one rule per `.sagaro/rules/<id>-<slug>.yaml`, with `id`, `title`, `severity`, `message`, `enabled`, `helpUrl`, `examples` and `scope` (file globs and project names). A JSON schema (`schema/sagaro-rule.schema.json`) gives editors completion and validation.
- **`match` rules** for expressions (calls, member access, `new` including target-typed `new()`, `?.`, `await`, binary and unary operators, literals), one statement, or one attribute; with `replace` and `usings` for a code fix. `match` can be a list of patterns that share one rule.
- **Typed placeholders** (`$x:Type$`) that match by conversion, so `Task` covers `Task<T>`; open generics (`Task<>`, `IEnumerable<>`) match any construction.
- **`require` rules** ("every controller has `[Authorize]` or `[AllowAnonymous]`") with an *Add [X]* fix, and **`forbid` rules** ("the Domain doesn't use EF Core"). Their messages can name what was found (`$target$`, `$attributes$`, `$symbol$`, `$namespace$`, `$project$`).
- **Rule examples as tests**: `bad` gives exactly one finding, `good` none, and `fix(bad) == good` (compared by tokens, ignoring whitespace and comments).
- **Baselines**: `.sagaro/baseline/<id>.json` records a rule's current violations by a line-shift-stable fingerprint; the analyzer reports them as hidden and new ones at full severity.

#### The package

- **`Sagaro.Rules` NuGet package**: the analyzer and code fixes, plus `buildTransitive` props/targets that add `.sagaro/rules/**/*.yaml` (repo root and project), `.sagaro/dismissed.yaml` and `.sagaro/baseline/*.json` as `AdditionalFiles` with no csproj edits. Verified from a clean consumer and on the Roslyn 4.8 compiler.
- **Layers**: repo and project rules (the project's rule wins for the same id, the deepest `.sagaro` folder wins), plus the user rule store's layers below them. Each rule file's layer comes from `AdditionalFiles` metadata (`SagaroLayer`), not folder depth.
- **Ids**: a fixed pool so `.editorconfig`, `#pragma` and `NoWarn` work per rule. `SR0001`–`SR3999` for repo and project rules, `SR4000`–`SR4999` for the store, `SR5000`–`SR8999` kept for rule packs. Help links for every diagnostic.
- **Code fixes**: replace, with a single-pass Fix All that adds each `using` once; a create-rule refactoring (Ctrl+. on selected code, a statement or an attribute) for a repo or project rule.
- **Discovery**: `SR9000` for wrappers that call sites bypass and wrappers that drop the wrapped API's nullability attributes (with a fix that copies them).
- **`SR9999`** for rule files that can't be used, on the offending line, with a page listing every message and its fix.

#### The user rule store

- **`~/.sagaro`** (`SAGARO_HOME` overrides it; [docs/store.md](docs/store.md)): your own global, per-repo and per-project rules below the repo's two layers, keyed by the repo's normalized `origin` URL so clones and worktrees share them. Store baselines and `dismissed.yaml` merge with the repo's. Settings in `~/.sagaro/config.yaml`, overridden per repo; JSON schemas for `config.yaml` and `repos.yaml`.
- A repo rule with a store rule's id shadows it; a store rule identical to a repo rule is skipped.
- **In local builds**: the package adds the store's rules for this repo (`SagaroRulesUseStore=false` opts out), and `sagaro-rules install-local` / `uninstall-local` add them, with the analyzer, to repos without the package through MSBuild's per-user ImportBefore folder (only in repos the store has entries for, never twice).

#### The CLI

- **`sagaro-rules` .NET tool** ([docs/cli.md](docs/cli.md)): `check` (the solution, `--files`, or `--changed-since <ref>`; text or JSON; baselines respected), `list` (every rule with its layer and whether it runs), `test`, `discover` (with `--accept` and `--dismiss`; whole-solution inconsistency and layer-leak suggestions), `fix-all` (with `--dry-run`), `baseline` (record, `--update`, `status`), `pr-scan` (mine repeated review suggestions, from a file or GitHub), `promote` (store → repo; `--pr` opens a rule PR), `adopt` (repo → store), `export --format claude-md`, `config` and `serve`. Every command reads the store (`--no-store`, `SAGARO_NO_STORE=1` or `store.enabled: false` turns it off).
- **`sagaro-rules serve`**: a JSON-RPC 2.0 server over stdio for the IDE extensions (protocol v2, [docs/protocol.md](docs/protocol.md)): live match previews, inference from before → after examples, discovery, rule creation, examples and validation, and the store's layers. v1 clients keep v1 behaviour.

#### The extensions

- **VS Code**: a rule editor with a live "matches N places" preview and inference from a before/after example, the discovery panel, commands, CodeLens on rule files, *Sagaro Rules: Open Settings*, the bundled server, and new rules picked up without a reload.
- **Visual Studio 2026**: the same rule editor and discovery panel in a WebView2 tool window, the bundled server started for solutions that use Sagaro Rules, new rules picked up within seconds, *Extensions > Sagaro Rules > Open Settings*, and *Add YAML Schema Line to Rule Files* for VS's YAML editor. WebView2's profile lives in `%LOCALAPPDATA%\Sagaro\Rules\WebView2`.
- Both share one webview built on the Gauge design system (keyboard navigation with J / K, both themes, forced colours, checked with axe).

#### Claude Code

- **Claude Code plugin** ([docs/claude-code.md](docs/claude-code.md)), installed with `claude plugin marketplace add KhaiStimpson/sagaro-rules`. It bundles the CLI and adds `sagaro-rules mcp`, an MCP server with the workspace kept warm (`check`, `list_rules`, `explain_rule`, `preview_matches`, `infer_rule`, `create_rule` (only after a preview and passing examples), `validate_rule`, `run_examples`, `discover`, `fix_all`, `promote`, `mine_reviews`), and `sagaro-rules hook`: a post-edit check, a pre-PR check that reports or blocks, a permission prompt before a rule is silenced, and an optional SessionStart rules summary. Every part has an off switch.
- **Skills**: `/sagaro-from-reviews` (PR review comments, via `gh` or pasted → grouped → rules checked by the engine → your store, with an offer to promote) and `/sagaro-rule` (a correction from the session → a rule; only when you run it).

#### Also in the repo

- **PR bot** (a GitHub App, built and tested against replayed webhooks but not registered or hosted): `/rule warn|error|info "message"` on a review comment, or a suggestion block with `/rule replace`, opens a PR that adds the rule; fixes suggested again and again in merged PRs become rule PRs.
- **Docs**: a page per diagnostic, a generated page per rule (`RuleDocsRenderer`), a static docs site, and design, packaging, releasing and performance notes.
- **Samples**: Contoso.Orders and Contoso.Orders.Api; the Bookings dogfood app with ten team rules, 38 pinned diagnostics, a baseline and a dismissed suggestion; a package-only consumer.

### Changed

For anyone who ran a pre-release build:

- Renamed from the working name House Rules: package `Sagaro.Rules`, ids `SR`, rules in `.sagaro/rules/`, CLI `sagaro-rules`. `RuleSet` is now `CompiledRuleSet`.
- The id pool grew from `SR0001`–`SR0999` to the ranges above; existing rules anywhere in `SR0001`–`SR4999` keep working.
- Visual Studio's WebView2 profile moved; the old `%LOCALAPPDATA%\SagaroRules` folder can be deleted.

### Fixed

- The live preview found nothing for operator, unary and statement patterns.
- Fix All dropped one of several fixes that added the same `using`, and a "Fix All" entry appeared for the one-off *create rule* action.
- Method-shaped rule examples failed `fix(bad) == good`, and the VS tool window showed "File not found".

[Unreleased]: https://github.com/KhaiStimpson/sagaro-rules/compare/v0.2.1...HEAD
[0.2.1]: https://github.com/KhaiStimpson/sagaro-rules/compare/v0.2.0...v0.2.1
[0.2.0]: https://github.com/KhaiStimpson/sagaro-rules/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/KhaiStimpson/sagaro-rules/releases/tag/v0.1.0
