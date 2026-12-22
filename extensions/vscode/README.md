<p align="center"><img src="https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/assets/icon/sagaro-rules-128.png" alt="" width="96"></p>

# Sagaro Rules

**Does this code follow our rules?** Sagaro Rules turns your team's unwritten coding rules into real C# analyzers and code fixes, without writing analyzer code. Each finding says what to do and names the rule file behind it.

![A Sagaro rule as a squiggle, with its message and the rule file it came from](https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/docs/screenshots/vscode-new-rule-fires-without-reload.png)

## Plain answers first

A rule is a small YAML file in your repo:

```yaml
# .sagaro/rules/SR0001-use-isblank.yaml
id: SR0001
title: "Use IsBlank() instead of string.IsNullOrWhiteSpace"
message: "Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace"
match: "string.IsNullOrWhiteSpace($value:string$)"
replace: "$value$.IsBlank()"
```

That's the whole rule. It shows up as a squiggle with a fix, *Fix All* cleans up the rest, and the same rule fails the build in CI. Matching follows the types, not the text, so `String.`, aliases and `using static` all count, and a lookalike method on another type doesn't.

## What this extension adds

The analyzers, fixes and the Ctrl+. *create rule* action live in the `Sagaro.Rules` NuGet package, so they work without this extension. The extension adds the authoring UI that a lightbulb menu can't show:

- **Rule editor with a live preview.** Type a pattern and see "Matches 312 places in 48 files" before you save, with every match one click away. Or paste a *before* and *after* example and let it work out the rule. ![The rule editor: a live preview of every match with its rewrite, and the rule inferred from a before/after example](https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/docs/screenshots/vscode-rule-editor-live-preview.png)
- **Rules you didn't know you had.** Discovery spots wrappers your code bypasses (`IsBlank()` exists, but five call sites still call `string.IsNullOrWhiteSpace`) and offers the rule. Dismissed suggestions stay dismissed. ![The discovery panel with a suggestion and its evidence](https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/docs/screenshots/vscode-discovery-panel.png)
- **New rules run straight away.** VS Code doesn't notice a new rule file until the project reloads, so after a rule is created (here or with Ctrl+.) the extension reloads the projects it applies to. If the rule still isn't showing after about ten seconds, it offers to restart the C# language server. ![Created SR0002; reloading 5 projects so the new rule runs](https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/docs/screenshots/vscode-rule-created-reload.png)
- **Your own rules, outside the repo.** With the user store (`~/.sagaro`), the rule editor's *Applies to* also offers *This repo*, *This project* and *Global* (your store: only you see them, CI never does) next to the committed *Repo* and *Project*. A server that only speaks protocol 1 gets repo and project as before.
- **Every rule in one list.** *Sagaro Rules: Show Rules* lists each rule with its severity, its layer, whether it runs (or which repo rule shadows it), its projects, and a link to its file, store files included. It refreshes when a rule changes.
- **Where a squiggle's rule lives.** Hover a Sagaro diagnostic (SR0001–SR8999): the hover names the rule's layer (and its rule pack), links its file and says if a repo rule shadows it, with *Show in the Rules view*.
- **Autocomplete in rule files.** With Red Hat's YAML extension installed, `.sagaro/rules/*.yaml` files get completion and checks from the rule schema. Each rule file also gets *Edit in rule editor* and *Preview matches* links at the top. ![Completion in a rule file from the rule schema](https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/docs/screenshots/vscode-yaml-schema-completion.png)

## Commands

| Command | What it does |
| --- | --- |
| **Sagaro Rules: Create Rule from Selection** | Select C# code, then right-click. Opens the rule editor with a pattern made from the selection. |
| **Sagaro Rules: Create Rule…** | An empty rule editor. |
| **Sagaro Rules: Edit Rule** | Opens the current rule file in the editor, or asks which rule. |
| **Sagaro Rules: Preview Matches** | Lists every place a rule file matches. |
| **Sagaro Rules: Show Suggestions** | The discovery panel. |
| **Sagaro Rules: Show Rules** | Every rule with its layer (repo, project, or your store) and whether it runs. |
| **Sagaro Rules: Reload Projects** | Makes the C# extension reload every project (touches the `.csproj` files, content unchanged). |
| **Sagaro Rules: Restart Server** | Restarts the Sagaro Rules server. |

The status bar shows where things are (`Sagaro Rules: loading 12/32 projects…`, `Sagaro Rules: 3 rules`); click it for the commands.

## Settings

| Setting | Default | |
| --- | --- | --- |
| `sagaroRules.serverPath` | *(empty)* | A `sagaro-rules.dll` or executable to use instead of the bundled server. |
| `sagaroRules.trace` | `off` | `messages` or `verbose` logs the server traffic to the *Sagaro Rules* output. |
| `sagaroRules.preview.maxResults` | `200` | Most matches a preview lists (the total is always counted). |
| `sagaroRules.reloadProjectsAfterCreate` | `true` | Reload the affected projects after a rule file is created. |

The extension loads the solution named by `dotnet.defaultSolution` when it's set, else the one solution in the folder, else it asks.

## Requirements

- The **.NET 10 SDK**. The extension runs a small local server (`sagaro-rules serve`) that loads your solution with MSBuild, the way the C# extension does. It talks to VS Code over stdio: no network, no ports.
- The **C# extension** (or C# Dev Kit) for the squiggles and fixes themselves.
- The `Sagaro.Rules` NuGet package in your projects (`<PackageReference Include="Sagaro.Rules" PrivateAssets="all" />`), so the rules also run in Visual Studio and `dotnet build`.

The server starts by itself in a folder that already has `.sagaro/rules`, and otherwise on the first Sagaro Rules command. Restricted Mode (an untrusted folder) turns the extension off, because loading a solution can run code from it.

## Learn more

- [Rule format](https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/rule-format.md)
- [What each diagnostic means](https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/diagnostics/README.md)
- [Source and issues](https://github.com/KhaiStimpson/sagaro-rules)

Sagaro Rules is part of Sagaro: developer tools that read the hard stuff and tell you plainly.
