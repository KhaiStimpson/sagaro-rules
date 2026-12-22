# The user rule store (`~/.sagaro`)

**Your own Sagaro rules, outside the repo.** The store holds rules for every repo you open, for one repo, or for one
project in it, without the `Sagaro.Rules` package and without a `.sagaro` folder in the repo. The CLI, the IDE
extensions, a local build (`install-local` or the package) and Claude Code (the [plugin](../extensions/claude/README.md))
all read it. Rules in the repo still win over it, and CI never sees it.

```text
~/.sagaro/                                  (%USERPROFILE%\.sagaro on Windows; SAGARO_HOME overrides it)
  config.yaml                               your settings (schema/sagaro-store-config.schema.json)
  repos.yaml                                the repos the store knows: key → name and clone paths (schema/sagaro-repos.schema.json)
  global/rules/*.yaml                       global layer: every repo the store knows
  repos/<repo-key>/
    config.yaml                             settings for this repo only (overrides config.yaml)
    rules/*.yaml                            user repo layer: every project in this repo
    projects/<project folder>/rules/*.yaml  user project layer: one project (folder relative to the repo root; .root for a project at the root)
    baseline/<id>.json                      your baselines, merged with the repo's .sagaro/baseline/
    dismissed.yaml                          your dismissed suggestions, merged with the repo's .sagaro/dismissed.yaml
  msbuild/                                  written by the tools, never by hand (see "MSBuild" below)
```

Rule files in the store are ordinary rule files (format v1, [rule-format.md](rule-format.md)).

## Layers

Lowest to highest precedence. A higher layer replaces a rule with the same id; `enabled: false` in a higher layer
switches an inherited rule off.

| # | Layer | Where | Applies to | CLI `--layer` | Protocol `layer` |
|---|---|---|---|---|---|
| 1 | global | `~/.sagaro/global/rules/` | every repo the store knows | `global` | `global` |
| 2 | user repo | `~/.sagaro/repos/<key>/rules/` | every project in that repo | `user-repo` | `userRepo` |
| 3 | user project | `~/.sagaro/repos/<key>/projects/<folder>/rules/` | that project | `user-project` | `userProject` |
| 4 | pack | a [rule pack](packs.md) (NuGet package) | projects that reference it | (not writable) | `pack` |
| 5 | repo | `<root>/.sagaro/rules/` | every project under the root | `repo` | `repo` |
| 6 | project | `<project>/.sagaro/rules/` | that project | `project` | `project` |

Precedence is **explicit**, by layer, not by how deep a file sits on disk: store files live outside the repo, so the
old "deepest folder wins" rule can't order them. Inside the repo it still holds: every in-repo file outranks the store and packs,
and among them the deepest `.sagaro` folder wins (root, then `src`, then `src/App`), whether a tool labels a folder repo
or project; two files with one id in folders at the same depth clash and neither runs. Every tool hands the loader `(path, text, layer)`; the analyzer gets
the layer from `AdditionalFiles` metadata (`SagaroLayer`). A rule file without a layer (wired in by hand) is
classified the old way: `.sagaro/rules/` at the shallowest folder is the repo layer, deeper ones are project layers.

Scope globs in a store rule are relative to the repo root (global and user repo) or to the project folder (user
project), exactly as if the file were in that folder's `.sagaro/rules/`.

### Shadowing

- **A repo or project rule with the same id as a store rule shadows it.** That's usually a mistake (the store rule
  never runs in this repo), so `sagaro-rules check` and `sagaro-rules list` warn: *"SR4001 in .sagaro/rules/SR4001-x.yaml
  shadows your store rule ~/.sagaro/global/rules/SR4001-y.yaml"*.
- **A store rule that is the same rule as a repo or pack rule** (same kind, patterns, replacement, `require`/`forbid`) is
  skipped in that repo, so a rule that was promoted with `--pr`, or adopted from this repo, doesn't report twice.
  `list` shows it as a duplicate.
- Store-on-store shadowing (a user project rule over a user repo rule) is what layers are for, and isn't warned about.

## Repo key

Store rules for a repo are found by its **key**, so every clone and worktree of the repo shares them:

- The git `origin` URL, normalized: no scheme, user, port or `.git`; `host:path` becomes `host/path`; lower case.
  `git@github.com:Owner/Repo.git`, `https://github.com/owner/repo` and `ssh://git@github.com:22/Owner/Repo` are all
  `github.com/owner/repo`. Characters other than letters, digits and `-_.~` are dropped, then empty, `.` and `..`
  parts; an origin that leaves no host or no path this way is treated as no origin.
