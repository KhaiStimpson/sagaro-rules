# Sagaro Rules in Claude Code

**The Claude Code plugin brings your team's rules, and your own, into every session.** The engine checks Claude's
edits as it makes them and a PR's changes before it is opened, instead of putting the rules in the prompt. It asks you before silencing a rule, and can turn review
comments and your corrections into rules. Everything runs locally through the bundled `sagaro-rules` CLI (no LLM in the
rules engine), and every feature can be switched off ([settings](store.md#settings)).

The plugin is in [`extensions/claude`](../extensions/claude); this repo is also its marketplace
(`.claude-plugin/marketplace.json`). Install it with `claude plugin marketplace add KhaiStimpson/sagaro-rules` and
`claude plugin install sagaro-rules@sagaro`; the release workflow publishes the built plugin to the `claude-plugin-dist`
branch. Build and development steps: [extensions/claude/README.md](../extensions/claude/README.md).

## What's in the plugin

| Part | What it does | Setting (default) |
|---|---|---|
| MCP server `sagaro-rules` | `dotnet server/sagaro-rules.dll mcp`: the tools below, over the same handlers the IDE server uses, with the solution kept loaded | `claude.mcp` (`on`) |
| SessionStart hook | Optionally adds a compact summary of the active rules (every layer; the same text as `export --format claude-md`) to the session | `claude.rules` (`mcpOnly`: no summary, Claude calls `list_rules`/`explain_rule` when it needs a rule; `sessionStart`; `off`) |
| Pre-PR hook | Before `gh pr create` (in Claude's Bash or PowerShell tool) or an MCP PR-creation tool: checks the changes since the base branch and reports them, or blocks | `claude.prePr` (`report`; `blockErrors`, `blockNew`, `off`) |
| Silencing hook | Before an Edit/Write that adds `#pragma warning disable SR…`, `[SuppressMessage]` for an SR id, SR ids in `NoWarn`, `dotnet_diagnostic.SR….severity = none/silent`, or grows a baseline: asks you (a permission prompt) | `claude.silencing` (`ask`; `off`) |
| Post-edit hook | After an edit to a `.cs` file: checks it through the running MCP server and tells Claude what it found | `claude.postEdit` (`on`) |
| `/sagaro-from-reviews` | PR review comments (via `gh`, or pasted) → grouped → rules, checked by the engine, into your store | `claude.fromReviews` (`on`) |
| `/sagaro-rule` | A correction you give in the session → a rule; only when you invoke it | `claude.ruleFromCorrection` (`on`) |

Rules Claude creates go to your store (`claude.newRuleLayer`, the user repo layer by default) and Claude offers to
promote them into the repo (`claude.offerPromote`).

## Skills

**`/sagaro-from-reviews [PR | PR URL | owner/repo#N | last N | paste]`** (also `/sagaro-rules:sagaro-from-reviews`)

1. Calls `settings` and stops when `claude.fromReviews` is `off`.
2. Gets the comments: with `gh api repos/<o>/<r>/pulls/<n>/comments --paginate` (one PR, or the last N merged), or
   the text you paste.
3. `mine_reviews` clusters repeated suggestion blocks into ready drafts, using the PR bot's mining. It lists the other
   comments with their code and parses `/rule` commands. Claude groups the comments that ask for the same change.
4. Drafts one rule per group: a replace rule (from `infer_rule`), a ban, or a `require` or `forbid` rule. Each has a
   message and `bad`/`good` examples.
5. Runs `preview_matches` and `run_examples` on each draft, shows the YAML and match counts, and asks which to create.
6. `create_rule` writes them to the store (`claude.newRuleLayer`), then Claude offers `promote` (`claude.offerPromote`).

**`/sagaro-rule [correction]`** runs only when you type it (`disable-model-invocation: true`). Claude never offers to
turn a correction into a rule on its own: the session summary and the MCP instructions tell it not to.

1. Calls `settings` and stops when `claude.ruleFromCorrection` is `off`.
2. Takes the correction (the argument, or your last correction in the session) and the code before and after it.
   Checks `list_rules` for an existing rule.
3. Drafts the rule (`infer_rule`, a ban, `require` or `forbid`), runs `preview_matches` and `run_examples`, and asks.
4. `create_rule` writes it to the store, then Claude offers to promote it.

## MCP tools

Tool names in Claude Code are `mcp__plugin_sagaro-rules_sagaro-rules__<tool>`.

| Tool | Arguments | Same as |
|---|---|---|
| `check` | `files?`, `changedSince?`, `wholeFiles?` | `sagaro-rules check` |
| `list_rules` | | `sagaro-rules list --format json` (with layers, and the [rule pack](packs.md) a rule came in) |
| `explain_rule` | `id` | the rule's file(s), layer, status, and how to promote it |
| `preview_matches` | `rule` (a draft) or `pattern` + `replace`; `projectPath?`, `maxResults?` | serve's `previewMatches` |
| `infer_rule` | `before`, `after`; `path?`, `line?`, `character?` | serve's `inferRule` |
| `validate_rule` | `rule` | serve's `validateRule` |
| `run_examples` | `rule`, `projectPath?` | serve's `runExamples` |
| `create_rule` | `rule`, `layer?` (default `claude.newRuleLayer`), `projectPath?`, `dryRun?` | serve's `createRule`, gated |
| `discover` | `kinds?` | serve's `discover` |
| `fix_all` | `rule?`, `dryRun?` (default true) | `sagaro-rules fix-all` |
| `promote` | `id`, `layer?`, `pr?` | `sagaro-rules promote` |
| `settings` | | the effective settings for this repo (the skills check them first) |
| `mine_reviews` | `file` / `json` (GitHub review comments) or `text` (pasted); `repo?` | `sagaro-rules pr-scan` mining, plus the other comments and `/rule` commands |

**`create_rule` only writes a rule the engine has checked**: the same draft (match, replace, require/forbid, scope) must
have been run through `preview_matches` in this session, it must have `examples.bad` and `examples.good`, and they must
pass (`bad` → exactly one finding, `good` → none, `fix(bad) == good`). Otherwise it refuses and says why.

The server loads the solution once (`--workspace`, default the project folder) in the background, watches the files,
and keeps the compilation warm, so calls after the first take milliseconds.

## Hooks in detail

All hooks run `dotnet ${CLAUDE_PLUGIN_ROOT}/server/sagaro-rules.dll hook <name>`, read Claude Code's hook JSON on stdin,
and print nothing when they have nothing to add or are switched off. A hook's own failure never blocks Claude.

- **session-start** reads the rule files only (no solution load), so it is fast. The summary stays under Claude Code's
  10,000-character limit; past that it lists how many more rules there are.
- **pre-pr** takes the base from `--base`/`-B` (or a PR tool's `base`), else `origin/HEAD`, and checks the lines changed
  since the merge base, untracked files included. It asks the running MCP server over a per-repo named pipe (current
  user only) and falls back to a fresh `check` only when no server takes the request (none listening, or the connection
  breaks). `report` shows the findings to you and Claude and lets the PR be created; `blockErrors` denies it when a
  finding is an error, `blockNew` when there is any finding. The whole check has 150 seconds, inside the hook's
  180-second timeout: if it doesn't finish, `blockErrors` and `blockNew` deny the PR (Claude can run the `check` tool
  and try again) and `report` says the PR went unchecked.
- **silencing** compares the file before and after the edit (Edit, MultiEdit and Write), so moving an existing
  `#pragma` doesn't trigger it, and adding one does. Bash commands that edit files aren't inspected.
- **post-edit** only uses the warm MCP server: with no server, or while the server is still loading the solution, it stays
  quiet rather than hold up the edit.
  The server reads the edited file from disk before checking it, so the check sees the edit even before its file watcher
  has caught up.

## Using it without Claude Code

`sagaro-rules mcp` is a plain MCP stdio server, so other MCP clients can use it. `sagaro-rules hook <name>` takes Claude
Code's hook JSON, and `sagaro-rules export --format claude-md --output CLAUDE.md` writes the summary into a file for
tools without hooks.

## Why the rules aren't in the prompt by default

The analyzer applies every rule exactly; a model reading a list of rules only approximates it, and the list costs
context in every session whether or not the task touches those rules. So by default (`claude.rules: mcpOnly`) the
rules stay out of the prompt and findings reach Claude mechanically: from the post-edit check after each `.cs` edit,
from any build Claude runs, and from the pre-PR check. Claude looks a rule up (`list_rules`, `explain_rule`) when a
finding needs explaining. Set `claude.rules: sessionStart` if you'd rather Claude knows the rules up front.
