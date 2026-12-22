# `sagaro-rules serve` protocol v2

The contract between the server (`src/Sagaro.Rules.Cli/Serve`, DTOs in `Serve/Protocol/`) and its clients: the VS Code
and Visual Studio extensions, and the shared webview, whose TypeScript mirror is
`extensions/webview/src/protocol/types.ts` and `methods.ts`. Change both together. Background: [design.md](design.md#71-the-server).

## Version 2: the user store

Version 2 adds the user store's layers ([store.md](store.md)). The server speaks both: `initialize` answers with
`min(client's protocolVersion, 2)`, and **a v1 client gets v1 behaviour** (no store rules in `listRules`, only `repo` and
`project` in `createRule`). With v2 and the store on (`sagaro-rules serve` reads it unless `--no-store`):

- `initialize` → `capabilities.storeLayers: true` and `capabilities.layers`: `["global", "userRepo", "userProject", "repo", "project"]`
  (lowest precedence first; `["repo", "project"]` when the store is off or the client is v1).
- `sagaro/workspaceLoaded` → `store: { home, repoKey, repoRoot }`.
- `listRules` → `layer` can be `global`, `userRepo` or `userProject`; `shadowedBy` names the in-repo rule that hides a
  store rule (same id, or the same rule).
- `createRule` → `layer` can be a store layer (`projectPath` needed for `userProject`); new store rules get ids from
  `SR4000`–`SR4999`, repo and project rules from `SR0001`–`SR3999`. `projectsToReload` lists every project for a global
  or user repo rule.
- `readRule` → `layer` says which store layer a store file is at.

[Rule packs](packs.md) added the `pack` layer to `listRules` in both versions. It is never in `capabilities.layers`: those
are the layers `createRule` can write to. A client that doesn't know a layer should show its name.

## Transport

- JSON-RPC 2.0 over the server's stdin/stdout with LSP framing (`Content-Length: n\r\n\r\n{json}`). Logs go to stderr;
  nothing else is ever written to stdout. A UTF-8 BOM before the first header (a .NET Framework host with a UTF-8
  console code page can write one) is skipped.
- Every request and notification takes **one params object** (`vscode-jsonrpc`'s `RequestType<P, R>`); parameterless
  ones (`shutdown`, `exit`, `listRules`, `listProjects`) accept no params at all or `{}`.
- `initialize`'s `capabilities.methods` lists every request the server supports; clients check it before calling a newer one.
- JSON is camelCase; absent optional fields are left out. Paths are absolute file system paths as the server sees them.
  Positions are LSP-style: zero-based `line` and `character` (UTF-16). `TextSpan`s (`{ start, length }`) are offsets into
  a text the client sent (a pattern or snippet).
- `$/cancelRequest` cancels a running request (previewMatches, discover, ...).
- The server exits after `exit`, or when stdin closes (the IDE went away).

Launch: `dotnet <extension>/server/sagaro-rules.dll serve` (see [cli.md](cli.md#bundling-the-server-in-an-extension)).

## Errors

Expected failures come back as JSON-RPC errors whose `message` is a plain sentence for the user, shown as-is:

| Code | When | `data` |
|---|---|---|
| `-32001` | `createRule` with a draft that can't run | `{ "errors": ProtocolError[] }`, each with `field` (`match`, `replace`, `message`, `scope.include`, `examples.bad`, `id`, `projectPath`, ...) so the UI can put it on the right form field |
| `-32002` | A request before `initialize`, or after the workspace failed to load (`message` is the load error) | |
| `-32602` | `dismissSuggestion` with an id discovery no longer produces; `readRule` on a missing file or one without an id | |
| `-32800` | The request was cancelled (`$/cancelRequest`) | |

`ProtocolError`: `{ message, field?, span? }`.

## Lifecycle

### `initialize` (request)

Answers at once; the workspace loads in the background and every other request waits for it.

```json
→ { "workspace": "C:/src/shop/Shop.slnx", "clientName": "vscode", "protocolVersion": 2, "watchFiles": false, "warmUp": true }
← { "protocolVersion": 2, "serverVersion": "0.1.0", "msBuildVersion": "10.0.403", "roslynVersion": "5.12.0-1.26502.2",
    "capabilities": { "methods": ["initialize", "shutdown", "previewMatches", "inferRule", "generalizeSelection", "discover",
                                   "dismissSuggestion", "createRule", "listRules", "listProjects", "readRule",
                                   "runExamples", "validateRule"],
                      "notifications": ["exit", "sagaro/progress", "sagaro/workspaceLoaded", "sagaro/solutionChanged",
                                        "sagaro/rulesChanged", "sagaro/didChange", "sagaro/didChangeWatchedFiles"],
                      "previewRuleDrafts": true, "storeLayers": true,
                      "layers": ["global", "userRepo", "userProject", "repo", "project"] } }
```

`workspace` may be a `.sln`, `.slnx`, `.slnf`, `.csproj`, or a folder holding one. `watchFiles: true` (Visual Studio)
makes the server watch the root with a `FileSystemWatcher` (debounced 300 ms; bin/obj/.git ignored; a buffer overflow
reloads everything). `false` (VS Code) means the client forwards file events and unsaved buffers. `warmUp` (default true)
compiles every project after the load so the first preview is fast.

### `shutdown` (request) and `exit` (notification)

`shutdown` → `null`; then `exit` ends the process (exit code 0).

## Notifications: server → client

```json
"sagaro/progress"        { "stage": "load", "message": "Loaded Shop.Core (net10.0)", "done": 1, "total": 2 }
"sagaro/workspaceLoaded" { "workspace": "C:/src/shop/Shop.slnx", "projectCount": 2, "documentCount": 14, "loadMs": 2396,
                           "diagnostics": [ { "kind": "warning", "message": "..." } ],
                           "projectsNotLoaded": ["C:/src/shop/src/Shop.Web/Shop.Web.csproj"] }
"sagaro/workspaceLoaded" { "workspace": "C:/src/missing", "projectCount": 0, "documentCount": 0, "loadMs": 3, "diagnostics": [],
                           "error": "C:/src/missing doesn't exist. Give a .sln, .slnx, .slnf or .csproj file, or a folder that holds one." }
"sagaro/solutionChanged" { "version": 4, "paths": ["C:/src/shop/src/Shop.Web/OrderClient.cs"], "reason": "didChange" }
"sagaro/rulesChanged"    { "paths": ["C:/src/shop/.sagaro/rules/SR0004-no-console-writeline.yaml"] }
```

- `workspaceLoaded` is sent exactly once per load. With `error`, nothing loaded and requests fail with that message.
  `projectsNotLoaded` lists projects that loaded only partly (not restored or never built); say "run dotnet restore".
- `progress.stage`: `load`, `warmUp` (with `done`/`total`), `discover`.
- `solutionChanged.reason`: `didChange` (unsaved buffer), `fileChanged` (C# file on disk), `projectReloaded` (a
  csproj/props/targets/sln/global.json changed; the projects are reloaded in the background), `refresh` (watcher overflow).
  `version` increases with every change; previews report the version they ran on.
- `rulesChanged` is sent for rule files, baselines and `dismissed.yaml` that changed on disk (or that `createRule` and
  `dismissSuggestion` wrote). Rules are always read from disk, so the next request sees them.

## Notifications: client → server

```json
"sagaro/didChange"             { "path": "C:/src/shop/src/Shop.Web/OrderClient.cs", "text": "namespace Shop.Web; ..." }
"sagaro/didChange"             { "path": "C:/src/shop/src/Shop.Web/OrderClient.cs", "text": null }
"sagaro/didChangeWatchedFiles" { "changes": [ { "path": "C:/src/shop/src/Shop.Core/New.cs", "type": "created" } ] }
```

`text: null` drops the unsaved buffer (closed or saved) and goes back to the file on disk. `type` is `created`,
`changed` or `deleted` (LSP's 1, 2, 3 are accepted).

## Requests

### `previewMatches`

Runs a pattern, or a whole rule draft, over the solution through the real rule evaluation: a draft's `scope` applies
(file globs relative to the root, or to `projectPath`'s folder for a project rule). A text pre-filter on the pattern's
key name skips documents that can't match. The counts are always complete; `matches` is capped at `maxResults` (500).

```json
→ { "pattern": "string.IsNullOrWhiteSpace($value:string$)", "replace": "$value$.IsBlank()", "maxResults": 100 }
→ { "rule": { "match": "System.DateTime.Now", "scope": { "projects": ["Shop.Web"] } }, "projectPath": null, "projects": ["Shop.Web"] }
← { "totalMatches": 3, "fileCount": 2, "projectCount": 2, "truncated": false, "solutionVersion": 4, "elapsedMs": 12, "errors": [],
    "matches": [ { "path": "C:/src/shop/src/Shop.Core/Customers/CustomerValidator.cs", "project": "Shop.Core",
                   "range": { "start": { "line": 6, "character": 12 }, "end": { "line": 6, "character": 43 } },
                   "text": "string.IsNullOrWhiteSpace(name)", "lineText": "        if (string.IsNullOrWhiteSpace(name))",
                   "replacement": "name.IsBlank()", "bindings": { "value": "name" } } ] }
```

A pattern or draft that can't run gives `errors` (with `field`) and no matches. `projects` limits the run to project
(assembly) names or csproj paths.

### `inferRule`

Before/after snippets → a rule (design 8.2). With `context`, names and types come from that place in the document
(its current text, unsaved buffer included).

```json
→ { "before": "string.IsNullOrWhiteSpace(customer.Name)", "after": "customer.Name.IsBlank()",
    "context": { "path": "C:/src/shop/src/Shop.Core/Customers/CustomerValidator.cs", "position": { "line": 6, "character": 12 } } }
← { "draft": { "title": "Use $name$.IsBlank() instead of string.IsNullOrWhiteSpace", "message": "...", "severity": "warning",
               "match": "string.IsNullOrWhiteSpace($name$)", "replace": "$name$.IsBlank()" },
    "placeholders": [ { "name": "name", "text": "customer.Name", "before": [ { "start": 26, "length": 13 } ], "after": [ { "start": 0, "length": 13 } ] } ],
    "ambiguities": [], "errors": [], "notes": ["..."] }
```

`ambiguities`: `{ message, options: [ { label, draft, placeholders } ] }` when the same code appears more than once in
Before. On failure, `errors` holds one ProtocolError (`field` `before` or `after`) and `draft` is empty.

### `generalizeSelection`

"Create Rule from Selection": the innermost expression, statement or attribute covering `range` in the document's
current text becomes a typed pattern, as the Ctrl+. refactoring does. Alternatives: the ban rule, and a replace-with-wrapper
rule when the compilation has a wrapper for that API (e.g. `IsBlank()` for `string.IsNullOrWhiteSpace`).

```json
→ { "path": "C:/src/shop/src/Shop.Core/Customers/CustomerValidator.cs",
    "range": { "start": { "line": 6, "character": 12 }, "end": { "line": 6, "character": 22 } } }
← { "draft": { "title": "Don't use string.IsNullOrWhiteSpace(...)", "message": "string.IsNullOrWhiteSpace(...) is not allowed here",
               "severity": "warning", "match": "string.IsNullOrWhiteSpace($value:string$)" },
    "display": "string.IsNullOrWhiteSpace(...)",
    "alternatives": [ { "label": "Warn on every string.IsNullOrWhiteSpace(...)", "draft": { "...": "the ban rule" } },
                      { "label": "Replace with value.IsBlank() everywhere",
                        "draft": { "title": "Use IsBlank() instead of string.IsNullOrWhiteSpace", "match": "string.IsNullOrWhiteSpace($value:string$)",
                                   "replace": "$value$.IsBlank()", "usings": ["Shop.Core.Extensions"] } } ],
    "errors": [] }
```

When nothing selectable is there: `draft: null`, no alternatives, one error ("Select a call, a property or field, a 'new',
a statement or an attribute: that's what a rule can match.").

### `discover`

```json
→ { "includeDismissed": false, "kinds": ["inconsistency"] }
← { "suggestions": [ { "id": "inconsistency-4f0c6a2e9b1d7a35", "kind": "inconsistency", "title": "Use string.Empty instead of \"\"",
                       "explanation": "6 of 7 empty strings use string.Empty (86%).", "count": 1,
                       "evidence": [ { "path": "C:/src/shop/src/Shop.Core/Customers/CustomerNames.cs",
                                       "range": { "start": { "line": 16, "character": 59 }, "end": { "line": 16, "character": 59 } },
                                       "text": "public static string Initials(string? name) => name ?? \"\";" } ],
                       "draft": { "title": "...", "match": "\"\"", "replace": "string.Empty" } } ] }
```

`kind`: `unusedWrapper`, `inconsistency`, `layerLeak` (`knownFootgun` is reserved). Every suggestion has a `draft`.
A wrapper's missing nullability attributes (Core's `wrapperNullability`, which has no rule to write) aren't sent as
suggestions of their own: the unused-wrapper suggestion's explanation says which attributes to copy first.
`dismissed: true` marks entries from `.sagaro/dismissed.yaml` when `includeDismissed` is set. `evidence` is capped at 50.

### `dismissSuggestion`

```json
→ { "id": "inconsistency-4f0c6a2e9b1d7a35", "reason": "both are fine here" }
← { "projectsToReload": ["C:/src/shop/src/Shop.Core/Shop.Core.csproj", "C:/src/shop/src/Shop.Web/Shop.Web.csproj"] }
```

Writes the entry (with the OS user name and the reason) to `<root>/.sagaro/dismissed.yaml` and sends `rulesChanged`.
`projectsToReload` lists the csproj files of every project under the root, but only when this dismissal created
`dismissed.yaml`: like a new rule file, a new `AdditionalFiles` item reaches the analyzer only once the projects
re-evaluate, so hosts touch them as after `createRule`. It is empty when the file already existed. Servers before this
field answered `null`; treat that as empty.

### `createRule`

```json
→ { "draft": { "title": "No Console.WriteLine", "match": "System.Console.WriteLine($x$)" }, "layer": "project",
    "projectPath": "C:/src/shop/src/Shop.Web/Shop.Web.csproj", "dryRun": false }
← { "id": "SR0004", "path": "C:/src/shop/src/Shop.Web/.sagaro/rules/SR0004-no-console-writeline.yaml",
    "content": "# yaml-language-server: $schema=...\n# Created by Sagaro Rules\nid: SR0004\n...", "projectsToReload": ["C:/src/shop/src/Shop.Web/Shop.Web.csproj"] }
```

- A new rule gets the next free id (across the root's, every project's and the store's rules) and goes in the root's
  `.sagaro/rules/` (`layer: "repo"`, `projectPath: null`), next to `projectPath` (`layer: "project"`), or (v2) in a store
  layer: `global`, `userRepo`, or `userProject` with `projectPath`. Repo and project ids come from `SR0001`–`SR3999`, store ids from `SR4000`–`SR4999`.
  A draft may have a rule pack's id (`SR5000`–`SR8999`) at the repo and project layers, when a loaded project references a pack with that rule: it overrides it.
- **Editing**: a draft whose `id` is an existing rule's overwrites that rule's file (wherever it is) instead of taking a new id.
- The draft is parsed and compiled first; problems fail the request with code `-32001` and `data.errors` (see Errors).
- `projectsToReload`: the csproj files the rule applies to (the project, or every project the repo rule reaches and its
  `scope.projects` allows). VS Code doesn't see a new rule file until its project reloads: touch these files' timestamps.
- `dryRun: true` returns `content` and `path` without writing.

### `listRules`

```json
→ {}
← { "rules": [ { "id": "SR0002", "title": "Don't use DateTime.Now", "severity": "warning",
                 "path": "C:/src/shop/.sagaro/rules/SR0002-no-datetime-now.yaml", "layer": "repo", "enabled": true,
                 "kind": "match", "projects": ["Shop.Core", "Shop.Web"], "overriddenBy": [] } ],
    "errors": [ { "path": "C:/src/shop/.sagaro/rules/SR0009-broken.yaml", "message": "'match' is empty. ...", "line": 2, "severity": "error" } ] }
```

Every rule file the projects load, sorted by id. `layer`: `repo`, `project`, `pack`, or (v2) `global`, `userRepo`, `userProject`.
`pack`: for the `pack` layer, the package id. `turnsOn`: for a file with only `id` and `enabled: true`, the rule file it switches on.
`enabled`: for a pack rule shipped off, true when a file here switches it on.
`projects`: where this file is the effective rule (and its scope allows the project). `overriddenBy`: files that win
over it in some project (same id, higher layer), or switch it off there. `shadowedBy` (v2): the in-repo rule that hides this store rule.
`errors`: the SR9999 problems.

### `listProjects`

The projects the server analyzes (projects referenced only as analyzers are left out), for project pickers and for
touching csproj files after `createRule`.

```json
→ (no params, or {})
← { "projects": [ { "name": "Shop.Core", "path": "C:/src/shop/src/Shop.Core/Shop.Core.csproj" },
                  { "name": "Shop.Web", "path": "C:/src/shop/src/Shop.Web/Shop.Web.csproj" } ] }
```

### `readRule`

A rule file as a draft, to edit it: send the draft back to `createRule` (it keeps its `id`, so the file is overwritten).
A rule pack's file reads as `layer: "repo"`: sending it back writes the repo's override, never the package.

```json
→ { "path": "C:/src/shop/src/Shop.Web/.sagaro/rules/SR0003-no-new-httpclient.yaml" }
← { "draft": { "id": "SR0003", "title": "Don't new up HttpClient", "severity": "error", "message": "...",
               "match": "new System.Net.Http.HttpClient()", "examples": { "bad": "...", "good": "..." } },
    "layer": "project", "projectPath": "C:/src/shop/src/Shop.Web/Shop.Web.csproj", "errors": [] }
```

A file that doesn't exist, or has no `id`, fails with `-32602`.

### `runExamples`

Runs a draft's `examples` (bad → exactly one finding, good → none, fix(bad) == good) against a project's references
(`projectPath`, else the first project the rule applies to), exactly as `sagaro-rules test` does.

```json
→ { "rule": { "match": "System.DateTime.Now", "examples": { "bad": "var t = DateTime.Now;", "good": "var t = DateTime.UtcNow;" } } }
← { "status": "passed", "reasons": [], "project": "Shop.Core", "errors": [] }
```

`status`: `passed`, `failed` (`reasons` say why, one per failed check) or `skipped` (no examples). A draft that can't
run is `failed` with `errors`.

### `validateRule`

Parses and compiles a draft without touching the workspace (works before the load finishes).

```json
→ { "rule": { "title": "Broken", "match": "string.IsNullOrWhiteSpace($value$)", "replace": "$other$.IsBlank()" } }
← { "valid": false, "errors": [ { "message": "'replace' uses $other$, but 'match' doesn't bind it, ...", "field": "replace" } ],
    "warnings": [], "content": "id: SR4999\ntitle: \"Broken\"\n..." }
```

## Rule drafts

`RuleDraft` is a rule as it would be written (rule format v1, [rule-format.md](rule-format.md)): `id?`, `title?`,
`severity?`, `message?`, `enabled?`, `helpUrl?`, exactly one of `match` (+ `replace?`, `usings?`), `require`
(`{ on, derivesFrom?, withAttribute?, anyAttribute? }`) or `forbid` (`{ namespaces }`), `examples?` (`{ bad?, good? }`),
`scope?` (`{ include?, exclude?, projects? }`). A draft without an id is previewed and validated as `SR4999` (never written).
