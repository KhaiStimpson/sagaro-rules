# `sagaro-rules` command line

`sagaro-rules` runs your rules outside the IDE: their examples in CI, discovery, fix-all, baselines, PR mining, and the
JSON-RPC server the IDE extensions talk to. It is a .NET tool (`Sagaro.Rules.Cli`, `src/Sagaro.Rules.Cli`).

```powershell
dotnet new tool-manifest                      # once per repo
dotnet tool install Sagaro.Rules.Cli          # from NuGet.org, from 0.2.0; keep it at the Sagaro.Rules package's version
dotnet sagaro-rules --help
```

From source: `dotnet pack src/Sagaro.Rules.Cli -c Release`, then
`dotnet tool install --tool-path .tools Sagaro.Rules.Cli --add-source artifacts/packages`.

Every command takes the solution to load as its first argument: a `.sln`, `.slnx`, `.slnf` or `.csproj`, or a folder
that holds exactly one solution (else exactly one project). Without it, the current folder is used. The tool loads the
code with MSBuildWorkspace and never restores or builds: run `dotnet restore` first. A project that didn't load fully
is named in a warning (on stderr), and results for it may be incomplete.

Rules are read from disk the way the `Sagaro.Rules` package wires them, so a project doesn't need the package for the
CLI to see its rules: the project's own `.sagaro/rules/`, the root's, and **the user store's** global, user repo and user
project layers for this repo ([store.md](store.md)). **The root** is found the same way the package
finds it ([packaging.md](packaging.md)): the nearest folder that has a `.sagaro` folder, never above the folder that
holds `.git` and never the user store itself (`SagaroRoot` in Core is the one implementation). Baselines and `dismissed.yaml` live in the root's `.sagaro/`.

**Every command reads the user store** (`~/.sagaro`, or `SAGARO_HOME`) unless `--no-store` is given, `SAGARO_NO_STORE=1`
is set, or `store.enabled: false` is in `~/.sagaro/config.yaml`. Findings from store rules name the store file, and
commands that touch the store record the clone in `~/.sagaro/repos.yaml` (and its MSBuild link, see store.md).

Output is plain text for people (the answer first, then the evidence; colour only on a terminal, never on its own, and
never with `NO_COLOR` set) or `--format json` for machines. Progress and warnings go to stderr.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | Done: everything passed, or the command did what was asked. |
| 1 | Failures: a rule's example failed or a rule file can't run (`test`); new violations of an error rule (`baseline status`); a finding at `--fail-on` severity (`check`, default error); examples that fail (`promote`); git or gh failed (`promote --pr`). |
| 2 | Usage or configuration: an unknown option or id, two solutions to choose from, a baseline that already exists, an unknown ref (`check --changed-since`), a store rule that isn't there (`promote`), the store switched off for a store command. |
| 3 | The solution or project didn't load (or GitHub couldn't be reached, for `pr-scan --github`). |

## `test` (what CI runs)

Runs every rule's `examples` (bad → exactly one finding, good → none, fix(bad) == good) and checks every rule file for
the problems the analyzer reports as SR9999. Each rule's examples compile against the references of a project the rule
applies to; when they need that project's own code (an internal wrapper such as `IsBlank()`), they run again with its source.
In a [rule pack](packs.md)'s own project it tests every rule in the pack, also those shipped with `enabled: false`. A project
that only references a pack doesn't run the pack's examples; the output names the packs it left out.

```text
> sagaro-rules test samples
Loading Samples.slnx...
All 4 rules pass their examples.

PASS  SR0002  Don't use DateTime.Now  (.sagaro/rules/SR0002-no-datetime-now.yaml)
PASS  SR0003  Don't new up HttpClient  (Contoso.Orders/.sagaro/rules/SR0003-no-new-httpclient.yaml)
PASS  SR0010  Controllers need [Authorize] or [AllowAnonymous]  (Contoso.Orders.Api/.sagaro/rules/SR0010-controllers-need-auth.yaml)
PASS  SR0011  Use ArgumentNullException.ThrowIfNull  (Contoso.Orders.Api/.sagaro/rules/SR0011-throw-if-null.yaml)
```

