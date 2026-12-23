# Packaging

Sagaro Rules ships as one NuGet package, **`Sagaro.Rules`**, built by `src/Sagaro.Rules.Package`. `packs/Sagaro.Rules.Essentials` packs an optional [rule pack](packs.md) next to it. A local build puts both in `artifacts/packages/`; a release publishes both to NuGet.org, with the `Sagaro.Rules.Cli` tool ([cli.md](cli.md)) ([releasing.md](releasing.md)).

## What's in the package

| Entry | Why |
|---|---|
| `analyzers/dotnet/cs/Sagaro.Rules.Engine.dll` | Analyzer, code fixes, create-rule refactoring, discovery. |
| `analyzers/dotnet/cs/Sagaro.Rules.Core.dll` | Rules, matcher, discovery heuristics; loads next to the Engine in the host's analyzer context. |
| `buildTransitive/Sagaro.Rules.props` | Defaults (`SagaroRulesAutoInclude`), `CompilerVisibleProperty` for `SagaroRulesRoot`, `CompilerVisibleItemMetadata` for the rule files' metadata. |
| `buildTransitive/Sagaro.Rules.targets` | Finds the repo root, adds the `.sagaro` files as `AdditionalFiles`, and gives rule packs their scope base. |
| `buildTransitive/Sagaro.Rules.Store.targets` | Adds the user rule store's files (`~/.sagaro`, [store.md](store.md)) in local builds. |
| `build/Sagaro.Rules.props`, `build/Sagaro.Rules.targets` | Import the `buildTransitive` files, for NuGet clients that don't read `buildTransitive/`. |
| `README.md` | The package readme. |
| `icon.png` | The product icon, from `assets/icon/sagaro-rules-128.png`. |

No `lib/` assets and no dependencies: `DevelopmentDependency=true` (consumers get `PrivateAssets=all`), `IncludeBuildOutput=false`, `SuppressDependenciesWhenPacking=true`. The DLLs embed their symbols, with source link, so an analyzer crash (AD0001) names the file and line. Release notes come from the `CHANGELOG.md` section for the packed version (else `Unreleased`). License: MIT (`PackageLicenseExpression`) (see [`LICENSE`](../LICENSE)).

The version lives in one place: `VersionPrefix` (and an optional `VersionSuffix`) in the root `Directory.Build.props`.

## How rule files reach the analyzer

A project needs only the `PackageReference`. The `.targets` add these as `AdditionalFiles`:

| Files | Layer |
|---|---|
| `<project folder>/.sagaro/rules/**/*.yaml` (and `.yml`) | project rules |
| `<root>/.sagaro/rules/**/*.yaml` (and `.yml`) | repo rules |
| `<root>/.sagaro/dismissed.yaml` (if it exists) | dismissed discovery suggestions |
| `<root>/.sagaro/baseline/*.json` | baselines |

Rule files are removed from `None`, so Solution Explorer shows them once (as `AdditionalFiles`). Each rule file carries
`SagaroLayer` metadata (`repo`, `project`), and the props make `SagaroKind`, `SagaroLayer`, `SagaroBaseDirectory` and
`SagaroPack` visible to the analyzer (`CompilerVisibleItemMetadata`), so layering is explicit.

### Rule packs

A [rule pack](packs.md) is a separate package that adds its own `AdditionalFiles`, from `buildTransitive/<package id>.props`:

| Metadata | Value |
|---|---|
| `SagaroKind` | `rule` |
| `SagaroLayer` | `pack` |
| `SagaroPack` | the package id, shown in findings |
| `SagaroBaseDirectory` | set by `Sagaro.Rules.targets`, for scope globs: the folder holding `.git`, else the root below, else the project folder |

Its rule files are in `sagaro/rules/` in the package. The CLI looks for that folder in restored packages, so it is part of
the contract. `SagaroRulesAutoInclude=false` doesn't leave packs out: remove the reference instead.

### The user store in local builds

When `~/.sagaro` (or `SAGARO_HOME`) exists, `Sagaro.Rules.Store.targets` also adds:

| Files | `SagaroLayer` | `SagaroBaseDirectory` |
|---|---|---|
| `~/.sagaro/global/rules/**/*.yaml` | `global` | the repo root (the folder holding `.git`) |
| `~/.sagaro/repos/<key>/rules/**/*.yaml` | `userRepo` | the repo root |
| `~/.sagaro/repos/<key>/projects/<project folder>/rules/**/*.yaml` | `userProject` | the project folder |
| `~/.sagaro/repos/<key>/baseline/*.json`, `dismissed.yaml` | (`SagaroKind` `baseline`, `dismissed`) | the repo root |

