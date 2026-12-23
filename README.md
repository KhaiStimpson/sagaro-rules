<p align="center"><img src="assets/icon/sagaro-rules-128.png" alt="Sagaro Rules icon: a kelpie giving eye to a rust set square" width="96"></p>

# Sagaro Rules

<p align="center"><a href="https://github.com/KhaiStimpson/sagaro-rules/actions/workflows/ci.yml"><img src="https://github.com/KhaiStimpson/sagaro-rules/actions/workflows/ci.yml/badge.svg?branch=main" alt="CI"></a> <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="MIT License"></a> <a href="https://vibecoded.fyi/"><img src="https://vibecoded.fyi/badges/terminal/main/proudly-vibe-coded-midnight-glow.svg" alt="Proudly Vibe Coded - Midnight Glow"></a></p>

**Turn a recurring code review comment into a C# diagnostic.** Write a YAML rule once and Roslyn can flag the same pattern in Visual Studio 2026, VS Code and `dotnet build`. Add a replacement to offer a code fix. Choose error severity to block a build.

[Rules on Sagaro](https://sagaro.stimpson.dev/rules/) · [Install](#install) · [Rule format](docs/rule-format.md) · [Examples](#see-it-working)

## Try a rule

The [Bookings sample](samples/Bookings) has an `IsBlank()` extension that reviewers want everyone to use. Its [SR0010 rule](samples/Bookings/.sagaro/rules/SR0010-use-isblank.yaml) matches a call to `string.IsNullOrWhiteSpace(name)` and offers `name.IsBlank()` in its place.

With the .NET 10 SDK specified in [global.json](global.json), run the sample's rule tests from the repository root. You can do this before installing an extension or packaging the analyser.

```powershell
dotnet restore samples/Bookings/Bookings.slnx
dotnet run --project src/Sagaro.Rules.Cli -c Release -- test samples/Bookings/Bookings.slnx
```

The CLI checks the examples embedded in each rule and reports `All 10 rules pass their examples.` for this sample. For SR0010, the `bad` example should trigger a diagnostic and the `good` example should pass. Here is the rule with its help link omitted.

```yaml
# .sagaro/rules/SR0010-use-isblank.yaml
id: SR0010
title: Use IsBlank() instead of string.IsNullOrWhiteSpace
severity: info
message: "Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace($value$)"
match: "string.IsNullOrWhiteSpace($value:string$)"
replace: "$value$.IsBlank()"
usings:
  - Bookings.Domain.Common
examples:
  bad: |
    if (string.IsNullOrWhiteSpace(name)) return;
  good: |
    if (name.IsBlank()) return;
```

Matching follows symbols, not text: `string.`, `String.`, `System.String.`, `using static` and aliases all match, and a lookalike `Legacy.IsNullOrWhiteSpace` doesn't. The `examples` are the rule's tests.

## What it does

| | |
|---|---|
| **Rule kinds** | `match` an expression, a statement or an attribute (or a list of them), optionally with `replace` for a code fix and Fix All. `require`: every controller has `[Authorize]` or `[AllowAnonymous]`. `forbid`: the Domain project doesn't use EF Core. ([rule format](docs/rule-format.md)) |
| **Layers** | Rules in the repo root's `.sagaro/rules/` apply to every project; a project's own `.sagaro/rules/` adds to them and overrides the same id. No csproj edits. |
| **Rule packs** | Share rules across repos as a NuGet package of YAML files. A repo can override a pack's rule, switch it off, or switch on one the pack ships off. ([packs](docs/packs.md)) |
| **Your own rules** | A user store at `~/.sagaro` adds global, per-repo and per-project layers below the repo's, with no package and no `.sagaro` folder in the repo. Repo rules still win; `promote` moves a rule into the repo, `adopt` copies the repo's into the store. ([store](docs/store.md)) |
| **Ordinary diagnostics** | Each rule has its own id from `SR0001`–`SR8999`, so `.editorconfig` severity, `#pragma` and `NoWarn` work as usual. Help links go to a page per diagnostic, or to the rule's own `helpUrl`. |
| **Baselines** | `sagaro-rules baseline SR0001` records today's violations; they're reported as hidden, new ones at full severity, and the file only shrinks. |
| **Discovery** | Rules your code already implies: a wrapper that call sites bypass (`SR9000` in the IDE), inconsistencies such as `""` vs `string.Empty`, and layer leaks. Accept one as a rule, or dismiss it to `.sagaro/dismissed.yaml`. |
| **Before → after inference** | Paste the code before and after a change, and the rule is worked out from the difference. No LLM: the same input always gives the same rule. |
| **IDE extensions** | VS Code and Visual Studio 2026 add a rule editor with a live "matches N places" preview, inference and a discovery panel. The analyzers, fixes and Ctrl+. *create rule* work without them. |
| **CLI** | `sagaro-rules test` (CI), `check` (findings, or only what changed since a ref), `list`, `discover`, `fix-all`, `baseline`, `pr-scan`, `promote`, `adopt`, `export`, `config`, `install-local`, and `serve` for the extensions. ([cli](docs/cli.md)) |
| **Claude Code** | A plugin (this repo is its marketplace): the active rules at session start, a check before `gh pr create`, a prompt before a rule is silenced, an MCP server over the same engine, and skills that turn PR review comments and your corrections into rules. ([claude-code](docs/claude-code.md)) |
| **PR bot** | A GitHub App: `/rule warn "..."` on a review comment, or a suggestion block with `/rule replace`, opens a PR that adds the rule. Fixes reviewers keep suggesting become rule PRs too. ([pr-bot](docs/pr-bot.md)) |

## See it working

All taken from the real tools on [`samples/Bookings`](samples/Bookings) and `samples/Contoso.Orders`.

| | |
|---|---|
| **Rules as diagnostics** (VS Code): a `require` rule as an error and a `forbid` rule naming what leaked | ![VS Code Problems panel with SR0021 and two SR0020 findings](docs/screenshots/vscode-require-forbid-problems.png) |
| **A statement rule's fix**: the null check becomes `ArgumentNullException.ThrowIfNull`, with Fix All | ![VS Code quick fix menu for SR0014](docs/screenshots/vscode-statement-rule-fix.png) |
| **Rule editor with live preview**: "Matches 3 places in 3 files in 3 projects", each with its rewrite, and the rule inferred from a before/after example | ![VS Code rule editor with live preview and inference](docs/screenshots/vscode-rule-editor-live-preview.png) |
| **A new rule fires straight away**, no window reload | ![VS Code showing a just-created SR0002 in the Problems panel](docs/screenshots/vscode-new-rule-fires-without-reload.png) |
| **Discovery panel**: a convention the code already follows, with the evidence | ![VS Code rule suggestions panel](docs/screenshots/vscode-discovery-panel.png) |
| **Visual Studio 2026**: the `require` rule's lightbulb with the diff preview and Fix All scopes | ![VS 2026 lightbulb adding Authorize](docs/screenshots/vs-require-rule-lightbulb.png) |
| **VS 2026 rule editor** in a tool window, same UI and server as VS Code | ![VS 2026 rule editor tool window with live preview](docs/screenshots/vs-rule-editor-live-preview.png) |
| **VS 2026 picks up a new repo rule** within seconds: it's in the Error List | ![VS 2026 Error List with a newly created SR0002](docs/screenshots/vs-new-rule-fires-without-reload.png) |
| **CLI**: every rule's examples pass, and the baseline burn-down | ![sagaro-rules test and baseline status](docs/screenshots/cli-test-and-baseline-status.png) |
| **PR bot** (replayed webhook): `/rule warn` on a review comment opens a rule PR | ![PR bot replay output for a /rule command](docs/screenshots/prbot-replay-1-rule-command.png) |

## Install

`Sagaro.Rules`, `Sagaro.Rules.Essentials` and `Sagaro.Rules.Cli` go to NuGet.org with each release, starting with 0.2.0. The extensions aren't on a public feed: download them from the [GitHub release](https://github.com/KhaiStimpson/sagaro-rules/releases), which also has the packages and `SHA256SUMS.txt`. A version that isn't on the releases page yet isn't on NuGet.org either. Every piece needs the .NET 10 SDK.

**The package** (analyzers, fixes, create-rule refactoring), and optionally the [Essentials](packs/Sagaro.Rules.Essentials/README.md) rules, in the root `Directory.Build.props`:

```xml
<ItemGroup>
  <PackageReference Include="Sagaro.Rules" Version="0.2.0" PrivateAssets="all" />
  <PackageReference Include="Sagaro.Rules.Essentials" Version="0.2.0" PrivateAssets="all" />
</ItemGroup>
```

Then put rules in `.sagaro/rules/` at the repo root and in any project folder ([packaging](docs/packaging.md)).

**The CLI** (a .NET tool), in the repo's tool manifest, so CI and everyone on the team run the same version as the package:

```powershell
dotnet new tool-manifest    # once per repo
dotnet tool install Sagaro.Rules.Cli --version 0.2.0
dotnet sagaro-rules test path/to/YourSolution.slnx
```

**VS Code**: `code --install-extension sagaro-rules-vscode-0.2.0.vsix` (or *Extensions: Install from VSIX...*).

**Visual Studio 2026**: double-click `Sagaro.Rules.VisualStudio-0.2.0.vsix`, or run it with `VSIXInstaller.exe`, with Visual Studio closed.

**Claude Code**: the plugin installs from this repo, with the CLI bundled:

```
claude plugin marketplace add KhaiStimpson/sagaro-rules
claude plugin install sagaro-rules@sagaro
```

Neither IDE updates the VSIXs by itself; install the next release's files over them. To see diagnostics in the editor, open [Bookings.slnx](samples/Bookings/Bookings.slnx) from a clone and check the Problems panel or Error List.

### From source

`./tools/pack-and-verify.ps1` packs `Sagaro.Rules` and `Sagaro.Rules.Essentials` into `artifacts/packages/` and builds clean consumers from them ([`samples/PackageConsumer/nuget.config`](samples/PackageConsumer/nuget.config) shows the package source). `./tools/build-release.ps1` builds every file a release attaches into `artifacts/release/` (Windows, with Visual Studio 2026 for the VS extension). Extension builds: [VS Code](extensions/vscode/README.md), [Visual Studio](extensions/vs/README.md).

## Docs

| Page | What's in it |
|---|---|
| [design.md](docs/design.md) | Why it exists, the decisions, architecture, risks |
| [rule-format.md](docs/rule-format.md) | Rule format v1: every key, pattern kinds, how matching works, the YAML subset |
| [diagnostics/](docs/diagnostics/README.md) | What each diagnostic means: [rules](docs/diagnostics/rule.md), [SR9000](docs/diagnostics/SR9000.md), [SR9999](docs/diagnostics/SR9999.md) |
| [rules/](docs/rules/README.md) | A generated docs page for each of your rules |
| [store.md](docs/store.md) | The user rule store (`~/.sagaro`): layers, repo key, ids, settings, promote/adopt, local builds |
| [claude-code.md](docs/claude-code.md) | The Claude Code plugin: MCP tools, hooks, skills, settings |
| [cli.md](docs/cli.md) | The `sagaro-rules` commands, exit codes, baselines and fingerprints |
| [protocol.md](docs/protocol.md) | The `serve` JSON-RPC protocol (v2) between the server and the extensions |
| [pr-bot.md](docs/pr-bot.md) | The GitHub App: commands, replay, configuration, setup |
| [packs.md](docs/packs.md) | Rule packs: use one, override it, write one |
| [Sagaro.Rules.Essentials](packs/Sagaro.Rules.Essentials/README.md) | The first rule pack: system clock, blocking calls, `HttpClient`, console |
| [packaging.md](docs/packaging.md) | What's in the package and how rule files reach the analyzer |
| [releasing.md](docs/releasing.md) | Versioning and cutting a release |
| [performance.md](docs/performance.md) | Measured cost: per document, on `dotnet build`, and in the server |
| [site/](docs/site/README.md) | Builds the diagnostics and rule pages into a static site |
| [samples/](samples/README.md), [Bookings](samples/Bookings/README.md), [FINDINGS](samples/Bookings/FINDINGS.md) | The sample repos, and what dogfooding the format found |
| Extensions: [VS Code](extensions/vscode/README.md), [VS 2026](extensions/vs/README.md), [webview](extensions/webview/README.md) | Building, installing, hosting and settings |
| [icon](assets/icon/README.md) | The product icon and how to regenerate it |
| [CHANGELOG.md](CHANGELOG.md) | What changed, per version |

## Layout

```
src/Sagaro.Rules.Core/        rules (parse, load, layer), pattern compiler + matcher, inference, discovery, baselines, rule file writer; no host glue
src/Sagaro.Rules.Engine/      analyzer, code fixes, create-rule refactoring, discovery (SR9000); Roslyn host glue over Core
src/Sagaro.Rules.Package/     packs the Sagaro.Rules NuGet package: Engine + Core as analyzers, buildTransitive rule wiring
src/Sagaro.Rules.Cli/         the sagaro-rules tool: test, check, list, discover, fix-all, baseline, pr-scan, promote, adopt, export, config, serve
src/Sagaro.Rules.PrBot/       the GitHub App (ASP.NET Core): /rule comments, suggestion blocks, mining merged suggestions
extensions/webview/           the rule editor and discovery panel (Preact + Gauge), shared by both extensions
extensions/vscode/            the VS Code extension: hosts the webview, runs the bundled server, reloads projects for new rules
extensions/vs/                the Visual Studio 2026 VSIX: the same webview in WebView2, the same server
extensions/claude/            the Claude Code plugin: MCP server config, hooks, skills; bundles the CLI (build.ps1)
extensions/marketplace/       Marketplace listing copy
schema/                       JSON schemas for rule files and the user store's config.yaml and repos.yaml
tests/                        Core, Engine, Package, Cli, PrBot and Samples tests, plus the shared Testing kit
samples/                      a stand-in customer repo: Contoso.Orders(.Api), Bookings (the dogfood app), PackageConsumer, EssentialsConsumer, RulePack
packs/                        Sagaro.Rules.Essentials, the rule pack released with Sagaro.Rules, and registry.yaml: which rule pack owns which ids
tools/                        pack-and-verify.ps1, prbot-replay, bench, screenshots
assets/icon/                  the product icon
```

Core and Engine target `netstandard2.0` on Roslyn 4.8.0, so they load in VS 2026, C# Dev Kit and `dotnet build`. Rule ids come from the pool `SR0001`–`SR4999` (new repo rules take `SR0001`–`SR3999`, new store rules `SR4000`–`SR4999`); `SR5000`–`SR8999` are for [rule packs](docs/packs.md), in blocks reserved in [`packs/registry.yaml`](packs/registry.yaml); `SR9000` is a discovery suggestion and `SR9999` an invalid rule file.

## Build and test

```powershell
dotnet test                                                     # everything (xunit.v3 on Microsoft.Testing.Platform)
dotnet test -- --filter-not-trait "Category=Integration" --ignore-exit-code 8   # skip the slow package and CLI tests
dotnet build samples/Contoso.Orders                             # fails on purpose: SR0003 is an error
./tools/pack-and-verify.ps1                                     # pack and verify from a clean consumer
dotnet publish src/Sagaro.Rules.Cli -c Release -p:PublishProfile=server   # artifacts/server/, bundled by both extensions
```

The extensions build with npm (`extensions/webview`, `extensions/vscode`) and MSBuild (`extensions/vs`); see their READMEs. CI (`.github/workflows/ci.yml`) runs format, build, tests, pack and consumer verification, `sagaro-rules test` on the samples, and both extensions.

## Working on it

[CONTRIBUTING.md](CONTRIBUTING.md) has the standards and how to send a change. [AGENTS.md](AGENTS.md) is the short guide for coding agents: where things live, the commands, and what must not change by accident.

## Status

**0.2.0.** The [changelog](CHANGELOG.md) has what changed, and the [releases page](https://github.com/KhaiStimpson/sagaro-rules/releases) what is out.

- From 0.2.0, `Sagaro.Rules`, `Sagaro.Rules.Essentials` and `Sagaro.Rules.Cli` are released to NuGet.org. Both extensions install from the [GitHub release](#install): no Marketplace publisher has been chosen.
- The PR bot is built and tested against replayed webhooks, but the GitHub App isn't registered or hosted anywhere.
- Open findings from dogfooding are in [FINDINGS.md](samples/Bookings/FINDINGS.md); open questions are in [design section 13](docs/design.md#13-risks-and-open-questions).

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md); report security problems as described in [SECURITY.md](SECURITY.md).

## Licence

Sagaro Rules is released under the [MIT License](LICENSE). Every release artifact carries it. The extensions, the CLI tool package and the Claude Code plugin also bundle third-party code, listed with its licences in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