A failure says why, in the words the examples runner uses:

```text
1 of 3 rules failed its examples.

PASS  SR0001  Use IsBlank() instead of string.IsNullOrWhiteSpace  (.sagaro/rules/SR0001-use-isblank.yaml)
FAIL  SR0002  Don't use DateTime.Now  (.sagaro/rules/SR0002-no-datetime-now.yaml)
      The bad example should produce exactly one SR0002 finding, but it produced none.
PASS  SR0003  Don't new up HttpClient  (src/Shop.Web/.sagaro/rules/SR0003-no-new-httpclient.yaml)
```

(The samples output above comes from a temp copy of `samples/` with a `Samples.slnx` added; `samples/` itself has no solution.)

## `discover`

Rules your code already follows: unused wrappers, inconsistencies, layer leaks ([design.md](design.md) 8.3). Suggestions
that a rule already covers, or that are in `.sagaro/dismissed.yaml`, aren't shown (`--include-dismissed` shows them).
`--format markdown` gives the same report for a PR comment or wiki page.

```text
> sagaro-rules discover samples
Sagaro Rules found 1 suggestion.

1. Use IsBlank() instead of string.IsNullOrWhiteSpace  (unused wrapper)
   IsBlank() wraps string.IsNullOrWhiteSpace(), but 5 call sites in 2 files still call it directly.
   id: unused-wrapper-727507ef59395bf1
   evidence: 5 call sites in 2 files call string.IsNullOrWhiteSpace directly
     Contoso.Orders/CustomerValidator.cs:9:13  if (IsNullOrWhiteSpace(email)) yield return "Email is required";
     Contoso.Orders/CustomerValidator.cs:10:13  if (IsNullOrWhiteSpace(phone)) yield return "Phone is required";
     Contoso.Orders/OrderService.cs:9:13  if (string.IsNullOrWhiteSpace(customerName))
     Contoso.Orders/OrderService.cs:12:13  if (String.IsNullOrWhiteSpace(reference))
     Contoso.Orders/OrderService.cs:20:13  if (System.String.IsNullOrWhiteSpace(trackingCode?.Trim() ?? ""))

Accept one with: sagaro-rules discover --accept <id> [--layer project]. Hide one with: sagaro-rules discover --dismiss <id> --reason "...".
```

| Option | Effect |
|---|---|
| `--accept <id> [--layer repo\|project\|global\|user-repo\|user-project]` | Writes the suggestion as a rule file with the next free id: in the root's `.sagaro/rules/` (repo, the default), next to the csproj the evidence is in (project), or in a layer of your user store (store ids `SR4000`–`SR4999`). |
| `--dismiss <id> [--reason "..."] [--store]` | Adds the suggestion to `.sagaro/dismissed.yaml` (with your user name and the reason), so it isn't suggested again. With `--store`, to your store's `repos/<key>/dismissed.yaml` instead (both are honoured). |
| `--format text\|markdown\|json` | JSON uses the same suggestion shape as the server (see [protocol.md](protocol.md)). |

```text
> sagaro-rules discover samples --accept unused-wrapper-727507ef59395bf1
Created SR0001 in .sagaro/rules/SR0001-use-isblank-instead-of-string-isnullorwh.yaml. Run sagaro-rules test to check it.
```

## `fix-all`

Applies every replace rule's fix across the solution, one pass per document with each `using` added once (the same
`RuleFixer` the IDE's Fix All uses), repeating while nested matches remain. `--rule SR0001` limits it to one rule;
`--dry-run` prints a unified diff and changes nothing. `require` rules aren't fixed here: their fix is a choice between
attributes (`[Authorize]` or `[AllowAnonymous]`), which belongs in the IDE.