- A repo with no `origin` (or no git at all): `local/<16 hex>`, a SHA-256 of its root path (lower case, forward
  slashes). Moving such a repo loses its store rules; give it a remote, or move `repos/local/<hash>` by hand.

The **repo root** for the store is the folder that holds `.git` (else the nearest folder with `.sagaro`, else the
solution folder). It is found the same way as before: `SagaroRoot` and its `.git` boundary are unchanged, and the
store is a separate lookup by key, never a directory walk. That walk skips the store's own folder, so a project in your
home folder with no `.git` doesn't take `~/.sagaro` for its repo's.

`repos.yaml` is an index the tools keep up to date: each key, a friendly name (the last part of the key) and the clone
paths seen. Every `sagaro-rules` command that touches the store records the clone it ran in.

## Ids

| Ids | For |
|---|---|
| `SR0001`–`SR3999` | New repo and project rules (`discover --accept`, `createRule`, `promote`, the Ctrl+. refactoring, the PR bot) |
| `SR4000`–`SR4999` | New store rules |
| `SR5000`–`SR8999` | [Rule packs](packs.md); in the repo, only to override or switch a pack's rule |
| `SR9000`, `SR9999` | Discovery suggestions, invalid rule files |

The analyzer accepts `SR0001`–`SR4999` at every layer but packs (existing repo rules in
`SR4000`+ keep working). A store rule outside `SR4000`–`SR4999` loads with an SR9999 warning, because it can collide
with the repo's own rules. A new global id is unique across the whole store; a new user repo or user project id is
unique across the global layer, that repo's store, and the repo's own rules.

## Diagnostics from the store

A finding from a store rule names the store file, so nobody hunts for it in the repo:

```text
warning SR4001: Use IClock.Now instead of DateTime.Now (SR4001, user store: repos/github.com/owner/repo/rules/SR4001-no-datetime-now.yaml)
```

