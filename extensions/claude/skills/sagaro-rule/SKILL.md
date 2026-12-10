---
name: sagaro-rule
description: Turn a correction the user just gave in this session ("don't use X, use Y", "never do X here") into a Sagaro rule, checked by the Sagaro Rules engine and written to the user's rule store. Only when the user runs /sagaro-rule.
argument-hint: "[the correction, if it isn't the last one]"
disable-model-invocation: true
---

# A rule from a correction

The user corrected something in this session and wants it as a Sagaro rule, so the analyzer catches it next time,
for them and (after promotion) for the team. Every rule is checked by the deterministic engine (the `sagaro-rules` MCP
tools) before it is written. Never write rule files by hand.

The tools are the plugin's MCP server: `settings`, `list_rules`, `infer_rule`, `preview_matches`, `run_examples`,
`validate_rule`, `create_rule`, `promote` (full names `mcp__plugin_sagaro-rules_sagaro-rules__<tool>`).

## 1. Is it switched on?

Call `settings`. If `claude.ruleFromCorrection` is `off`, say "/sagaro-rule is switched off
(claude.ruleFromCorrection: off). Turn it on with: sagaro-rules config set claude.ruleFromCorrection on" and stop.

If `settings` isn't there or refuses the call, the plugin's MCP server is off or not running. Say "The Sagaro Rules MCP
server isn't available (claude.mcp may be off). Turn it on with: sagaro-rules config set claude.mcp on, then restart
Claude Code" and stop. Don't fall back to writing rules by hand.

## 2. Find the correction

The correction is `$ARGUMENTS` when given; otherwise the most recent correction the user made in this conversation
(something you did that they told you not to do, or to do differently). Say in one line which correction you are
turning into a rule, and the code it is about: the code you wrote before the correction (**before**) and the code after
it (**after**), or just the code they don't want.

If there is no clear correction, ask the user what the rule should be and stop.

Call `list_rules` first: if a rule already covers it, say which one and stop (or offer to change that rule).

## 3. Draft the rule

- **"Use Y instead of X"** (you have before and after): `infer_rule` with `before` and `after`, plus `path` and `line`
  of the code in the solution so names and types are right. Start from its `draft`.
- **"Don't do X"**: a ban rule: `match` the code with placeholders for the parts that vary, e.g.
  `System.Console.WriteLine($x$)`. Give a placeholder a type when the member name alone is ambiguous:
  `$task:System.Threading.Tasks.Task$.Result` matches `.Result` on tasks only.
- **"Every X needs Y"** or **"X mustn't use Y"**: a `require` or `forbid` rule.

Write the `message` in the user's words: what to do instead and why. Add `examples`: `bad` (flagged exactly once) and
`good` (the right way; for a replace rule exactly the fixed `bad`). Severity `warning` unless the user said it's an error.
Add `scope` when the correction was about one part of the code ("in the Domain project").

## 4. Check it with the engine

1. `preview_matches` with the draft: tell the user how many places it matches now, with a few examples. If it matches
   code it shouldn't, tighten the pattern and preview again.
2. `run_examples` until it passes.
3. Show the YAML (`validate_rule` → `content`) and ask: create it?

## 5. Create and offer to promote

On yes: `create_rule` with the draft, without `layer` (it goes to `claude.newRuleLayer`, the user repo store layer by
default). If it refuses (not previewed, examples failing), fix that and retry. Report the id and file.

If `claude.offerPromote` is `on`, offer to move it into the repo so the team and CI get it: `promote` with the id
(`pr: true` opens a rule PR). Only when the user says yes.
