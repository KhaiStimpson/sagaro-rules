# Changelog

All notable changes to the Sagaro Rules VS Code extension. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.2.1] - 2026-12-23

No changes in the extension. The bundled server is 0.2.1.

## [0.2.0] - 2026-12-23

### Added

- The Rules view and the hover name the rule pack a rule came from.

### Changed

- The Rules view says which file switches a rule off, instead of "Runs in no project".

### Fixed

- Editing a rule no longer loses `require`, `forbid` or `enabled` when its tab is hidden and shown again, and opening the editor for something new no longer shows the previous draft.
- The Usings field is outlined like the others when the server finds a problem in it.

## [0.1.0] - 2026-12-16

First release.

### Added

- Rule editor with a live match preview and inference from a before/after example, and the discovery panel (the shared Sagaro Rules webview).
- Commands: Create Rule from Selection, Create Rule…, Edit Rule, Preview Matches, Show Suggestions, Reload Projects, Restart Server.
- *Edit in rule editor* and *Preview matches* links on `.sagaro/rules/*.yaml` files, and schema validation for them through Red Hat's YAML extension.
- The bundled `sagaro-rules serve` server: started on demand, restarted on request, shut down cleanly; unsaved C# edits and file changes are forwarded to it.
- New rule files run without reloading VS Code: the projects a new rule applies to are reloaded, and a C# language server restart is offered if the rule still doesn't show up.
- Settings: `sagaroRules.serverPath`, `sagaroRules.trace`, `sagaroRules.preview.maxResults`, `sagaroRules.reloadProjectsAfterCreate`.
