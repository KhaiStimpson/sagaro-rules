# Spike: `sagaro-rules serve` (2026-12-10)

Measured on Windows 11, .NET SDK 10.0.403 / 8.0.319, VS 2026 18.11, VS Code C# 11.10.7 + C# Dev Kit 11.12.6, Node 20.14, against copies of `samples/` and eShop. The spike code was throwaway; this page keeps what it proved.

## Answers

| Question | Answer |
|---|---|
| Transport | **JSON-RPC 2.0 over stdio, LSP `Content-Length` framing.** Server: StreamJsonRpc `HeaderDelimitedMessageHandler` + Newtonsoft `JsonMessageFormatter` (camelCase). Clients: `vscode-jsonrpc/node`, and StreamJsonRpc 2.26.66 on net48 (the binary VS ships). Requests, notifications both ways, `$/cancelRequest`, shutdown/exit all work. No localhost HTTP: no port, no firewall prompt, lifetime tied to the IDE. |
| MSBuildWorkspace in net10.0 | Works. Contoso: load 1.25 s, first preview 0.96 s, warm 2–20 ms. eShop (32 projects, 660 docs): load 12.5–13.4 s (22.5 s first ever), first preview 2.7–3.0 s, warm 12 ms. MSBuildLocator still required (`RegisterDefaults()` in `Main` before MSBuild types JIT). The engine (netstandard2.0, Roslyn 4.8) runs unchanged on Roslyn 5.12. |
| Incremental updates | One immutable `Solution` snapshot, swapped per change (`WithDocumentText`, `AddDocument`, `RemoveDocuments`; project files → background reload). Query after editing a widely used eShop file: ~130 ms, then ~10 ms. Unsaved buffer via `didChange` then preview: 45–66 ms. |
| VS Code: new rule file not picked up | **Touch each affected `.csproj` timestamp** (`fs.utimes`, content unchanged): new rule fired 1.1 s later; without it, never (30 s). Touching `Directory.Build.props` does nothing (not watched). No documented "reload project" command exists in either C# extension. Fallback after ~10 s: offer `dotnet.restartServer`. |
| VS 2026 | Ships StreamJsonRpc 2.26.66 (redirects 2.0–2.26) and WebView2 1.0.3967.48 (Core/Wpf/loader) in PrivateAssemblies; a net48 client using those exact binaries passed the full protocol test. The VSIX references them with `ExcludeAssets="runtime"`. WebView2 user-data folder must be `%LOCALAPPDATA%\SagaroRules\WebView2`. CPS has glob watching, so project-layer rules are probably picked up; repo-layer rules (outside the project dir) might not be — verify in the GUI; touching the csproj is harmless either way. *(Since verified: with the touch, a new repo-layer rule shows in VS 2026 within seconds.)* |
| Launching | **Bundle the framework-dependent server in each extension** (`dotnet server/sagaro-rules.dll serve`, ~30 MB; trim satellite languages). Resolution: `sagaro-rules.serverPath` setting → bundled → `sagaro-rules` on PATH. Also publish the same project as the `sagaro-rules` dotnet tool for CLI/CI. |

## Implementation notes

- Protect stdout: `Console.OpenStandardOutput()` first, then `Console.SetOut(Console.Error)`; all logging to stderr.
- `[JsonRpcMethod("x", UseSingleObjectParameterDeserialization = true)]` — one params object per call, matching `vscode-jsonrpc`'s `RequestType<P, R>`.
- Parameterless methods need `RequestType0`/`NotificationType0` on the Node side (`NotificationType<void>('exit')` silently failed to bind).
- `initialize` returns at once; loading continues in the background; requests wait for it. `workspaceLoaded` must carry `error` when the load throws, or clients hang.
- `global.json` in the workspace decides which SDK's MSBuild loads (eShop got SDK 8's MSBuild inside the net10 process — the desired behaviour).
- Microsoft.Build.Locator 1.11 needs the transitive `Microsoft.Build.Framework` / `Microsoft.NET.StringTools` referenced with `ExcludeAssets="runtime" PrivateAssets="all"` (MSBL001).
- Never restore or build automatically. Report partial loads (e.g. Razor static web assets missing before a first build) as "N projects didn't load fully — run dotnet build".
- MSBuildWorkspace also loads projects referenced with `OutputItemType="Analyzer"`; exclude them from previews.
- Preview: text pre-filter on the pattern key name → compile only projects with candidate documents → `Matcher`. After load, warm all compilations in the background (eShop: 3.3 s).
- File watching: VS Code forwards its watcher events and dirty buffers (`watchFiles:false`); VS uses the server's own `FileSystemWatcher` (`watchFiles:true`; handle buffer overflow with a full refresh; ignore bin/obj/.git).
- Memory: eShop ~700 MB working set after queries.

## Protocol v1 (as recommended; the real server's contract lives in `src/Sagaro.Rules.Cli/Serve/Protocol`)

```ts
→ initialize { workspace, clientName: "vscode"|"vs"|"cli", protocolVersion: 1, watchFiles, warmUp? }
← { protocolVersion, serverVersion, msBuildVersion, roslynVersion, capabilities }
→ shutdown ← null;  → exit (notification)
"sagaro/progress"        { stage, message, done?, total? }
"sagaro/workspaceLoaded" { workspace, projectCount, documentCount, loadMs, diagnostics, error?, projectsNotLoaded? }
"sagaro/solutionChanged" { version, paths, reason }
"sagaro/rulesChanged"    { paths }
"sagaro/didChange"             { path, text|null }
"sagaro/didChangeWatchedFiles" { changes: { path, type }[] }
→ previewMatches { pattern | rule, replace?, maxResults?, projects? } ← { totalMatches, fileCount, projectCount, truncated, solutionVersion, elapsedMs, errors, matches[] }
→ inferRule { before, after, context?: { path, position } } ← { draft, placeholders, ambiguities, errors }
→ discover { includeDismissed?, kinds? } ← { suggestions[] }
→ dismissSuggestion { id, reason? } ← null
→ createRule { draft, layer, projectPath, dryRun? } ← { id, path, content, projectsToReload }
→ listRules ← { rules[], errors }
```

## Risks

1. Load time and memory on very large solutions (MAUI/Aspire dominate eShop). Mitigate with background load, lazy compilation, `.slnf` subsets.
2. SDK coupling: a repo pinning a newer SDK than the server's runtime needs `RollForward=LatestMajor` or a newer server.
3. A repo-layer rule makes VS Code re-evaluate every project (25 in eShop); batch and tell the user.
4. The server's Roslyn differs from the IDE's; preview counts could differ slightly from squiggles (low risk).
5. The VSIX must compile against StreamJsonRpc no newer than VS ships.
