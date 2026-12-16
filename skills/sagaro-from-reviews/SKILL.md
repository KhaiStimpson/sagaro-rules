---
name: sagaro-from-reviews
description: Turn PR review comments into Sagaro rules (C# analyzers from YAML). Reads review comments from GitHub with gh (a PR number, a PR URL, or the last few merged PRs) or from text the user pastes, groups the comments that ask for the same change, drafts a rule per group, checks each with the Sagaro Rules engine, and writes the ones the user picks to their rule store. Use when the user wants rules from code review feedback.
argument-hint: "[PR number | PR URL | owner/repo#N | last N | paste]"
---

# Rules from PR review comments

Turn what reviewers keep saying into Sagaro rules, so the analyzer says it next time. Every rule is checked by the
deterministic engine (the `sagaro-rules` MCP tools) before it is written. Never write rule files by hand.

The tools are the plugin's MCP server: `settings`, `mine_reviews`, `infer_rule`, `preview_matches`, `run_examples`,
`validate_rule`, `create_rule`, `list_rules`, `promote` (full names `mcp__plugin_sagaro-rules_sagaro-rules__<tool>`).

## 1. Is it switched on?

Call `settings`. If `claude.fromReviews` is `off`, say "/sagaro-from-reviews is switched off (claude.fromReviews: off).
Turn it on with: sagaro-rules config set claude.fromReviews on" and stop.

If `settings` isn't there or refuses the call, the plugin's MCP server is off or not running. Say "The Sagaro Rules MCP
server isn't available (claude.mcp may be off). Turn it on with: sagaro-rules config set claude.mcp on, then restart
Claude Code" and stop. Don't fall back to writing rules by hand.

## 2. Get the comments

The user's arguments: `$ARGUMENTS`

- **A PR** (a number, a URL, or `owner/repo#N`): find the repo with `gh repo view --json nameWithOwner -q .nameWithOwner`
  when it isn't given, then save the review comments to a file in your scratchpad (not in the repo):
  `gh api repos/<owner>/<repo>/pulls/<n>/comments --paginate > <scratchpad>/review-comments-<n>.json`.
  Also read the PR's plain review bodies if useful: `gh api repos/<owner>/<repo>/pulls/<n>/reviews`.
- **`last N`**: `gh pr list --state merged --limit N --json number -q '.[].number'`, then the comments of each PR. Merge
  the JSON arrays into one file (they are arrays of the same objects).
- **`paste`, or nothing**: ask the user to paste the comments, then use their text.

If `gh` isn't installed or signed in, say so and offer the paste route instead.

## 3. Mine and group

Call `mine_reviews` with `file` (the JSON) or `text` (the pasted comments). It returns:

- `clusters`: suggestion blocks that normalize to the same fix, already grouped, each with a ready `draft`
  (the PR bot's mining logic). Each cluster is one group.
- `comments`: every other comment, with the reviewer, file, line, the code it is on (`code`) and any `/rule` command.

Group the other comments yourself: comments that ask for the **same change**, even in different words or on different
code, are one group ("use TimeProvider" and "don't read the clock directly" are the same group). Drop comments that
are one-off discussion, questions or praise; a rule needs a repeatable pattern.

Show the groups as a short table: what reviewers asked, how many comments, the reviewers (as `login` in backticks,
never with an @), and the rule kind you propose.

## 4. Draft one rule per group

Pick the kind that says it best (docs: https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/rule-format.md):

- **Replace** (`match` + `replace`): the comment says "use Y instead of X". With a before/after (a suggestion block, or
  the code and what it should be), call `infer_rule` with `before` and `after` (and `path`/`line` of the commented code
  for better names and types), and start from its `draft`.
- **Ban** (`match`, no `replace`): "don't do X". The pattern is the code from `code`, generalized with placeholders:
  `System.DateTime.Now`, `System.Console.WriteLine($x$)`, `new System.Net.Http.HttpClient()`.
- **Require**: "every controller/handler needs [X]": `require: { on: class, derivesFrom: ..., anyAttribute: [...] }`.
- **Forbid**: "the Domain project mustn't use EF Core": `forbid: { namespaces: [...] }` with `scope.projects`.

Give every draft a `title`, a `message` that says what to do instead (as the reviewer would), a `severity` (`warning`
unless the reviewers treated it as a blocker), and `examples` with `bad` (code it must flag exactly once) and `good`
(the right way; for a replace rule, exactly the fixed `bad`).

## 5. Check each draft with the engine

For each draft, in order:

1. `preview_matches` with the draft: say how many places it matches now and show a few (file and line). If it
   matches nothing, or obviously wrong code, fix the pattern and preview again.
2. `run_examples`: if it fails, read the reasons, fix the draft (usually the examples), and run it again.

Then show the user each checked rule: the YAML you'd write (`validate_rule` returns it as `content`), the match count,
and the example result. Ask which to create; don't create a rule the user didn't pick.

## 6. Create and offer to promote

For each chosen rule, call `create_rule` with the draft. Leave `layer` out, so it goes to the user's setting
(`claude.newRuleLayer`, the user repo store layer by default). `create_rule` refuses a draft that wasn't previewed or
whose examples fail; if it refuses, fix that and retry. Never write the YAML yourself.

Report each rule's id (store rules get `SR4000`-`SR4999`) and file. If `claude.offerPromote` is `on`, offer to promote
them into the repo so the team and CI get them: `promote` with the id, or with `pr: true` to open a rule PR. Only promote
when the user says yes.