```text
> sagaro-rules fix-all samples --dry-run
Would make 6 fixes in 3 files (dry run: nothing was changed).

  SR0001: 5 fixes
  SR0011: 1 fix

--- a/Contoso.Orders/CustomerValidator.cs
+++ b/Contoso.Orders/CustomerValidator.cs
@@ -1,3 +1,4 @@
+using Contoso.Orders.Extensions;
 using static System.String;
 
 namespace Contoso.Orders;
@@ -6,8 +7,8 @@
 {
     public static IEnumerable<string> Validate(string? email, string? phone)
     {
-        if (IsNullOrWhiteSpace(email)) yield return "Email is required";
-        if (IsNullOrWhiteSpace(phone)) yield return "Phone is required";
+        if (email.IsBlank()) yield return "Email is required";
+        if (phone.IsBlank()) yield return "Phone is required";
 
         // Not a match: a different IsNullOrWhiteSpace that happens to share the name.
         if (Legacy.IsNullOrWhiteSpace(phone)) yield return "Legacy check failed";
--- a/Contoso.Orders.Api/ReportFormatter.cs
+++ b/Contoso.Orders.Api/ReportFormatter.cs
@@ -5,7 +5,7 @@
     public string Format(string? customer)
     {
         // SR0011 on purpose: the old null check that ArgumentNullException.ThrowIfNull replaces.
-        if (customer == null) throw new ArgumentNullException(nameof(customer));
+        System.ArgumentNullException.ThrowIfNull(customer);
 
         return $"Report for {customer}";
     }
```

(Shortened; `OrderService.cs` got three more fixes.) Without `--dry-run` it writes the files and lists them with the
fixes per rule.

## `baseline`

Turning a rule on in a big codebase shouldn't produce 2,000 warnings at once ([design.md](design.md) 10). A baseline records
a rule's current violations in `.sagaro/baseline/<id>.json`; the analyzer reports those as **hidden** (in the IDE and
in `dotnet build`) and new ones at the rule's full severity. A baseline only ever shrinks.

