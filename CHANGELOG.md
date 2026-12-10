# Changelog

All notable changes to Sagaro Rules are recorded here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html). The `Sagaro.Rules` package's release notes are taken from this file (the section for the version being packed, else `Unreleased`).

## [Unreleased]

### Added

- `Sagaro.Rules` NuGet package (local `.nupkg`): Engine and Core as analyzers, and `buildTransitive` props/targets that add `.sagaro/rules/**/*.yaml` (repo root and project), `.sagaro/dismissed.yaml` and `.sagaro/baseline/*.json` as `AdditionalFiles` with no csproj edits.
- Package verification: a consumer sample built from the package only, a Roslyn 4.8 compiler variant, and a reference check that keeps the analyzers loadable on Roslyn 4.8 hosts.
- GitHub Actions CI: format, build, test, pack and consumer verification.
- `sagaro-rules` .NET tool (`Sagaro.Rules.Cli`): `test`, `discover`, `fix-all`, `baseline`, `pr-scan` and `serve` (the JSON-RPC server the IDE extensions bundle). See `docs/cli.md` and `docs/protocol.md`.
- Baselines: `.sagaro/baseline/<id>.json` records a rule's current violations by a line-shift-stable fingerprint; the analyzer reports them as hidden and new ones at full severity.

## [0.1.0] - Unreleased

First MVP release. Details to be filled in before tagging.

### Added

- Rule format v1 (`docs/rule-format.md`): `match` / `replace` / `usings`, `enabled`, `helpUrl`, `examples`, `scope`, `require` and `forbid` rules.
- Engine analyzer for repo and project rule layers (the most specific layer wins), with a fixed diagnostic id pool `SR0001`–`SR4999`.
- Replace code fix with a single-pass Fix All that adds each `using` once.
- Create-rule refactoring (Ctrl+. on selected code) for repo or project rules.
- Discovery: unused-wrapper suggestions (`SR9000`); invalid rule files are reported as `SR9999`.

### Prototype (pre-0.1.0)

- Semantic pattern matching for invocations, member access, object creation and identifiers, verified in Visual Studio 2026 and VS Code (C# Dev Kit).

[Unreleased]: https://github.com/KhaiStimpson/sagaro-rules/compare/v0.1.0...HEAD
[0.1.0]: https://github.com/KhaiStimpson/sagaro-rules/releases/tag/v0.1.0
