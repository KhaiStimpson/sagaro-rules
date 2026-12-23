# Working in this repo

Sagaro Rules turns small YAML files (`.sagaro/rules/*.yaml`) into Roslyn diagnostics and code fixes. One engine runs in IDEs, `dotnet build`, a CLI, a Claude Code plugin and a GitHub App. [README.md](README.md) explains the product; [docs/design.md](docs/design.md) explains why it's built this way.

## Where things live

| To change | Go to |
|---|---|
| Rule parsing, matching, inference, discovery, baselines, the user store | `src/Sagaro.Rules.Core` (no IDE, CLI or file-watching code) |
| Analyzer, code fixes, Ctrl+. refactoring | `src/Sagaro.Rules.Engine` (thin Roslyn host over Core) |
| Commands, MCP server, hooks, the `serve` process the extensions use | `src/Sagaro.Rules.Cli` |
| The GitHub App | `src/Sagaro.Rules.PrBot` |
| NuGet layout and MSBuild wiring | `src/Sagaro.Rules.Package` |
| The Essentials rule pack | `packs/Sagaro.Rules.Essentials` ([docs/packs.md](docs/packs.md)) |
| Rule editor and panels, for both IDEs | `extensions/webview` (Preact) |
| IDE glue | `extensions/vscode`, `extensions/vs` |
| Claude Code plugin | `extensions/claude` |
| Test builders and helpers | `tests/Sagaro.Rules.Testing` (`A.Rule()`, `TestHost`) |

Dependencies point one way: Engine, CLI and PR bot use Core; the extensions reach the CLI only through the `serve` protocol. Logic needed by two hosts belongs in Core.

## Commands

```powershell
dotnet build                                      # everything except the Contoso samples
dotnet test --project tests/Sagaro.Rules.Core.Tests   # one project; also Engine, Cli, Package, PrBot, Samples
dotnet test --project tests/Sagaro.Rules.Core.Tests -- --filter-class "*GlobTests"
dotnet test                                       # all .NET tests
dotnet format SagaroRules.sln --verify-no-changes --exclude samples/
```

In `extensions/webview` or `extensions/vscode`: `npm ci`, then `npm run lint`, `npm run typecheck`, `npm test`. For webview UI changes also run `npm run a11y` and `npm run gauge-check`. `extensions/vs` needs Windows and Visual Studio 2026 ([its README](extensions/vs/README.md)).

`samples/Contoso.Orders` fails to build on purpose (SR0003 is an error), so the root solution doesn't build it.

## This repo checks itself

`src/` and `extensions/vs/src/` build with the released `Sagaro.Rules` and Essentials pack ([src/SelfCheck.targets](src/SelfCheck.targets)), so a new SR5000, SR5010, SR5011 or SR5020 finding fails the build. SR5030 stays off: the CLI writes to the console.

- Fix the finding. If the line is right as it is, use `#pragma warning disable SR5011 // <reason>` and restore it after the line. This repo has no baseline; don't add one for new code.
- Core, Engine and `extensions/vs` have no `TimeProvider`: take the time as a parameter, without adding a package.
- Changing a rule or the engine can't break this check, because it uses released packages. If raising `SagaroSelfCheckVersion` breaks the build, put the old version back ([docs/packaging.md](docs/packaging.md#this-repo-checks-itself)).

## Conventions the build can't check

- Tests are named `Given_<context>_When_<action>_Then_<outcome>`. Add a row to an existing table before writing a new method, and don't test the same behaviour at two levels.
- A bug fix starts with a test that fails.
- Look for an existing helper before writing one. If the same logic appears twice, give it one home.
- Comments say why, not what.
- Use Conventional Commits. Add a line under `Unreleased` in [CHANGELOG.md](CHANGELOG.md) when users would notice the change.

## Don't change by accident

People's repos and installed extensions depend on these. Change one only when that is the task, and update its doc.

| Contract | Defined in | Guarded by |
|---|---|---|
| Rule YAML and the JSON schemas | [docs/rule-format.md](docs/rule-format.md), `schema/` | `RuleSchemaTests`, `StoreSchemaTests` |
| `serve` protocol names and shapes (C# and `extensions/webview/src/protocol` change together) | [docs/protocol.md](docs/protocol.md) | `WireContractTests` |
| Baseline fingerprints, suggestion ids and repo keys: a new hash orphans saved files | Core | pinned values in `BaselineFingerprintTests`, `SuggestionFingerprintTests`, `RepoKeyTests` |
| CLI commands, exit codes and output; MCP tool names | [docs/cli.md](docs/cli.md), [docs/claude-code.md](docs/claude-code.md) | CLI tests |
| Package layout | [docs/packaging.md](docs/packaging.md) | Package tests |

Also:

- Core and Engine stay on `netstandard2.0` and Roslyn 4.8, with no other dependencies: they load inside other people's compilers. That's why the YAML and JSON readers are hand-written.
- StreamJsonRpc and WebView2 in `extensions/vs` stay no newer than Visual Studio ships.
- `extensions/webview/src/styles/gauge` is vendored. Update it with `npm run gauge-update`, never by hand.
- `samples/` stands in for a customer's repo and has its own looser settings on purpose.
