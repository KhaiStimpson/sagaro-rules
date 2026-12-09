# SR0101: Don't write to the console

**Use ILogger instead of Console.WriteLine.**

| | |
|---|---|
| Id | `SR0101` |
| Severity | warning (the default; `.editorconfig` can change it) |
| Kind | Ban (`match`): flags the code |
| Applies to | every C# file the rule file reaches |
| Rule file | `samples/PackageConsumer/.sagaro/rules/SR0101-no-console-writeline.yaml` |

## What it looks for

```csharp
System.Console.WriteLine($value$)
```

- `$value$` is any expression.

Matching follows the types, not the text: the same code written another way (with a `using`, an alias or `using static`) matches too, and a lookalike member on another type doesn't.

There is no automatic fix: the message says what to do instead.

## Where it applies

Rules in the repo root's `.sagaro/rules/` apply to every project in the repo; rules in a project's own `.sagaro/rules/` apply to that project and win over a repo rule with the same id. This rule has no `scope`, so it checks every C# file those projects compile.

## Turn it down or off

- **Severity for a folder:** in `.editorconfig`, `dotnet_diagnostic.SR0101.severity = suggestion` (or `error`, `warning`, `silent`, `none`).
- **One occurrence:** `#pragma warning disable SR0101` with a comment saying why, then `#pragma warning restore SR0101`.
- **One project:** add a file with `id: SR0101` and `enabled: false` to that project's `.sagaro/rules/` folder.
- **Everywhere:** change `severity` or set `enabled: false` in `SR0101-no-console-writeline.yaml`, in a pull request.

How rule diagnostics work: [SR0001–SR4999](https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/diagnostics/rule.md).
