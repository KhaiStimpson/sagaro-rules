# SR0003: Don't new up HttpClient

**Inject IHttpClientFactory instead of new HttpClient() (socket exhaustion).**

| | |
|---|---|
| Id | `SR0003` |
| Severity | error (the default; `.editorconfig` can change it) |
| Kind | Ban (`match`): flags the code |
| Applies to | every C# file the rule file reaches |
| Rule file | `samples/Contoso.Orders/.sagaro/rules/SR0003-no-new-httpclient.yaml` |
| More | <https://learn.microsoft.com/dotnet/fundamentals/networking/http/httpclient-guidelines> |

## What it looks for

```csharp
new System.Net.Http.HttpClient()
```

Matching follows the types, not the text: the same code written another way (with a `using`, an alias or `using static`) matches too, and a lookalike member on another type doesn't.

There is no automatic fix: the message says what to do instead.

## Examples

Flagged:

```csharp
using var client = new System.Net.Http.HttpClient();
```

Fine:

```csharp
using var client = httpClientFactory.CreateClient();
```

The examples are also the rule's tests: `sagaro-rules test` checks that the flagged one gives exactly one finding and the fine one none.

## Where it applies

Rules in the repo root's `.sagaro/rules/` apply to every project in the repo; rules in a project's own `.sagaro/rules/` apply to that project and win over a repo rule with the same id. This rule has no `scope`, so it checks every C# file those projects compile.

## Turn it down or off

- **Severity for a folder:** in `.editorconfig`, `dotnet_diagnostic.SR0003.severity = suggestion` (or `error`, `warning`, `silent`, `none`).
- **One occurrence:** `#pragma warning disable SR0003` with a comment saying why, then `#pragma warning restore SR0003`.
- **One project:** add a file with `id: SR0003` and `enabled: false` to that project's `.sagaro/rules/` folder.
- **Everywhere:** change `severity` or set `enabled: false` in `SR0003-no-new-httpclient.yaml`, in a pull request.

How rule diagnostics work: [SR0001–SR4999](https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/diagnostics/rule.md).
