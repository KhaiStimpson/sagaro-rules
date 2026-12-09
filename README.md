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
dotnet test tests/Sagaro.Rules.Engine.Tests        # 7 tests
dotnet build samples/Contoso.Orders              # fails: SR0003 is an error (that's the point)
```

Open `SagaroRules.sln` in VS 2026 or VS Code, then open `samples/Contoso.Orders/Extensions/StringExtensions.cs` and press Ctrl+. on `IsBlank`.
In VS Code, a newly created rule file shows up after a project reload (a known gap, see design section 15).

## Layout

```
src/Sagaro.Rules.Engine/      analyzer (rules from .sagaro/rules/*.yaml), code fix, create-rule refactoring, discovery (SR9000)
samples/.sagaro/rules/             repo-level rules (every project under samples/)
samples/Contoso.Orders/.sagaro/rules/   project-level rules (same id overrides the repo rule)
samples/Directory.Build.props    wires rules + engine in (the NuGet package's .props will do this)
tests/                      in-memory analyzer + code fix tests
```
