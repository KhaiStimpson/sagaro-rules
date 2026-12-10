# Sagaro Rules (prototype)

**Does this code follow our rules?** Sagaro Rules turns your team's unwritten coding rules into real Roslyn analyzers and code fixes, without writing analyzer code. Each finding says what to do and points at the rule file behind it.
Highlight some code, press Ctrl+., and pick *Sagaro Rules: …*. The rule is a small YAML file in the repo, and it runs in Visual Studio 2026, VS Code and `dotnet build` / CI.

```yaml
# samples/.sagaro/rules/SR0001-use-isblank.yaml
id: SR0001
title: "Use IsBlank() instead of string.IsNullOrWhiteSpace"
severity: warning
message: "Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace"
match: "string.IsNullOrWhiteSpace($value:string$)"
replace: "$value$.IsBlank()"
usings:
  - Contoso.Orders.Extensions
```

Matching is semantic: `string.`, `String.`, `System.String.`, `using static` and aliases all match, and a lookalike `Legacy.IsNullOrWhiteSpace` doesn't.

Design: [docs/design.md](docs/design.md)

## See it working

These screenshots were taken before the rename, so they show the working name "House Rules", `HR` IDs and `.rules/` folders. Today these are "Sagaro Rules", `SR` IDs and `.sagaro/rules/`.

| | |
|---|---|
| **Rules as squiggles** (VS Code): a repo rule (warning) and a project rule (error) | ![](docs/screenshots/01-vscode-squiggles-and-problems.png) |
| **Discovery**: `IsBlank()` wraps `string.IsNullOrWhiteSpace`, but 5 call sites bypass it | ![](docs/screenshots/02a-vscode-discovery-hover.png) |
| **…one click creates the rule** (repo or project level) | ![](docs/screenshots/02b-vscode-discovery-create-rule.png) |
| **Highlight → create rule**: Ctrl+. on any call | ![](docs/screenshots/03-vscode-highlight-create-rule.png) |
| **The new rule fires on every spelling** | ![](docs/screenshots/04-vscode-new-rule-live.png) |
| **Code fix + Fix All** | ![](docs/screenshots/05-vscode-replace-fix.png) |
| **Fix All result** (this run exposed two bugs that are now fixed; see design section 15) | ![](docs/screenshots/06-vscode-after-fix-all.png) |
| **Visual Studio 2026**: same engine, no extension | ![](docs/screenshots/07-vs2026-squiggles.png) |
| **VS 2026 lightbulb** with diff preview, Fix All scopes and create-rule actions | ![](docs/screenshots/08-vs2026-lightbulb-fix-and-create-rule.png) |

## Try it

```powershell
dotnet test                                      # Core + Engine tests (xunit.v3 on Microsoft.Testing.Platform)
dotnet build samples/Contoso.Orders              # fails: SR0003 is an error (that's the point)
./tools/pack-and-verify.ps1                      # packs artifacts/packages/Sagaro.Rules.<version>.nupkg and builds samples/PackageConsumer from it
```

In your own repo, the package is all you need: `<PackageReference Include="Sagaro.Rules" Version="0.1.0" PrivateAssets="all" />`, then rules in `.sagaro/rules/` at the repo root and in any project folder. How the package finds them: [docs/packaging.md](docs/packaging.md). Releasing: [docs/releasing.md](docs/releasing.md), [CHANGELOG.md](CHANGELOG.md).

Open `SagaroRules.sln` in VS 2026 or VS Code, then open `samples/Contoso.Orders/Extensions/StringExtensions.cs` and press Ctrl+. on `IsBlank`.
In VS Code, a newly created rule file shows up after a project reload (a known gap, see design section 15).

## Layout

```
src/Sagaro.Rules.Core/        rules (parse, load, layer), pattern compiler + matcher, wrapper discovery, rule file writer; no host glue
src/Sagaro.Rules.Engine/      analyzer, code fix, create-rule refactoring, discovery (SR9000); Roslyn host glue over Core
src/Sagaro.Rules.Package/     packs the Sagaro.Rules NuGet package: Engine + Core as analyzers, buildTransitive rule wiring
src/Sagaro.Rules.Cli/         the sagaro-rules tool: test, discover, fix-all, baseline, pr-scan, serve (docs/cli.md, docs/protocol.md)
src/Sagaro.Rules.PrBot/       GitHub App: /rule comments, suggestion blocks and merged suggestions become rule PRs (docs/pr-bot.md)
tests/Sagaro.Rules.Testing/   shared test kit: A.Rule() builder, in-memory TestHost, snippets
tests/Sagaro.Rules.Core.Tests/    parser, loader/layering, id pool, pattern compiler, rule file writer
tests/Sagaro.Rules.Engine.Tests/  analyzer, code fixes, layering, discovery, invalid rules (in-memory workspace)
tests/Sagaro.Rules.Package.Tests/ package layout, Roslyn 4.8 compatibility, rule wiring, consumer build (slow: Category=Integration)
tests/Sagaro.Rules.Cli.Tests/    CLI commands and serve end to end on restored temp copies of Fixtures/ (slow: Category=Integration)
tests/Sagaro.Rules.PrBot.Tests/  PR bot: signatures, idempotency, the three flows end to end on replayed payloads, GitHub contract suite
samples/.sagaro/rules/             repo-level rules (every project under samples/)
samples/Contoso.Orders/.sagaro/rules/   project-level rules (same id overrides the repo rule)
samples/Directory.Build.props    wires Engine + Core in as analyzers and imports the package's rule wiring from source
samples/PackageConsumer/         a customer repo that uses only the packed Sagaro.Rules (incl. a Roslyn 4.8 compiler project)
tools/pack-and-verify.ps1        pack + verify from a clean consumer; .github/workflows/ci.yml runs it in CI
tools/prbot-replay/              replays recorded webhooks into the PR bot in-process (fake GitHub) and prints what it did
```

Core and Engine target `netstandard2.0` on Roslyn 4.8.0 so they load in VS 2026, C# Dev Kit and `dotnet build`; both ship in the package under `analyzers/dotnet/cs`. Rule ids come from the pool `SR0001`–`SR4999`; `SR9000` is a discovery suggestion and `SR9999` an invalid rule file.

## Coding standards

Adapted from the Avidesk .NET and testing standards, and enforced by the build: [`.editorconfig`](.editorconfig) (explicit types, braces, file-scoped namespaces, naming) and [`Directory.Build.props`](Directory.Build.props) (nullable, warnings as errors, `latest-recommended` analyzers, code style in build). Package versions live only in [`Directory.Packages.props`](Directory.Packages.props). Tests use xunit.v3 + Shouldly, are named `Given_<context>_When_<action>_Then_<outcome>`, and build their data with `A.Rule()` and `TestHost`. `samples/` is deliberately outside all of this (its own `.editorconfig` and props), because it stands in for a customer repo.
