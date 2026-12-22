# Sagaro Rules diagnostics

**Every Sagaro Rules diagnostic is one of three things: one of your team's rules, a rule your code already implies, or a rule file that can't be used.**

| Id | Means | Default | Page |
|---|---|---|---|
| **SR0001–SR8999** | One of your team's rules fired, or (SR5000 and up) one from a rule pack. The message ends with the rule file, and the pack, it came from. | the rule's `severity` | [rule.md](rule.md) |
| **SR9000** | Your code already implies a rule (e.g. a wrapper that call sites bypass). Ctrl+. creates it. | info | [SR9000.md](SR9000.md) |
| **SR9999** | A rule file can't be used, and the message says what to change. | warning | [SR9999.md](SR9999.md) |

Each diagnostic's help link (the id in the Error List, or *Show help* in the lightbulb) opens its page: SR9000 and SR9999 their own, every rule id the shared [rule.md](rule.md). A rule with a `helpUrl` links there instead, so a team can point its rules at its own wiki, or at a page made by the [rule docs generator](../rules/README.md).

## Ids from rule packs

**SR5000–SR8999** belong to [rule packs](../packs.md) (NuGet packages of rule files), each pack owning a block of 100. Your repo can switch a pack's rule off or replace it.

See also: [rule format](../rule-format.md) · [design](../design.md)
