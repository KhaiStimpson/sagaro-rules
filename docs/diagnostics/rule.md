# SR0001–SR8999: your team's rules

**This diagnostic comes from a rule file in your repo or in a rule pack it references, not from Sagaro Rules itself. The message ends with the id and the file it came from.**

```
warning SR0002: Use IClock.Now instead of DateTime.Now so time can be faked in tests (SR0002, SR0002-no-datetime-now.yaml)
```

So the rule above lives in a file called `SR0002-no-datetime-now.yaml`, in a `.sagaro/rules/` folder: either at the repo root (it applies to every project) or in the project's own folder (it applies only there, and wins over a repo rule with the same id). Open that file to see what the rule looks for and why.

If the message ends with `pack Contoso.Rules: SR5101-x.yaml`, the rule came in the NuGet package `Contoso.Rules`. Don't look for it in the repo: `sagaro-rules list` shows it. To switch it off or replace it, add a file with its id to `.sagaro/rules/` ([rule packs](../packs.md#change-what-a-pack-does)).

## Reading the rule file

```yaml
id: SR0002
title: "Don't use DateTime.Now"
severity: warning
message: "Use IClock.Now instead of DateTime.Now so time can be faked in tests"
match: "System.DateTime.Now"          # the C# it looks for; $name$ is "any expression"
replace: "clock.Now"                  # if present, the lightbulb offers this fix (and Fix All)
helpUrl: https://wiki.contoso.com/SR0002   # if present, this is where the help link goes instead of here
examples:
  bad: |
    DateTime created = DateTime.Now;
  good: |
    DateTime created = clock.Now;
scope:
  include: ["src/**"]                 # which files it checks
  projects: ["Contoso.Domain*"]       # which projects it checks
```

- **`message`** is the instruction. **`title`** is the short name the Error List shows.
- **`match`** is ordinary C# with placeholders. Matching is semantic: `String.`, `System.String.`, `using static` and aliases all count, a lookalike type with the same method name doesn't.
- **`require`** (instead of `match`) means "every class or method like this must carry one of these attributes". **`forbid`** means "this project mustn't use these namespaces".
- **`examples`** show the rule's intent, and double as its tests.

The whole format: [rule-format.md](../rule-format.md). Your team may have a page for its own rules too; [`RuleDocsRenderer`](../rules/README.md) writes one per rule file.

## Fix it

If the rule has a `replace`, press **Ctrl+.** (VS Code) or **Alt+Enter / Ctrl+.** (Visual Studio) on the squiggle and pick the fix. *Fix All* applies it to the document, project or solution.

If it doesn't, do what the message says. The `good` example in the rule file shows what the rule wants instead.

## Change how loud it is

Severity is set in `.editorconfig`, like any other analyzer, so it can differ per folder:

```ini
[*.cs]
dotnet_diagnostic.SR0002.severity = error       # error | warning | suggestion | silent | none

[tests/**/*.cs]
dotnet_diagnostic.SR0002.severity = none
```

To change it for the whole team everywhere, change `severity:` in the rule file instead.

## Suppress one occurrence

```csharp
#pragma warning disable SR0002 // Seeding uses wall-clock time on purpose
DateTime seededAt = DateTime.Now;
#pragma warning restore SR0002
```

Or on a member: `[SuppressMessage("SagaroRules", "SR0002", Justification = "…")]`. Say why; the next reader will want to know.

## Live with existing violations (baseline)

Turning a rule on in a big codebase shouldn't mean 2,000 warnings at once. A baseline records today's violations in `.sagaro/baseline/SR0002.json` so only new code is held to the rule, and the file only shrinks. Record one with `sagaro-rules baseline SR0002`: baselined findings are reported as hidden (in the IDE and in `dotnet build`), new ones at the rule's severity, and `sagaro-rules baseline status` prints the burn-down. See [cli.md](../cli.md#baseline).

## Switch it off

- **For one project:** add a file with the same id to that project's `.sagaro/rules/` folder:

  ```yaml
  # src/Contoso.Legacy/.sagaro/rules/SR0002-off.yaml
  id: SR0002
  enabled: false
  ```

- **Everywhere:** set `enabled: false` in the rule file itself (or delete it). Rules are code: change them in a pull request.
- **For a build:** `<NoWarn>$(NoWarn);SR0002</NoWarn>`.

## Why the id is from a pool

The compiler needs every diagnostic id before it has read any rule files, so Sagaro Rules declares SR0001–SR8999 up front and each rule file claims one. That's what lets `.editorconfig`, `#pragma` and `NoWarn` work per rule. SR9000 ([rule suggestion](SR9000.md)) and SR9999 ([invalid rule file](SR9999.md)) are Sagaro Rules' own.

See also: [all diagnostics](README.md)
