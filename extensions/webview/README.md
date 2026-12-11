# Sagaro Rules webview

The UI shared by both IDE extensions: the **rule editor** (with live preview and inference from a before/after example), the **rules list** (every rule with its layer and whether it runs), the **discovery panel**, and a **server status strip**. The VS Code extension hosts it in a webview panel; the VS 2026 extension hosts it in WebView2 inside a tool window. Either way the UI talks only to its host, and the host talks to the `sagaro-rules serve` JSON-RPC process (protocol v2, see [`docs/protocol.md`](../../docs/protocol.md)).

Built with Preact and esbuild, styled with [Gauge](https://github.com/KhaiStimpson/gauge-design-kit) (vendored in `src/styles/gauge/` at the commit in `GAUGE_COMMIT`; see [Gauge check](#gauge-check)).

```sh
npm install
npm run lint && npm run typecheck && npm test && npm run build
npm run a11y          # real-Chromium axe (with contrast) at 1280px and 320px, both themes, forced colours; writes nothing
npm run gauge-check   # the Gauge check (runs a11y too; add -- --no-a11y to skip it)
npm run screenshots   # same checks as a11y, and refreshes the PNGs in dev/screenshots/
```

`npm run build` writes what the extensions ship: `dist/webview.js` (one IIFE, ~50 KB) and `dist/webview.css` (+ source maps). It also builds the dev harness into `dev/dist/` (never shipped).

## Hosting it

### HTML

The host generates the page. No inline script or style is needed; the only script is the bundle.

```html
<!doctype html>
<html lang="en" data-theme="dark">          <!-- "dark" | "light": set it here so the first paint is right -->
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <meta http-equiv="Content-Security-Policy" content="default-src 'none';
    style-src {cspSource}; script-src 'nonce-{nonce}'; img-src {cspSource} data:; font-src {cspSource};">
  <link rel="stylesheet" href="{uri of dist/webview.css}">
</head>
<body class="g-root">
  <div id="app"></div>
  <script nonce="{nonce}" src="{uri of dist/webview.js}"></script>
</body>
</html>
```

- **CSP**: `script-src 'nonce-…'` (or the webview's own source) and `style-src` limited to the extension's files. No `'unsafe-inline'`, no `'unsafe-eval'`, no network access: the UI never fetches anything. (The one dynamic style, a progress value, is set through the CSSOM, which CSP allows.)
- VS Code: `{cspSource}` is `webview.cspSource`; turn on `enableScripts` and set `localResourceRoots` to the `dist/` folder. VS Code injects default styles into every webview (`<style id="_defaultStyles">`: body padding, editor fonts, `code` colours); the bundle removes them at boot, because Gauge styles the whole page.
- WebView2: serve the page and `dist/` under one origin (the VS extension answers `WebResourceRequested` for `https://sagaro-rules.local/`; `SetVirtualHostNameToFolderMapping` also works) and use that origin in the CSP. Set `DefaultBackgroundColor` to Gauge `bg-0` (`#181818` dark, `#FFFFFF` light) so nothing flashes before the page paints. The user-data folder is `%LOCALAPPDATA%\Sagaro\Rules\WebView2` (Sagaro app data lives under `%LOCALAPPDATA%\Sagaro\<Product>`).

### Theme

The UI uses Gauge's dark or light theme, never a restyle of it. The host chooses which one:

| Host | How |
| --- | --- |
| VS Code | Put `data-theme` on `<html>` from `window.activeColorTheme.kind`. The UI also follows VS Code's `vscode-light` / `vscode-dark` / `vscode-high-contrast[-light]` body class live, so theme switches need nothing else. High contrast maps to the nearest Gauge theme. |
| Visual Studio | Put `data-theme` on `<html>`, return `theme` in `getInitialState`, and send `host/themeChanged` when the VS theme changes (`VSColorTheme.ThemeChanged`; dark if the tool-window background is dark). |

**Reduced motion** follows the OS (`prefers-reduced-motion`; WebView2 reports the Windows animation setting the same way). VS Code also has its own `workbench.reduceMotion`: when it is `on`, the host puts `data-reduced-motion="on"` on `<html>` and sends `host/reducedMotionChanged { reducedMotion }` when it changes, and the page drops its slides, fades and reveals. `auto` is the OS setting. Visual Studio has no such setting.

### Sagaro standard: host-owned parts

The webview lives in an IDE tab or tool window, so the parts of the Sagaro app standard (the shared UI rules for every Sagaro product; §1 "IDE-drawn surfaces", §3 "Window and shell", §10 "IDE-hosted UIs") that describe a window belong to the IDE, and the webview doesn't build them:

- **Window:** title bar, window size and minimum size, nav rail, docked inspector and its splitter, `InspectorWidth`. The editor's "From an example" aside is a side panel inside the page (fixed grid, stacks below 760px), not the standard's resizable inspector. The page still fits at 320px.
- **Settings, About, theme (§5, §6):** theme and reduced motion follow the IDE; settings live in VS Code settings and the VS Options page (*Sagaro Rules: Open Settings* in VS Code's palette, *Extensions > Sagaro Rules > Open Settings* in VS); About is the IDE's extension page. There is no Settings or About view, no theme control and no `settings.json`.
- **Keyboard (§4, §10):** the host's command palette and keybindings. Ctrl+K (a chord prefix in both IDEs), G-chords, Alt+←/→, F6 and Ctrl+, are not bound in the webview; only J/K moves through the Rules and Suggestions lists (see [Keyboard](#keyboard)).
- **High contrast:** VS Code's high-contrast themes map to the nearest Gauge theme; inside a webview they don't trigger `forced-colors`, only Windows contrast themes do. Host-drawn UI (status bar, QuickPicks, Error List, lightbulb, InfoBar, Options) keeps the host's own theme.

### Boot sequence

1. The bundle finds its host: `acquireVsCodeApi()` (VS Code) or `window.chrome.webview` (WebView2). Neither: it shows "No host found".
2. It sends the request `getInitialState` and waits. Answer it even while the server is still starting.
3. It renders, subscribes, then sends the notification `ready`. **Send notifications only after `ready`**; anything earlier should be folded into the `InitialState.server` snapshot instead.

## The bridge

All messages are plain JSON objects. Types: [`src/bridge/messages.ts`](src/bridge/messages.ts) (bridge) and [`src/protocol/`](src/protocol) (server DTOs).

### UI → host

| Message | Meaning | Host does |
| --- | --- | --- |
| `{ type: "request", id, method, params }` | A request. `id` is a number unique per page. | Server methods: forward as a JSON-RPC request with the same `method`/`params`, reply with its result or error. Host methods: answer itself. Always reply. |
| `{ type: "cancel", id }` | The UI no longer needs request `id` (a newer preview replaced it). | Send `$/cancelRequest { id: <the JSON-RPC id you used> }` to the server. A late reply is harmless; the UI drops it. |
| `{ type: "notification", method, params }` | Fire and forget. | See below. |

Requests forwarded to the server unchanged (protocol v1): `previewMatches`, `inferRule`, `discover`, `dismissSuggestion`, `createRule`, `listRules`. The UI never sends `initialize`, `shutdown` or `exit`; those are the host's.

Requests the host answers itself:

| Method | Params | Result |
| --- | --- | --- |
| `getInitialState` | `null` | `InitialState`: `{ view, theme?, workspaceRoot?, projects?, server?, capabilities?, persisted? }` |
| `restartServer` | `null` | `null` once the restart has begun. Used by Retry / Reload workspace. Then report progress as usual (`host/serverStatus`, `sagaro/progress`, `sagaro/workspaceLoaded`). |

UI notifications:

| Method | Params | Host does |
| --- | --- | --- |
| `ready` | `null` | Start forwarding notifications. |
| `openLocation` | `{ path, range? }` (zero-based LSP range) | Open the file in the editor and select the range. Also used for a newly created rule file (no range). |
| `showInfo` | `{ message, kind?: "info" \| "warning" \| "error" }` | Show a native notification. (Not used by the current views; reserved.) |
| `setState` | `{ state }` | WebView2 only: keep `state` and return it as `InitialState.persisted` next time the tool window loads. VS Code needs nothing: the UI uses VS Code's own `getState`/`setState`. |

### Host → UI

| Message | Meaning |
| --- | --- |
| `{ type: "response", id, result }` | Success for request `id`. |
| `{ type: "response", id, error: { code, message, data? } }` | Failure. Pass the server's JSON-RPC error through. `message` is shown to the user, so keep it plain. For `createRule`, `data.errors: ProtocolError[]` with `field` set puts the messages on the matching form fields. |
| `{ type: "notification", method, params }` | Server notifications, forwarded unchanged: `sagaro/progress`, `sagaro/workspaceLoaded`, `sagaro/solutionChanged`, `sagaro/rulesChanged`. Host notifications: `host/serverStatus { status, message? }`, `host/themeChanged { theme }`, `host/navigate <ViewState>`, `host/capabilities { storeLayers, layers }`. |

`ServerStatus` is `starting` (process launched) → `loading` (initialized, workspace loading) → `ready` (workspace loaded) / `failed` (process died, or `workspaceLoaded.error`) / `stopped`. The UI also derives `loading`/`ready`/`failed` from `sagaro/progress` and `sagaro/workspaceLoaded` itself, so the host must send `host/serverStatus` only for process-level changes (starting, crashed, stopped).

### Views

The host picks the view with `InitialState.view` (and can switch with `host/navigate`):

```ts
{ view: "ruleEditor", mode: "create" | "edit", draft?: RuleDraft, layer?: RuleLayer,
  projectPath?: string | null, rulePath?: string,
  example?: { before?: string, after?: string, context?: { path, position } } }
{ view: "discovery" }
{ view: "rules", focus?: "SR4001" }
```

- *Rules*: every rule `listRules` returns, with its id, title, severity (as a word), a layer badge (*Repo*, *Project*, *Store: global*, *Store: this repo*, *Store: this project*), whether it runs (or what overrides or shadows it, as a link), its projects, and its file (opened with `openLocation`, so store files outside the workspace open too). It lists again on `sagaro/rulesChanged`. `focus` highlights one rule (from a diagnostic). **New rule…** and **Edit** open the editor in the same page (Edit reads the file with `readRule`).

- *Create rule from selection*: `{ view: "ruleEditor", mode: "create", draft: <from generalizeSelection, if the server has it>, example: { before: <the selected code>, context: { path, position } } }`. `example` prefills "From an example" (focus lands on After) and `context` goes with `inferRule` while Before is unchanged, so placeholders get real names and types.
- *Edit rule*: `mode: "edit"`, `draft` = the parsed rule file (id becomes read-only), `rulePath` = its file.
- Discovery's **Create rule…** opens the editor inside the same page (with a way back); no host round trip.

### Layers (protocol v2)

Hosts send `protocolVersion: 2` in `initialize` and pass what the server offers as `InitialState.capabilities` (and `host/capabilities` each time a server initializes): `{ storeLayers: capabilities.storeLayers, layers: capabilities.layers }`, or `{ storeLayers: false, layers: ["repo", "project"] }` when the server answers protocol 1. Without it the editor's *Applies to* is the old *Whole repo / One project* switch; with the store it lists every layer with a one-line hint (Repo, Project, This repo, This project, Global) and shows the project picker for *Project* and *This project*. `createRule` gets the chosen `layer` (and `projectPath` for `project` and `userProject`); `projectsToReload` works as before.

### After `createRule`

The UI shows "Created SR0004 in SR0004-….yaml" and keeps the form open as an edit of that rule. The **host** must make the IDE pick the new rule up: in VS Code, touch each `projectsToReload` `.csproj` (`fs.utimes`, content unchanged), as the spike found; in VS, touching is harmless and may be needed for repo-layer rules.

## Protocol shapes this UI assumes

The spike fixes method names and top-level fields; the nested shapes below are this UI's proposal (all camelCase, in [`src/protocol/types.ts`](src/protocol/types.ts)). The server DTOs should match them, or this file changes with them.

- `PreviewMatch { path, project, range, text, lineText, replacement? }`: `lineText` is the whole first line of the match; `replacement` is the matched code after the replacement (only when `replace` was sent).
- `ProtocolError { message, field?, span?: { start, length } }` for `previewMatches.errors`, `inferRule.errors` and `createRule` error data. `span` indexes into the text the client sent.
- `InferredPlaceholder { name, type?, text, before: TextSpan[], after: TextSpan[] }`; `Ambiguity { message, options: { label, draft, placeholders }[] }`; the result's own `draft` is the first option's.
- `Suggestion { id, kind: "unusedWrapper" | "inconsistency" | "layerLeak" | "knownFootgun", title, explanation, count, evidence: (Location & { text? })[], draft, dismissed? }`.
- `RuleDraft` mirrors the YAML (rule format v1), including `require` and `forbid`, which the editor passes through untouched.
- `WorkspaceLoadedParams.projectsNotLoaded` is a list of project names; `diagnostics` items are `{ kind, message, path? }`.
- `previewMatches` is sent as `{ pattern, replace?, maxResults: 200, projects? }` (`projects` = assembly names when the rule is for one project).
- **Saving an existing rule** also uses `createRule` (protocol v1 has no update): the draft carries the existing `id`, and the server should overwrite that rule's file rather than allocate a new id.

## Keyboard

| Keys | Where | Does |
| --- | --- | --- |
| **J / K** | Rules list, Suggestions list | Next / previous record: focus moves to the rule's file link, or the suggestion's first evidence link (its *Create rule…* button when it has none). From outside the list, J goes to the first record and K to the last; no wrap. Ignored in text fields and the filter, with Ctrl / Alt / Meta, and while a dismissal is open. |
| **Esc** | Dismiss form, *Show projects* menu | Closes it and returns focus. |

Everything else is the host's: its command palette and keybindings (see [Sagaro standard: host-owned parts](#sagaro-standard-host-owned-parts)). Neither VS Code nor Visual Studio binds bare letters while a webview has focus, so J / K don't collide with them.

## Development

`dev/index.html` runs the real UI against `src/dev/mockHost.ts`, which speaks the bridge with fixtures modelled on `samples/` (IsBlank / DateTime.Now / HttpClient). Build, then open the file directly in a browser (no server needed):

```
dev/index.html?view=create|edit|discovery|rules&focus=SR4003&store=off&theme=dark|light&server=ready|partial|loading|starting|failed
               &latency=150&slow=discover&fail=discover,previewMatches&empty=1
```

Tests are Vitest + Testing Library + axe-core (jsdom; contrast is checked by `npm run a11y` in Chromium). Screenshots go to `dev/screenshots/`.

## Gauge check

`npm run gauge-check` (CI: the `webview` job) enforces the Sagaro app standard §12 and fails with a list of problems:

1. **Drift.** `src/styles/gauge/` holds the kit's `theme.css` and `components.css` (each with a two-line header naming the commit), `tokens.json` and `check-contrast.py` (byte for byte), `GAUGE_COMMIT` and `gauge.sha256`. The kit repo is private and this one is public, so CI checks the vendored files against the committed hash manifest. With `GAUGE_KIT_DIR=<kit clone>` set, it also checks the manifest against the kit at `GAUGE_COMMIT`. Git stores the folder byte for byte (`.gitattributes`: `-text`).
2. **Contrast.** `python src/styles/gauge/check-contrast.py`.
3. **Literal colours.** No hex, `rgb()`/`hsl()` or named colour in `src/**` (outside `styles/gauge/`), the VS Code page (`html.ts`) or the VS page (`WebviewPage.cs`). CSS system colours are allowed only inside `@media (forced-colors: active)`. `ThemeMapper.cs`'s `bg-0` values must equal `tokens.json`.
4. **Unknown tokens.** Every `--gauge-*` / `--g-*` the app uses must be defined (or consumed, like `--g-value`) by the vendored kit.
5. **Web surfaces.** `npm run a11y`. Under forced colours axe runs without its contrast rule, because axe reads authored colours, not the system palette.
6. **Old names.** No `Lumen`, `Dump Debugger`, `SQL Plan Visualizer`, `SqlPlanViz`, `SqlLense`, `Swamee` or `Kelpie` in the webview, the extensions, the Marketplace pages, the CLI sources or `sagaro-rules --help` (lower-case "kelpie", the dog in the icon, is fine). `--no-cli` skips the `--help` run.

### Check an adaptation (Gauge DESIGN.md), 2026-12-12, Gauge 6189364

Walked against the dev harness and the VS Code Extension Development Host after the Sagaro standard changes (screenshots in [`docs/screenshots/sagaro-ui/`](../../docs/screenshots/sagaro-ui/)).

| # | Check | Result |
| --- | --- | --- |
| 1 | Contrast script passes | Pass: `check-contrast.py`, 1628 pairings AA in both themes; axe contrast clean on every view in both themes. |
| 2 | Selection shown by label, fill and edge in both themes | Pass: the rule opened from a diagnostic has `aria-current`, the `sel` fill, `sel-fg` text and the 2px `sel-edge` (`rules-selected-*`). |
| 3 | Focus and selection can be told apart | Pass: the 2px accent ring with its offset surrounds the row; the selection is the fill and the leading edge. |
| 4 | Palette and menus return focus on Escape | Pass: no in-page palette (the host's); the *Show projects* popover and the dismiss form close on Esc and return focus (Vitest). |
| 5 | Severity reads without colour; nothing neutral is coloured | Pass: every severity is a word; "Workspace loaded", "Server ready", "Runs in…" are plain text; the CLI prints `runs` / `PASS` uncoloured. |
| 6 | Fits at 320px | Pass: `npm run a11y` overflow check on every narrow view (`*-320-*`). |
| 7 | Motion uses role tokens, nothing overshoots, reduced motion removes movement | Pass: navigate / layout / reveal / progress from kit tokens; `prefers-reduced-motion` and VS Code's `workbench.reduceMotion: on` remove the slides. |
| 8 | Works under `forced-colors: active` | Pass: axe (minus its contrast rule) on every view with forced colours; the selected rule maps to Highlight / HighlightText (`rules-selected-forced-colors-dark`). |

**Updating Gauge:** clone the kit, then

```sh
npm run gauge-update -- --kit ../../../gauge-design-kit --commit <sha>
npm run gauge-check
```

`gauge-update` copies the four files, writes the headers, `GAUGE_COMMIT` and `gauge.sha256`. Whoever runs it vouches for the manifest. Never edit the vendored files by hand.