The repo key comes from the link file `~/.sagaro/msbuild/links/<repo root as a file name>.props` that `sagaro-rules`
writes for every clone the store has entries for (MSBuild can't run git); the targets read the key out of it as text
rather than importing it, so a damaged link can't break the build. Without one, only global rules are added.
CI has no store, so a CI build never sees store rules. Switch it off with `<SagaroRulesUseStore>false</SagaroRulesUseStore>`
(or `-p:SagaroRulesUseStore=false`), or the `SAGARO_NO_STORE=1` environment variable.

Repos that don't use the package can get the same through `sagaro-rules install-local` ([store.md](store.md#local-builds)).

### Finding the root

No marker file is needed. In order:

1. **`$(SagaroRulesRoot)`**, if you set it (in the project or a `Directory.Build.props`). A relative path is relative to the project folder.
2. Otherwise, **walk up from the project's parent folder** and take the first folder that contains a `.sagaro` folder. The walk **stops at the folder that contains `.git`** (a folder or, in a worktree or submodule, a file), so a repo never picks up rules from outside itself, such as a `.sagaro` in your user profile. It also stops after 16 levels. **The user store is never a root**: the walk skips `~/.sagaro` and `SAGARO_HOME`, which a project outside a git repo would otherwise find.
3. Otherwise, if the **project folder itself** contains `.sagaro`, the project folder is the root (a project at the repo root). Its rules are then added once, not twice.
4. Otherwise there is no root, and only project rules (if any) are used.

A project that sits next to `.git` never looks above itself. With `.sagaro` folders at several ancestor levels, the nearest one wins: Sagaro Rules has two layers (repo and project), not one per folder.

MSBuild has no loops and `GetDirectoryNameOfFileAbove` only finds files, so the walk is unrolled in the `.targets`; it is plain property evaluation, so IDEs see the same items as `dotnet build`.

### Switches

| Property | Default | Effect |
|---|---|---|
| `SagaroRulesRoot` | found as above | The folder whose `.sagaro/` applies to every project. Visible to the analyzer as `build_property.SagaroRulesRoot`. |
| `SagaroRulesAutoInclude` | `true` | `false` adds no `.sagaro` files (rule packs still add theirs); wire `AdditionalFiles` yourself. |
| `SagaroRulesUseStore` | `true` | `false` leaves the user rule store out of local builds. |
| `SagaroStoreHome` | `SAGARO_HOME`, else `~/.sagaro` | Where the store is. |

The analyzer gets the assembly name (for `scope.projects`) from the compilation, so no other property is passed through.

### In this repo

`samples/Directory.Build.props` and `samples/Directory.Build.targets` import the package's own `buildTransitive` files from `src/Sagaro.Rules.Package` and reference Engine + Core as analyzers, so the dev loop uses the same wiring without packing.

### This repo checks itself

`src/` and `extensions/vs/src/` are checked with the **released** `Sagaro.Rules` and `Sagaro.Rules.Essentials`, at the
version in [`src/SelfCheck.targets`](../src/SelfCheck.targets). Warnings are errors, so a finding fails `dotnet build`, the
IDE's build and CI. Tests, samples and packs don't import it.

It uses `PackageDownload` and imports the packages' build files itself. A `PackageReference` is a cycle (NU1108), also with
`PrivateAssets="all"`: `src/Sagaro.Rules.Package` has the package id `Sagaro.Rules` and depends on Engine and Core. Two effects:

- `sagaro-rules list` reads packs from `project.assets.json`, which doesn't have downloads, so it doesn't show the pack here.
  `check` and `baseline` do see it.
- The user store is off for these projects, so a personal rule can't fail this repo's build.

**Allow one line:** `#pragma warning disable SR5011 // <why this line is right>`, and restore it after the line. For an
existing violation that should be fixed later, record it instead: `dotnet run --project src/Sagaro.Rules.Cli -- baseline SR5000
src/Sagaro.Rules.Cli/Sagaro.Rules.Cli.csproj --no-store`. It also records lines a `#pragma` already allows; remove those entries.

**When the check breaks the build:**

| Cause | Do |
|---|---|
| A rule or engine change in this repo | It can't: the check uses the released packages. |
| A new `SagaroSelfCheckVersion` reports too much, or fails | Put the previous version back in `src/SelfCheck.targets`, fix the rule, and raise it after the next release. |
| "isn't loaded" | Run `dotnet restore` and build again. In an IDE, reload the solution. |
| Findings differ from CI's | The package cache may hold a local build of that version. `source` in `~/.nuget/packages/sagaro.rules/<version>/.nupkg.metadata` should be nuget.org; if not, delete that version's `sagaro.rules` and `sagaro.rules.essentials` folders and restore. |

## Verification

| What | Where |
|---|---|
| Pack both packages, list their files, build clean consumers with their own package cache, assert the diagnostics | `tools/pack-and-verify.ps1` (PowerShell 7, any OS) |
| The same, automated, in a temp copy with a unique prerelease version | `tests/Sagaro.Rules.Package.Tests` |
| Rule wiring (root discovery, `.git` boundary, de-duplication, `None` removal, switches) by real MSBuild evaluation | `RuleFileWiringTests` |
| Store wiring (every layer with its metadata, link, switches) by real MSBuild evaluation | `StoreWiringTests` |
| install-local (only linked repos, never twice with the package, the switch, project settings and `None` seen in the targets phase, escaped paths, a real build failing on a store rule) | `InstallLocalWiringTests` |
| Exact package entries and nuspec metadata | `PackageContentsTests` |
| The Essentials pack: contents, every rule's examples, and which rules each project of `samples/EssentialsConsumer` gets | `EssentialsPackTests` |
| Roslyn 4.8 compatibility | `RoslynCompatibilityTests` |

`samples/PackageConsumer` is the consumer: its own `Directory.Build.props`/`.targets`/`Directory.Packages.props` (nothing from `src/`), its own `nuget.config` (`Sagaro.Rules` only from `artifacts/packages`), repo rules in `.sagaro/rules` and three projects:

- `Contoso.Billing`: repo rules, a project override of `SR0101` and a project-only `SR0102`.
- `Contoso.Shipping`: repo rules only.
- `Contoso.Roslyn48`: built by the **Roslyn 4.8 compiler** (`Microsoft.Net.Compilers.Toolset` 4.8.0, `LangVersion` 12). .NET 9+ SDKs override a toolset package's compiler paths unless `RoslynCompilerType` is set to something other than `Core`/`Framework`, so the project sets it. The 4.8 `csc.dll` runs on the .NET 10 runtime (its runtimeconfig rolls forward), so it can still target `net10.0`; the .NET 10 targeting pack's own source generators need Roslyn 4.14 and are dropped from that one project, so any CS9057 left is about Sagaro.Rules. The build prints `SagaroCompiler: <path>` as evidence of which compiler ran.

### Roslyn compatibility check

Core and Engine must load in hosts with Roslyn 4.8. `RoslynCompatibilityTests` reads the assemblies **out of the packed `.nupkg`** with `System.Reflection.Metadata` and fails if:

- any `Microsoft.CodeAnalysis*` reference is newer than `4.8.0.0`, or
- any reference is neither in the package nor provided by a Roslyn 4.8 host: `netstandard` 2.0, the Roslyn compiler/workspace assemblies, and the netstandard2.0 dependencies of `Microsoft.CodeAnalysis.Common` / `Workspaces.Common` 4.8.0, each capped at the assembly version those packages ship (for example `System.Collections.Immutable` 7.0.0.0).

It also builds the `Contoso.Roslyn48` consumer and fails on CS8032/CS8033/CS9057 (analyzer can't load) or AD0001 (analyzer threw), and if `SR0100` isn't reported there.

### Running the tests

```powershell
dotnet test                                                        # everything, including the package tests
dotnet test -- --filter-not-trait "Category=Integration" --ignore-exit-code 8   # skip the slow ones
dotnet test --project tests/Sagaro.Rules.Package.Tests             # only the package tests
./tools/pack-and-verify.ps1                                        # the manual end-to-end check
```

(`--ignore-exit-code 8`: Microsoft.Testing.Platform exits with 8 when an assembly runs zero tests, which is what the filter does to the package tests.)

The package tests need network access on a cold NuGet cache (`Microsoft.Net.Compilers.Toolset` 4.8.0 comes from nuget.org), and they delete the unique `sagaro.rules/<version>` folder they created in the global packages folder when they finish.