Baselines and dismissals in the store work like the repo's: `sagaro-rules baseline SR4001` writes
`repos/<key>/baseline/SR4001.json` (a repo rule's baseline still goes in the repo unless you pass `--store`), and the
analyzer, the CLI and discovery use both files.

## Settings

`~/.sagaro/config.yaml` holds your defaults; `~/.sagaro/repos/<key>/config.yaml` overrides them for one repo, key by
key. Nothing goes in the repo. Every feature can be switched off. `sagaro-rules config` shows the effective settings
and sets them (`sagaro-rules config set claude.prePr blockErrors [--repo]`).

```yaml
# yaml-language-server: $schema=https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/schema/sagaro-store-config.schema.json
store:
  enabled: true              # false: no tool reads the store (same as --no-store everywhere)
claude:
  rules: mcpOnly             # mcpOnly: Claude looks rules up with list_rules | sessionStart: a summary is added when a session starts | off
  prePr: report              # report | blockErrors | blockNew | off: the check before `gh pr create` and PR-creation tools
  postEdit: on               # on: check each edited .cs file (through the running MCP server) | off
  silencing: ask             # ask: #pragma/NoWarn/.editorconfig none/baseline growth for SR ids asks you first | off
  mcp: on                    # off: the MCP server offers no tools
  fromReviews: on            # off: /sagaro-from-reviews stops at once
  ruleFromCorrection: on     # off: /sagaro-rule stops at once
  newRuleLayer: userRepo     # where Claude writes new rules: userRepo | userProject | global
  offerPromote: on           # off: Claude doesn't offer to promote a rule it created
```

| Setting | Default | Off means |
|---|---|---|
| `store.enabled` | `true` | Store ignored by the CLI, serve, MCP, the package wiring and install-local (the build-time switches are below) |
| `claude.rules` | `mcpOnly` | `sessionStart`: a summary of the active rules is added when a session starts. `off`: no summary and no rule lookup hint |
| `claude.prePr` | `report` | No check before a PR is created |
| `claude.postEdit` | `on` | No check after edits; findings reach Claude from builds and the pre-PR check |
| `claude.silencing` | `ask` | Claude may add suppressions without asking |
| `claude.mcp` | `on` | The MCP server lists no tools |
| `claude.fromReviews`, `claude.ruleFromCorrection` | `on` | The skill says it is switched off and stops |
| `claude.offerPromote` | `on` | No promote offer after a rule is created |

## Moving rules between the store and the repo

- **`sagaro-rules promote <id> [--layer repo|project] [--pr]`** moves a store rule into the repo: a new id from
  `SR0001`–`SR3999`, the file in `<root>/.sagaro/rules/` (or the project's, for `--layer project`; the default for a
  user project rule), its examples run against the project, and once they pass the store copy is removed if it is a user
  repo or user project rule (if they fail, nothing changes). The effective copy is promoted (a user repo rule over a
  global one with the same id). A global rule stays in the store for your other repos; in this repo it's then the same
  rule as the promoted one and is skipped. `--pr` instead cuts a branch `sagaro-rules/SRxxxx-<slug>` from the default branch in a temporary
  worktree (your checkout isn't touched), commits the one file, pushes and opens a PR titled
  `feat(rules): add SRxxxx <title>` with `gh`, like the PR bot. The store copy stays until the PR merges; after that
  it is a duplicate of the repo rule and is skipped.
- **`sagaro-rules adopt [--layer global|user-repo] [--rule <id>]... [--keep-ids]`** copies the repo's rules into the
  store (default: the global layer, so they follow you to other repos), each with a new id from `SR4000`–`SR4999`
  (unless `--keep-ids`) and a `# Adopted from <key> <id>` line. In this repo the copies are duplicates of the repo's
  rules and are skipped.

## Local builds

The store reaches `dotnet build` and the IDEs' squiggles in one of two ways. Both are off on a machine without a
store, so CI never sees store rules.

- **The package** (repos that already use `Sagaro.Rules`): its targets add the store's rules for this repo as
  `AdditionalFiles` (with `SagaroLayer` metadata), so a local build reports them too. Opt out with
  `<SagaroRulesUseStore>false</SagaroRulesUseStore>` (or `-p:SagaroRulesUseStore=false`).
- **`sagaro-rules install-local`** (repos without the package): drops `Sagaro.Rules.Store.props` into MSBuild's
  per-user `ImportBefore` folder (`%LOCALAPPDATA%\Microsoft\MSBuild\Current\Imports\Microsoft.Common.props\ImportBefore\`
  on Windows, `~/.local/share/Microsoft/MSBuild/Current/Imports/Microsoft.Common.props/ImportBefore/` on Linux and macOS:
  `$(MSBuildUserExtensionsPath)\Current\Imports\...`, which `Microsoft.Common.props` imports after `Directory.Build.props`
  and the NuGet props). That props file only hooks `Sagaro.Rules.Local.targets` into the targets phase (through
  `CustomAfterMicrosoftCSharpTargets`, still importing whatever that pointed at before), so the wiring sees the project's
  own `SagaroRulesRoot`, `SagaroRulesAutoInclude` and `SagaroRulesUseStore`, and runs after the SDK's default items. It
  references a copy of the analyzer in `~/.sagaro/msbuild/local/` and adds the store rules, so store rules squiggle in
  the IDE and fail a local build without touching the repo. `uninstall-local` removes both; `sagaro-rules list` warns
  when that copy is from another sagaro-rules version (run `install-local` again).

The import is written to be safe for every other build on the machine:

- It does nothing unless the project's repo is **linked**: the tools write `~/.sagaro/msbuild/links/<path>.props`
  (the clone path made into a file name; it holds the repo key) for each clone that has store entries, and remove it
  when the last one goes. MSBuild can't run git, so this file is how a build finds its key; the build reads the key out
  of it as text, so a damaged link can't break the build. Global rules alone don't make a repo act. While git doesn't
  answer (a busy machine), the tools don't touch the link, and refuse to write store rules, baselines or settings
  under the repo's key until it does.
- Every path in the files it writes is escaped for MSBuild and XML, so an apostrophe or `--` in a user or folder name
  can't break a build. (A `%` in the store's path still stops MSBuild's wildcards from finding rule files there.)
- It skips projects that already get the analyzer from the package (`SagaroRulesPackageImported`), so there is never a
  second copy of the analyzer.
- At evaluation time it costs one unrolled walk to `.git` (at most 16 `Exists` checks) and one more `Exists`; nothing
  runs, and no file is read except the small link file in a linked repo.
- Only C# projects (`.csproj`) are touched; in a linked repo it adds the analyzer, the repo's own `.sagaro` rules (the
  package's wiring, copied next to the analyzer) and the store's rules.
- `SagaroRulesUseStore=false` or `SAGARO_NO_STORE=1` switches it off for one build; `store.enabled: false` isn't read by
  MSBuild (no YAML at evaluation time), so `uninstall-local` is the way to switch it off for good.

## Claude Code

The plugin in [`extensions/claude`](../extensions/claude/README.md) bundles the CLI and uses the store: rules reach
Claude at session start (or through the MCP server's `list_rules`), a check runs before a PR is created, silencing a
rule asks you first, and `/sagaro-from-reviews` and `/sagaro-rule` create store rules after the engine has checked
them. New rules go to `claude.newRuleLayer` (the user repo layer by default), with an offer to promote them.
