# SR0002: Don't use DateTime.Now

**Use IClock.Now instead of DateTime.Now so time can be faked in tests.**

| | |
|---|---|
| Id | `SR0002` |
| Severity | warning (the default; `.editorconfig` can change it) |
| Kind | Ban (`match`): flags the code |
| Applies to | every C# file the rule file reaches |
| Rule file | `samples/.sagaro/rules/SR0002-no-datetime-now.yaml` |
| More | <https://learn.microsoft.com/dotnet/standard/datetime/timeprovider-overview> |

## What it looks for

```csharp
System.DateTime.Now
```

Matching follows the types, not the text: the same code written another way (with a `using`, an alias or `using static`) matches too, and a lookalike member on another type doesn't.

There is no automatic fix: the message says what to do instead.

## Examples

Flagged:

```csharp
DateTime created = DateTime.Now;
```

Fine:

```csharp
DateTime created = clock.Now;
```

The examples are also the rule's tests: `sagaro-rules test` checks that the flagged one gives exactly one finding and the fine one none.

## Where it applies

Rules in the repo root's `.sagaro/rules/` apply to every project in the repo; rules in a project's own `.sagaro/rules/` apply to that project and win over a repo rule with the same id. This rule has no `scope`, so it checks every C# file those projects compile.

## Turn it down or off

- **Severity for a folder:** in `.editorconfig`, `dotnet_diagnostic.SR0002.severity = suggestion` (or `error`, `warning`, `silent`, `none`).
- **One occurrence:** `#pragma warning disable SR0002` with a comment saying why, then `#pragma warning restore SR0002`.
- **One project:** add a file with `id: SR0002` and `enabled: false` to that project's `.sagaro/rules/` folder.
- **Everywhere:** change `severity` or set `enabled: false` in `SR0002-no-datetime-now.yaml`, in a pull request.

How rule diagnostics work: [SR0001–SR4999](https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/diagnostics/rule.md).
