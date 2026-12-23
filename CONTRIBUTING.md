# Contributing to Sagaro Rules

Thanks for helping. Bug reports, rule-format ideas and pull requests are all welcome.

## Before you start

- For anything bigger than a small fix, open an issue first so we can agree on the approach.
- Read [docs/design.md](docs/design.md) for how the pieces fit together, and [docs/rule-format.md](docs/rule-format.md) for the YAML.

## Build and test

You need the .NET SDK pinned in [`global.json`](global.json), and Node 24 for the extensions (20.14 or later works).

```powershell
dotnet test                                    # everything
dotnet test -- --filter-not-trait "Category=Integration" --ignore-exit-code 8   # skip the slow package and CLI tests
dotnet format SagaroRules.sln --verify-no-changes --exclude samples/
./tools/pack-and-verify.ps1                    # pack and verify from a clean consumer
```

The extensions build with npm (`extensions/webview`, `extensions/vscode`: `npm ci`, `npm run lint`, `npm run typecheck`, `npm test`) and MSBuild (`extensions/vs`). See each extension's README.

## Standards

The build enforces them, so CI fails if they're broken:

- [`.editorconfig`](.editorconfig) and [`Directory.Build.props`](Directory.Build.props): nullable, warnings as errors, `latest-recommended` analyzers, code style in build. Run `dotnet format` before pushing.
- The repo's own rules: `src/` is checked with the released Sagaro.Rules and its Essentials pack ([how, and how to allow a line](docs/packaging.md#this-repo-checks-itself)).
- Package versions live only in [`Directory.Packages.props`](Directory.Packages.props), except the version the repo checks itself with, in [`src/SelfCheck.targets`](src/SelfCheck.targets).
- Tests use xunit.v3 + Shouldly and are named `Given_<context>_When_<action>_Then_<outcome>`, and build their data with `A.Rule()` and `TestHost`.
- TypeScript is strict and linted with Biome.
- `samples/` stands in for a customer repo and has its own settings on purpose. Leave it outside the main standards.

## Pull requests

- Keep each PR to one change, with tests for new behaviour and bug fixes.
- Add a line to [CHANGELOG.md](CHANGELOG.md) under `Unreleased` if users would notice the change.
- If a change affects what the IDE shows, include a screenshot.
- Use [Conventional Commits](https://www.conventionalcommits.org/) style for commit messages (`feat:`, `fix:`, `docs:` …).

By contributing, you agree that your contributions are licensed under the [MIT License](LICENSE).
