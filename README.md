# Sagaro Rules plugin for Claude Code

Your team's C# rules (and your own, from `~/.sagaro`) in Claude Code: a check after each edit and before
PRs, a prompt before a rule is silenced, and skills that turn review comments and corrections into rules. What it does
and every setting: [docs/claude-code.md](../../docs/claude-code.md).

## Install

Needs the .NET 10 runtime (the plugin runs its bundled CLI with `dotnet`).

```powershell
claude plugin marketplace add KhaiStimpson/sagaro-rules   # this repo is the marketplace (.claude-plugin/marketplace.json)
claude plugin install sagaro-rules@sagaro
```

The marketplace installs the released build from the `claude-plugin-dist` branch: the
[release workflow](../../.github/workflows/release-claude-plugin.yml) builds this folder with the CLI in `server/` and
pushes it there, on a `v*` tag or when run by hand. Claude Code offers an update when the plugin's version changes, so a
release bumps the version (`VersionPrefix`, `plugin.json` and `marketplace.json`) and tags it.
`claude plugin marketplace update sagaro` fetches the latest release.

## Develop

`server/` isn't committed, so build it first (needs the .NET 10 SDK), then load the folder for a session:

```powershell
./extensions/claude/build.ps1                        # publishes the CLI into extensions/claude/server and zips the plugin to artifacts/
claude --plugin-dir ./extensions/claude
```

The marketplace entry points at the released build, so `claude plugin marketplace add .` installs the release, not
your working copy. CI builds the same plugin (the `Claude Code plugin` job) and uploads `sagaro-rules-claude-plugin.zip`; `--plugin-dir` takes the zip too.

Check the manifests with `claude plugin validate ./extensions/claude` and `claude plugin validate .`.

## Layout

| Path | What |
|---|---|
| `.claude-plugin/plugin.json` | The manifest |
| `.mcp.json` | The MCP server: `dotnet ${CLAUDE_PLUGIN_ROOT}/server/sagaro-rules.dll mcp --workspace ${CLAUDE_PROJECT_DIR}` |
| `hooks/hooks.json` | SessionStart, PreToolUse (pre-PR, silencing) and PostToolUse (post-edit) hooks, each `sagaro-rules hook <name>` |
| `skills/` | `/sagaro-from-reviews` and `/sagaro-rule` |
| `server/` | The bundled CLI (built by `build.ps1`, not committed) |

## Switching things off

```powershell
sagaro-rules config set claude.prePr off          # or report, blockErrors, blockNew
sagaro-rules config set claude.rules sessionStart # add a rules summary at session start (off by default)
sagaro-rules config set claude.postEdit off       # don't check edited .cs files (on by default)
sagaro-rules config set claude.silencing off --repo
```

`dotnet extensions/claude/server/sagaro-rules.dll config` shows every setting if the CLI isn't installed as a tool.
