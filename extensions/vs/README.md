# Sagaro Rules for Visual Studio 2026

A thin VSIX over the `sagaro-rules serve` JSON-RPC server. It adds the **rule editor** and the **discovery panel** (the shared Gauge webview from [`extensions/webview`](../webview), hosted in WebView2), starts and stops the server with the solution, and makes Visual Studio pick up new rule files. The analyzers, code fixes and Ctrl+. "create rule" live in the `Sagaro.Rules` NuGet package and work without this extension.

| | |
|---|---|
| The rule editor with a live preview, docked beside the code | ![Rule editor tool window](../../docs/screenshots/vs-rule-editor-live-preview.png) |
| A rule created from the selection, in the Error List seconds later | ![New rule in the Error List](../../docs/screenshots/vs-new-rule-fires-without-reload.png) |
| A `require` rule's lightbulb (from the package, not the extension) | ![Lightbulb adding Authorize](../../docs/screenshots/vs-require-rule-lightbulb.png) |
| The *Extensions > Sagaro Rules* menu, and the status bar once the server is ready | ![Menu](../../docs/screenshots/vs-menu.png) ![Status bar](../../docs/screenshots/vs-status-bar-server-ready.png) |

## What it does

| Where | What |
| --- | --- |
| **Extensions > Sagaro Rules** | Create Rule from Selection…, Create Rule…, Show Suggestions, Show Rules, Add YAML Schema Line to Rule Files, Restart Server, Reload Projects, Show Server Output |
| **Editor context menu > Sagaro Rules** | Create Rule from Selection… |
| **Error List context menu** | *Show Sagaro Rule* (only on a Sagaro rule's diagnostic, SR0001–SR4999): the Rules view, focused on that rule, with its layer, file and what shadows it. The id comes from the Code column, or from the end of a store rule's message (`(SR4001, user store: …)`). |
| **Tool window** | Served entirely from WebView2's `WebResourceRequested` on `https://sagaro-rules.local/` (the generated page, `webview.js`, `webview.css`; 404 otherwise). One window, three views: *Sagaro Rules: New rule* (or *Sagaro Rules: Edit SR0004*), *Sagaro Rules: Rules* and *Sagaro Rules: Rule suggestions* (caption follows the view). Docked with Solution Explorer by default. |
| **Status bar** | `Sagaro Rules: starting the server…` → `Loading projects (3/12)` → `ready (12 projects)`, or why it failed |
| **Output > Sagaro Rules** | The server's stderr (its log), plus the extension's own notes (launch command line, touched projects) |
| **Info bar** | When the server stops unexpectedly or can't start: the reason, with **Restart** and **Show Output** |
| **Tools > Options > Sagaro Rules** | *Start the server* (default: when the solution uses a `.sagaro` folder; or Always / On demand) and *Server path* (use another `sagaro-rules.dll` or executable) |

### Server lifecycle

- **Start**: when a solution has fully loaded (the `SolutionExistsAndFullyLoaded` UI context the package auto-loads on; checked at package load and followed afterwards), if *Start the server* allows it. Output > Sagaro Rules logs each decision ("Solution loaded: …; start the server: … → Start/SkippedByPolicy/AlreadyRunning"). The policy: by default only when a `.sagaro` folder exists at or above the solution folder (up to the repo root) or up to three levels below it. Loading a solution costs memory like a build (eShop ≈ 700 MB), so other solutions start the server only when a command or the tool window needs it.
- **Launch**: `dotnet <extension>\server\sagaro-rules.dll serve` (or *Server path*, or `sagaro-rules` on PATH), in the solution folder so its `global.json` picks the SDK; stdio redirected, LSP `Content-Length` framing (StreamJsonRpc `HeaderDelimitedMessageHandler`, Newtonsoft camelCase). The process joins a kill-on-close job object, so it never outlives Visual Studio.
- **initialize** `{ workspace: <.sln/.slnx path, or the folder in Open Folder mode>, clientName: "vs", protocolVersion: 2, watchFiles: true }`. With `watchFiles: true` the server watches the disk itself. The answer's `capabilities.storeLayers`/`layers` go to the webview (`InitialState.capabilities`, then `host/capabilities` on every (re)start), so the rule editor offers the user store's layers; a server that answers protocol 1 gets repo and project only (logged in Output > Sagaro Rules).
- **Stop**: `shutdown` + `exit` when the solution closes (then kill after 3 s); killed when VS exits.
- **Crash**: status `failed`, info bar with Restart; the webview's status strip offers Retry (`restartServer`).

### New rules in VS

After `createRule` succeeds (not a dry run), the extension touches each `.csproj` in `projectsToReload` (timestamp only, batched over 300 ms, each project once) so the project system re-evaluates the `.sagaro/rules/**` glob. Verified in VS 2026: a new repo-layer rule shows in the Error List within seconds of the touch ([screenshot](../../docs/screenshots/vs-new-rule-fires-without-reload.png)). **Reload Projects** touches every project in the solution and restarts the server.

### Create Rule from Selection

Takes the active editor's selection and its zero-based range. If the server lists `generalizeSelection` in `capabilities.methods`, the extension asks it for a typed draft (as the Ctrl+. refactoring makes) and waits up to 5 s (it waits for the solution to load; on timeout the editor opens without a draft). It then opens the rule editor with `{ view: "ruleEditor", mode: "create", draft, example: { before: <selection, common indentation removed>, context: { path, position: <selection start> } } }`: the selection lands in the "From an example" Before box and `context` goes with `inferRule`. Without `generalizeSelection` the draft is `{ examples: { bad: <selection> } }`.

### Projects

`InitialState.projects` comes from the server's `listProjects` (fetched after each successful `sagaro/workspaceLoaded`, when the server supports it); before that, from the solution's loaded projects (assembly name, project file).
## YAML schema for `.sagaro/rules/*.yaml` in VS 2026

**Verified** (by reading the installed VS 2026 18.11 binaries, not in the GUI):

- VS 2026's YAML editor (*Web Tools > Languages*, `VsCodeYamlLanguageClient`) runs **Red Hat's yaml-language-server** (`LanguageServers\yamlServerMain.js`) under Node with **fixed settings**: `yaml.schemaStore.enable: true`, `validate`, `hover`, `completion`, formatting. It sends no `yaml.schemas` and offers no extension point (no pkgdef catalog, no settings file, no custom schema provider) to add one. VS's JSON schema catalog (`[$RootKey$\JSONSchema\...]`, `schemastore.zip`) belongs to the JSON editor only and doesn't reach YAML.
- The bundled server implements the **modeline** `# yaml-language-server: $schema=<url or path>` (`getSchemaFromModeline`); a relative path resolves against the YAML file's folder, an absolute one is used as is, `http(s)` is fetched.

So the mechanism an extension can rely on is the modeline in the file. **Extensions > Sagaro Rules > Add YAML Schema Line to Rule Files** inserts

```yaml
# yaml-language-server: $schema=https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/schema/sagaro-rule.schema.json
```

at the top of every `.sagaro/rules/*.yaml` under the repo that lacks a modeline (the schema's own `$id`; works in VS Code with the Red Hat YAML extension too). The schema is also bundled in the VSIX (`schema/`) for reference.

**Verified in the GUI (2026-12-10)**: with the modeline pointing at the schema, VS 2026 underlines an invalid value (`severity: loud`) and offers the schema's keys with their descriptions on Ctrl+Space ([validation](../../docs/screenshots/vs-yaml-schema-validation.png), [completion](../../docs/screenshots/vs-yaml-schema-completion.png); checked with a modeline to the repo's local `schema/` file). Every rule file Sagaro Rules writes now starts with the modeline (`RuleFileWriter.SchemaModeline`), and the samples carry it.

**Still open**: the modeline's GitHub URL only resolves once the repo (or the schema) is published; until then a rule file outside this repo gets no schema in VS. Registering the schema in [SchemaStore](https://www.schemastore.org) with `fileMatch: ["**/.sagaro/rules/*.yaml"]` would make the modeline unnecessary (VS 2026 has schemaStore on; VS Code too). The rule editor tool window validates rules either way.

## Layout

```
extensions/vs/
  Sagaro.Rules.VisualStudio.sln
  Directory.Build.props / Directory.Packages.props   net48 settings and VS package versions (the repo root ones don't apply here)
  .editorconfig                                      test relaxations (root .editorconfig still applies)
  src/Sagaro.Rules.VisualStudio/                     the VSIX: package, commands (.vsct), tool window (WebView2), VS glue, Bundling.targets
  src/Sagaro.Rules.VisualStudio.Host/                VS-independent: server locator/launcher/session, JSON-RPC connection, bridge router,
                                                     page HTML + CSP, theme mapping, InitialState, csproj touch batching, ranges/paths, schema modeline
  tests/Sagaro.Rules.VisualStudio.Tests/             xunit.v3 on net48, with an in-memory fake server
```

What's in the VSIX: the two extension assemblies, `webview/webview.{js,css}`, `server/**` (when available), `schema/sagaro-rule.schema.json`, `Resources/` (icon, preview, license). StreamJsonRpc 2.26.66, WebView2 1.0.3967.48, Newtonsoft.Json and the VS SDK are referenced with `ExcludeAssets="runtime"` (or `SuppressFromVsix`): VS 2026 ships them.

## Build

Needs Visual Studio 2026 (or Build Tools) with the *Visual Studio extension development* workload's MSBuild, Node 20.14+, and the .NET 10 SDK (only to publish the server).

```powershell
& "C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" `
  extensions/vs/Sagaro.Rules.VisualStudio.sln /restore /p:Configuration=Release
# → extensions/vs/src/Sagaro.Rules.VisualStudio/bin/Release/net48/Sagaro.Rules.VisualStudio.vsix
```

The build:

1. runs `npm ci` (first time) and `npm run build` in `extensions/webview` when its sources changed (`/p:SkipWebviewBuild=true` to use an existing `dist/`);
2. publishes the server with `dotnet publish src/Sagaro.Rules.Cli -c Release -p:PublishProfile=server` (→ `artifacts/server/`, see [docs/cli.md](../../docs/cli.md)) if that folder has no `sagaro-rules.dll` (`/p:SagaroServerDir=<folder>` to bundle another build, `/p:RequireBundledServer=true` to fail without one);
3. packs everything into the VSIX.

Release builds: add `/p:RequireBundledServer=true` so a VSIX without `server/sagaro-rules.dll` fails the build.

Tests: `dotnet test --project extensions/vs/tests/Sagaro.Rules.VisualStudio.Tests` (after the msbuild build, add `--no-build -c Release`), or run `tests/.../bin/Release/net48/Sagaro.Rules.VisualStudio.Tests.exe`. `RealServerIntegrationTests` (trait `Category=Integration`) launches the published `artifacts/server` through the extension's own locator, launcher and session against `samples/Contoso.Orders/Contoso.Orders.csproj` (initialize → listRules → previewMatches → shutdown/exit); it is skipped when the server hasn't been published.

Note: .NET Framework's `Process.Start` writes a UTF-8 BOM to a child's stdin when the host's console code page is UTF-8 (65001), which breaks the server's `Content-Length` framing. The launcher switches `Console.InputEncoding` to BOM-less UTF-8 first (VS itself has no console, so it isn't affected unless Windows' "UTF-8 for worldwide language support" is on; the server ignoring a leading BOM would make this airtight).

## Install

```powershell
& "C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\VSIXInstaller.exe" `
  extensions\vs\src\Sagaro.Rules.VisualStudio\bin\Release\net48\Sagaro.Rules.VisualStudio.vsix
```

Close Visual Studio first (or let the installer wait for it). Uninstall from *Extensions > Manage Extensions*, or `VSIXInstaller.exe /uninstall:SagaroRules.VisualStudio.e62c2239-0647-4ac3-a5d3-b00fad32a693`.

## Debug

Open `extensions/vs/Sagaro.Rules.VisualStudio.sln` in VS 2026, set *Sagaro.Rules.VisualStudio* as the startup project and press F5: it builds with `DeployExtension` and starts `devenv.exe /rootsuffix Exp` (the experimental instance). Reset the instance with `C:\Program Files\Microsoft Visual Studio\18\Community\VSSDK\ResetExperimental.cmd`. Debug builds enable WebView2 DevTools (right-click > Inspect in the tool window). WebView2 keeps its profile in `%LOCALAPPDATA%\Sagaro\Rules\WebView2`. Versions before that used `%LOCALAPPDATA%\SagaroRules\WebView2`; after upgrading you can delete `%LOCALAPPDATA%\SagaroRules` (it held only WebView2's cache).

## Publisher

`Publisher="Sagaro"` in `source.extension.vsixmanifest` is a placeholder: the Marketplace publisher account is undecided.
