# Rule packs

**A rule pack is a NuGet package of rule files.** Reference it next to `Sagaro.Rules`, and its rules run in `dotnet build`,
the IDEs and the CLI of that repo. The repo's own rules still win. A pack holds YAML and a props file, no DLLs, so it
can't run code.

**[`Sagaro.Rules.Essentials`](../packs/Sagaro.Rules.Essentials/README.md)** is a ready-made one: system clock, blocking calls,
`HttpClient` and console output. It is released with `Sagaro.Rules`, at the same version.

A complete sample, with a repo that uses it: [`samples/RulePack`](../samples/README.md#rulepack).

## Use a pack

Reference both packages in the root `Directory.Build.props`, so every project gets the same rules:

```xml
<ItemGroup>
  <PackageReference Include="Sagaro.Rules" Version="..." PrivateAssets="all" />
  <PackageReference Include="Contoso.Rules" Version="1.2.0" PrivateAssets="all" />
</ItemGroup>
```

Packs need `Sagaro.Rules` 0.2.0 or later. A finding names the pack, so nobody looks for the rule in the repo:

```text
warning SR8900: Use DateTime.UtcNow instead of DateTime.Now (SR8900, pack Contoso.Rules.Sample: SR8900-no-datetime-now.yaml)
```

`sagaro-rules list` shows every pack rule with its pack, version and whether it runs.

### Change what a pack does

Add a file with the rule's id to the repo's `.sagaro/rules/` (every project) or a project's `.sagaro/rules/` (that one):

| To | Write |
|---|---|
| Switch a rule off | `id: SR8903` and `enabled: false` |
| Switch on a rule the pack ships off | `id: SR8901` and `enabled: true`, and nothing else |
| Replace a rule with your own | A whole rule file with the pack rule's id |
| Make new findings fail the build | No file: `<WarningsAsErrors>$(WarningsAsErrors);SR8900</WarningsAsErrors>` in `Directory.Build.props` ([why this one](cli.md#fail-the-build-on-new-findings)) |
| Change its severity for some files | `.editorconfig`: `dotnet_diagnostic.SR8900.severity = suggestion` |

- The switch-on file runs **the pack's rule as the pack has it**, so there is no copy to keep up to date. It can't change
  anything else: another key without `match`, `require` or `forbid` is an error, not a partial override.
- `.editorconfig` can't switch on a rule that is off with `enabled: false`: the analyzer never runs it.
- A switch file does nothing in a project without the pack, so one repo-wide file is fine when only some projects use
  the pack. If the pack is there but has no rule with that id, it is a warning (SR9999).
- A repo rule with a pack id that no referenced pack has still runs, with a warning: it overrides nothing.

### Precedence

Lowest to highest: your user store (global, user repo, user project), then **packs**, then the repo, then the project.

Packs rank **above** the [user store](store.md). A pack is referenced from files in the repo, so CI and every teammate get
it, and everything the repo checks in already wins over a personal store. If the store won, your build would differ from
CI's. So:

- Store rules can't use pack ids. To try a change to a pack's rule, put it in the repo or in `.editorconfig`.
- A store rule that is the same rule as a pack's is skipped, so it doesn't report twice.
- A repo file never switches on a store rule, because CI doesn't have the store.

Two packs with the same id clash and neither rule runs; a repo rule with that id settles it.

### Existing violations

`sagaro-rules baseline SR8900` (or `--all`) works as for any rule. The file goes in the repo's `.sagaro/baseline/`, and
new violations are still reported, as errors if you raise the rule. See [cli.md](cli.md#baseline).

### Scope globs

`scope.include` and `scope.exclude` in a pack are relative to the consuming repo's root: the folder that holds `.git`, else
the one that holds `.sagaro`, else the project folder. In a pack, prefer `**/...` globs and `scope.projects`.

## Write a pack

```text
Contoso.Rules/
  Contoso.Rules.csproj
  sagaro/rules/SR5101-no-sync-over-async.yaml
  buildTransitive/Contoso.Rules.props
  build/Contoso.Rules.props
```

1. **Reserve a block of 100 ids** in [`packs/registry.yaml`](../packs/registry.yaml) with a pull request. Pack ids are
   `SR5000`–`SR8999`; a rule outside them doesn't run in a pack. `SR8900`–`SR8999` is for samples and tests, and is never
   published. Nothing checks at build time that a pack keeps to its block, only that no two packs in a project clash.
2. **Copy the project from [`samples/RulePack/Contoso.Rules.Sample`](../samples/RulePack/Contoso.Rules.Sample)** and rename
   the csproj and both props files to your package id. The props files' content stays the same: they take the pack's name
   from their file name.
3. **Write rules** in `sagaro/rules/`, in the [ordinary format](rule-format.md), with `examples`. Ship one switched off with
   `enabled: false` when not every repo will want it.
4. **Test it**: `sagaro-rules test` in the pack's folder runs every rule's examples, also those shipped off. The project's
   `Sagaro.Rules` reference is what makes this work. In a repo that only references the pack, `test` leaves its examples out.
5. `dotnet pack`.

Never reuse the id of a rule you removed: baselines and `#pragma`s in other repos still name it. A new rule, or a stricter
one, can add warnings to every repo that updates, so say so in the release notes.

## How it works

The pack's props add its files as `AdditionalFiles` with `SagaroKind="rule"`, `SagaroLayer="pack"` and `SagaroPack` (the
package id). `Sagaro.Rules`' targets add `SagaroBaseDirectory`. `check`, `test`, `baseline` and `serve` read the same items
from the loaded projects. `list`, `export`, the hooks and MCP's `list_rules` don't load projects: they read
`obj/project.assets.json`, so **they show packs only after a restore**.

## Not built

- `sagaro-rules pack diff` (what an update would add) is planned: [design.md](design.md#9-rule-packs).
- The PR bot reads the repo through GitHub and doesn't see packs. It can propose a rule that a pack already has.
- `install-local` adds the analyzer to repos without the package; it doesn't add packs.