Lines the build [suppresses](#what-counts-as-suppressed) are never recorded or called new.

| Command | Effect |
|---|---|
| `baseline SR0002` | Records today's violations of SR0002. Refuses if a baseline exists (use `--update`, or `--force` to re-record). |
| `baseline --all` | Every rule that has violations and no baseline yet. |
| `baseline SR0002 --update` (or `--all --update`) | Keeps only the entries that still occur. Never adds new ones; prints the burn-down. An entry whose line is now suppressed goes too, counted as `suppressed` rather than `fixed`; without the suppression later, that line is new. |
| `baseline status` | Burn-down for every baseline (repo and store); exits 1 when an error rule (`severity: error` in its file) has violations that aren't baselined. |
| `baseline SR0002 --store` | Keeps the baseline in your user store (`~/.sagaro/repos/<key>/baseline/`) instead of the repo. A store rule's baseline always goes there; the analyzer and `check` merge both. |

```text
> sagaro-rules baseline SR0002 samples
SR0002: baselined 1 violation in 1 file (.sagaro/baseline/SR0002.json). They're reported as hidden; new ones keep the rule's severity.

> sagaro-rules baseline status samples
1 of 1 baselined violations remain (0 fixed) across 1 baseline.

  SR0002: 1 baselined → 1 (0 fixed).

> sagaro-rules baseline SR0001 --update        # illustrative: a bigger repo, a month later
SR0001: 42 baselined → 37 (5 fixed). 3 new violations are NOT baselined.
```

The file is sorted so it diffs cleanly:

```json
{
  "ruleId": "SR0002",
  "entries": [
    { "file": "Contoso.Orders/OrderService.cs", "fingerprint": "2c3a13abcd2c5d6c9d59f16b656f6f7f", "snippet": "DateTime.Now" }
  ]
}
```

### Fail the build on new findings

Name the rules in `WarningsAsErrors`, in the root `Directory.Build.props`:

```xml
<PropertyGroup>
  <WarningsAsErrors>$(WarningsAsErrors);SR0002;SR5000</WarningsAsErrors>
</PropertyGroup>
```

Baselined findings stay hidden, and every other finding is an error in each build until it is fixed. It works for your own rules
and a [pack](packs.md)'s, on every target framework, in `dotnet build` and Visual Studio. Needs `Sagaro.Rules` 0.2.1 or
later: before that, naming a rule here or in `.editorconfig` also made its baselined findings errors.

| Setting | Baselined findings | New findings |
|---|---|---|
| `WarningsAsErrors` with the rule's id | hidden | errors |
| `TreatWarningsAsErrors` | hidden | errors, with every other warning |
| `.editorconfig`: `dotnet_diagnostic.SR0002.severity = error` | hidden | errors in the files the section covers |
| `severity: error` in your own rule file | hidden | errors |
| `dotnet build -warnaserror`, or `MSBuildWarningsAsErrors` | hidden | errors, but **an unchanged second build passes** |

**`WarningsAsErrors` wins over `.editorconfig`**, also over `none`. To leave out a folder, raise the rule in `.editorconfig`
instead and set `none` in that folder's section; to leave out a project, add a rule file with the id and `enabled: false` to
its `.sagaro/rules/`.

Avoid `-warnaserror` and `MSBuildWarningsAsErrors`, or build with `--no-incremental`: MSBuild turns the warnings into errors after the compiler has succeeded,
so the next build has nothing to compile. That is true of every analyzer.

The commands go by the severity in the rule file. For a rule that is an error only through a project setting, use
`check --fail-on warning`.

### Fingerprints

A violation is identified by SHA-256 (first 16 bytes, hex) of: the rule id; the file relative to the repo root (forward
slashes); the **enclosing member** from syntax (`OrderService.Create`: types and member name, no namespace, no signature);
the matched code as its **tokens joined by single spaces** (so whitespace, comments and line breaks don't count); and its
**occurrence index** among identical matches (same rule, member and code) in that file, in source order.

- Lines added or removed anywhere, reformatting, and edits to other code keep the fingerprint: the baseline still matches.
- A second identical violation in the same member gets the next index, so it is new and shown at full severity. (If it is
  added *above* the baselined one, the two swap identities; the count stays right, one is hidden and one is shown.)
- An identical violation in another member or file is new.
- Moving code to another file or member, or renaming the member, makes it new. Baselines only shrink, so this errs towards
  showing a violation rather than hiding one.

Core holds the model (`Sagaro.Rules.Core.Baselines`: `BaselineFile`, `BaselineFingerprint`, `BaselineSet`, `BaselineUpdate`,
with a small dependency-free JSON reader so the analyzer package stays dependency-free). The analyzer reads
`.sagaro/baseline/*.json` from AdditionalFiles (the package already wires them) and takes the repo root from the
baseline file's own path. Baselined findings are tagged `NotConfigurable`, so no compiler option or `.editorconfig` severity
changes them.

## `pr-scan`

Repetition mining ([design.md](design.md) 8.4): review suggestions that keep coming back become rules. Each
` ```suggestion ` block in a review comment is paired with the code it replaces (the file at the commented commit via
`git show <commit>:<path>` when the clone has it, else the comment's `diff_hunk`), normalized to a rule, and clustered.

```text
> sagaro-rules pr-scan --input review-comments.json --min-count 1
2 fixes keep coming back (6 review comments, 5 with suggestions).

1. Suggested 4 times by 3 reviewers. Create a rule?  sagaro-rules pr-scan ... --create 1
   string.IsNullOrWhiteSpace($name$)  ->  $name$.IsBlank()
   Reviewers: alice, bob, carol. PRs: #12, #15, #19, #23.
   | # yaml-language-server: $schema=https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/schema/sagaro-rule.schema.json
   | # Created by Sagaro Rules from string.IsNullOrWhiteSpace(name) → name.IsBlank()
   | id: SRxxxx
   | title: "Use $name$.IsBlank() instead of string.IsNullOrWhiteSpace"
   | severity: warning            # error | warning | info | hidden
   | message: "Use $name$.IsBlank() instead of string.IsNullOrWhiteSpace"
   | match: "string.IsNullOrWhiteSpace($name$)"
   | replace: "$name$.IsBlank()"

2. Suggested 1 time by 1 reviewer. Create a rule?  sagaro-rules pr-scan ... --create 2
   Items.Count() > 0  ->  Items.Any()
   ...
```

| Option | Effect |
|---|---|
| `--input <file>` | A JSON array of review comments (format below). |
| `--github owner/repo [--since 2026-09-01] [--save comments.json]` | Fetches the review comments of PRs merged since the date (default: 90 days ago) with the GitHub REST API (`GET /repos/{owner}/{repo}/pulls?state=closed`, then `/pulls/{n}/comments`), using `GITHUB_TOKEN` when set. `--save` keeps the JSON for `--input`. |
| `--repo <folder>` | The local clone (default: the current folder), for `git show` and for where `--create` writes. |
| `--min-count <n>` | Only clusters suggested at least n times (default 2). |
| `--create <n> [--layer repo\|global\|user-repo]` | Writes cluster n as a repo rule with the next free id (or into your user store). Open a PR with it: rules are reviewed like code. |

**Input format**: the objects GitHub's [list review comments](https://docs.github.com/rest/pulls/comments) API returns
(extra fields are ignored). Used: `body` (holds the ` ```suggestion ` blocks), `path`, `line` and `start_line` (the
commented range in `commit_id`; null when the comment is outdated), `original_line`, `original_start_line` and
`original_commit_id` (used when `line` is null), `diff_hunk`, `user.login` (the reviewer), and `pull_request_url`
(the PR number is its last segment; a hand-made file may give `pull_request_number` instead). Example:
`tests/Sagaro.Rules.Cli.Tests/Recorded/github-review-comments.json`.

## `check`

The rules' findings, as the analyzer would report them: repo, project, [rule pack](packs.md) and user store rules, with baselined findings
(repo and store baselines) and suppressed ones left out. It is what Claude's pre-PR hook runs. Store rules' findings end in `[user store]`
and name the store file; a repo rule that shadows a store rule is a warning on stderr.

```text
> sagaro-rules check --changed-since origin/main
Loading Shop.slnx...
Warning: SR0002 in .sagaro/rules/SR0002-no-datetime-now.yaml shadows your store rule SR0002-rule.yaml, so the store rule never runs in this repo. Give one of them another id.
2 rule violations in the changes since origin/main.

src/Shop.Web/OrderClient.cs(18,32): warning SR4001: Log with ILogger instead of Console.WriteLine (SR4001, user store: global/rules/SR4001-no-console.yaml) [user store]
src/Shop.Web/OrderClient.cs(18,56): warning SR0002: Use TimeProvider instead of DateTime.Now so time can be faked in tests (SR0002, SR0002-no-datetime-now.yaml)
```

| Option | Effect |
|---|---|
| (none) | Every document in the solution. |
| `--files <file>...` | Only these files, every line. |
| `--changed-since <ref>` | Only lines added or changed since the merge base of the ref and HEAD, in the working tree (staged or not), plus untracked files. `--whole-files` reports every finding in a changed file. |
| `--fail-on error\|warning\|info\|any\|none` | Exit 1 when a finding is at this severity or above (default `error`, like `dotnet build`). Severities are the rules' own; `.editorconfig` and `WarningsAsErrors` don't change them. |
| `--format text\|json` | JSON: `succeeded`, `scope`, `files`, `baselined`, `findings` (`file`, `line`, `column`, `severity`, `ruleId`, `message`, `layer`, `ruleFile`, `fix`) and `warnings`. |

### What counts as suppressed

`check`, `baseline`, `fix-all`, the MCP tools and the pre-PR hook ask Roslyn, so they agree with the build. They leave out:

- code under `#pragma warning disable`
- code covered by `[SuppressMessage]`, on the code itself or in a global suppression file (`[assembly: SuppressMessage(...)]`)
- rules a project switches off, with `NoWarn` or an `.editorconfig` severity of `none`

## `list`

Every rule file in the repo, in the [rule packs](packs.md) its projects reference and in your store for it, with its layer
and whether it runs: `runs`, `switches on` (the file only switches on the rule it names), `overridden` (a higher layer has the id), `SHADOWED` (a repo rule with the same id hides a store rule; also a warning), `duplicate` (a store
rule that is the same rule as a repo rule, skipped), `disabled` or `broken`. It reads the files only, so it is fast and
needs no restore, except to show packs: it finds those in `obj/project.assets.json`. `--format json` adds the patterns and
messages, `pack`, and `turnsOn` (the file a switch-on file switches on).

```text
> sagaro-rules list
6 of 7 rules run (3 from your user store).

SR0002  global (store)        warning  Rule SR0002
        SHADOWED by SR0002 (.sagaro/rules/SR0002-no-datetime-now.yaml); all projects; user store: global/rules/SR0002-rule.yaml
SR0002  repo                  warning  Don't use DateTime.Now
        runs; all projects; .sagaro/rules/SR0002-no-datetime-now.yaml
SR4003  user project (store)  warning  Rule SR4003
        runs; src/Shop.Core; user store: repos/github.com/contoso/shop/projects/src/Shop.Core/rules/SR4003-rule.yaml
```

## `promote`

`sagaro-rules promote <id> [path] [--layer repo|project] [--project <csproj>] [--pr] [--base <branch>]` moves a store rule
into the repo ([store.md](store.md#moving-rules-between-the-store-and-the-repo)): a new id from `SR0001`–`SR3999`, the
file in the root's `.sagaro/rules/` (or the project's, the default for a user project rule), its examples run against
the project it will apply to, and its store baseline removed. The effective copy is promoted (a user repo rule over a
global one with the same id); a user repo or user project copy is removed from the store, while a global rule stays for
your other repos and is skipped here as a duplicate. If the examples fail, nothing changes and it exits 1.

`--pr` cuts `sagaro-rules/SRxxxx-<slug>` from origin's default branch (or `--base`) in a temporary git worktree, commits
the one file as `feat(rules): add SRxxxx <title>`, pushes it and opens the PR with `gh pr create` (`SAGARO_GH` overrides
the `gh` path). Your checkout isn't touched and the store copy stays until the PR merges; after that it is a duplicate
of the repo rule and is skipped.

```text
> sagaro-rules promote SR4001
Promoted SR4001 to SR0004 in .sagaro/rules/SR0004-no-console-writeline.yaml (repo layer). SR4001 stays in your store's global layer for your other repos; here it's the same rule as SR0004 and is skipped. Its examples pass against Shop.Core.
Commit it and open a PR: rules are reviewed like code.
```

## `adopt`

`sagaro-rules adopt [path] [--layer global|user-repo] [--rule <id>]... [--keep-ids]` copies the repo's rules (every
repo-layer rule, or the ids given) into your store: the global layer by default, so they follow you to other repos.
Each copy takes a store id (`SR4000`–`SR4999`, unless `--keep-ids`) and a `# Adopted from <key> <id>` line; rules the
layer already has are skipped. With `--keep-ids`, a different rule with the same id already in that layer stops the adopt
(exit 2, nothing written) rather than being overwritten. In this repo the copies are duplicates of the repo's rules and
don't report twice.

## `export`

`sagaro-rules export --format claude-md [path] [--output CLAUDE.md]` writes the active rules (every layer) as a compact
Markdown summary, one line per rule with what it flags and the fix. With `--output` it replaces the block between the
`<!-- sagaro-rules:begin -->` and `<!-- sagaro-rules:end -->` markers and keeps the rest of the file. Claude's
SessionStart hook can inject the same summary (`claude.rules: sessionStart`), so the export is optional.

## `config`

Your settings ([store.md](store.md#settings)): `sagaro-rules config` shows the effective value of every setting for the
current repo and where it comes from (default, user, repo); `config get <key>`, `config set <key> <value> [--repo]` and
`config unset <key> [--repo]` read and change `~/.sagaro/config.yaml` or the repo's `~/.sagaro/repos/<key>/config.yaml`.
Unknown keys and values are refused with the allowed ones. `set` and `unset` rewrite the file from its settings; if it
holds anything that wouldn't survive (your own comments, keys that aren't settings), they warn and name each one.

```text
> sagaro-rules config set claude.prePr blockErrors --repo
claude.prePr is now blockErrors for github.com/contoso/shop (C:\Users\me\.sagaro\repos\github.com\contoso\shop\config.yaml).
```

## `serve`

The JSON-RPC server the VS Code and Visual Studio extensions use: JSON-RPC 2.0 over stdin/stdout with LSP
`Content-Length` framing, logs on stderr, exits on `exit` or when stdin closes. The protocol is in [protocol.md](protocol.md).

### Bundling the server in an extension

```powershell
dotnet publish src/Sagaro.Rules.Cli -c Release -p:PublishProfile=server     # artifacts/server/ (~22 MB, 60 files)
```

The `server` publish profile (`src/Sagaro.Rules.Cli/Properties/PublishProfiles/server.pubxml`) makes a framework-dependent,
any-CPU build with English resources only and no apphost; it keeps the `BuildHost-netcore` and `BuildHost-net472`
folders MSBuildWorkspace needs. Copy the folder into the extension as `server/` and launch it as

```text
dotnet <extension folder>/server/sagaro-rules.dll serve
```

with the workspace folder as the working directory. Resolution order: the `sagaro-rules.serverPath` setting, then the
bundled server, then `sagaro-rules` on PATH (the tool). It needs the .NET 10 runtime (it rolls forward to newer majors) and
an SDK for MSBuild; the workspace's `global.json` decides which SDK's MSBuild loads.

## `install-local` and `uninstall-local`

`sagaro-rules install-local` makes store rules work in the IDE and in local builds of repos that don't use the
`Sagaro.Rules` package. It copies the analyzer and the MSBuild wiring to `~/.sagaro/msbuild/local/` and writes
`Sagaro.Rules.Store.props` to MSBuild's per-user ImportBefore folder
(`%LOCALAPPDATA%\Microsoft\MSBuild\Current\Imports\Microsoft.Common.props\ImportBefore\`). That file acts only in git repos the
store has entries for, only in C# projects without the package, and costs at most 17 `Exists` checks at evaluation.
`uninstall-local` removes both (the copy the ImportBefore file points at, wherever the store was). `sagaro-rules list`
warns when the installed analyzer isn't the CLI's version; run `install-local` again to update it. Details and switches:
[store.md](store.md#local-builds).

```text
> sagaro-rules install-local
Installed: C:\Users\me\AppData\Local\Microsoft\MSBuild\Current\Imports\Microsoft.Common.props\ImportBefore\Sagaro.Rules.Store.props
Analyzer and MSBuild files: C:\Users\me\.sagaro\msbuild\local
Active in 1 clone with store entries; every other build is untouched. Projects that use the Sagaro.Rules package keep the package's analyzer.
Reload the solution in your IDE (or run dotnet build) to see store rules. Undo with: sagaro-rules uninstall-local
```

## `mcp`

`sagaro-rules mcp [--workspace <folder or solution>]` is the Model Context Protocol server the Claude Code plugin runs
(stdio, newline-delimited JSON-RPC; logs on stderr). It loads the solution in the background, keeps it warm and answers
the tools in [claude-code.md](claude-code.md#mcp-tools) with the same handlers as `serve`. It also listens on a named pipe
per repo (current user only) so the hooks can check through the warm workspace. `claude.mcp: off` hides every tool.

## `hook`

`sagaro-rules hook session-start|pre-pr|silencing|post-edit` reads a Claude Code hook's JSON on stdin and prints the
hook's answer (or nothing). What each does and its setting: [claude-code.md](claude-code.md#hooks-in-detail).

## `bench` (hidden)

`sagaro-rules bench <solution> [--rules <folder>] [--iterations 3] [--format json]` measures load time, rule set
compile time (cold, warm, cache hit), compiling every project, whole-solution evaluation and per-document cost.
`tools/bench/rules/` is a realistic 15-rule set; `tools/bench/build-delta.ps1` measures `dotnet build` with and
without the analyzer. Results: [performance.md](performance.md).
