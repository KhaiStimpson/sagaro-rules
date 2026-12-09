# Docs pages for your own rules

**Every rule file can have its own docs page, made from the rule itself: what it wants, why, the fix, the examples and how to turn it down.**

Sagaro Rules writes the page from the rule file, so it can't drift from what the rule does. Publish the pages wherever your team reads docs, and point each rule's `helpUrl` at its page; the diagnostic's help link then opens it instead of the general [rule diagnostics page](../diagnostics/rule.md).

## Examples

Generated from the rule files in `samples/`:

| Page | Rule |
|---|---|
| [SR0002-no-datetime-now.md](examples/SR0002-no-datetime-now.md) | Don't use DateTime.Now (repo rule, with examples) |
| [SR0003-no-new-httpclient.md](examples/SR0003-no-new-httpclient.md) | Don't new up HttpClient (project rule, an error) |
| [SR0101-no-console-writeline.md](examples/SR0101-no-console-writeline.md) | Don't write to the console (a pattern with a placeholder) |

## Making them

The CLI will expose this as `sagaro-rules docs --out <dir>`. Underneath, it's one call in `Sagaro.Rules.Core`:

```csharp
using Sagaro.Rules.Core.Docs;

string markdown = RuleDocsRenderer.Render(rule, relativeTo: repoRoot);   // the page
string fileName = RuleDocsRenderer.PageName(rule);                      // e.g. SR0002-no-datetime-now.md
```

Each page has, in order: the id and title; the rule's `message` as the plain answer; a table of severity, kind, scope, the rule file and its `helpUrl`; what it looks for (or, for `require` and `forbid`, what it checks) with each placeholder explained; the fix and the `usings` it adds; the bad and good examples; where it applies; and how to change its severity, suppress it or switch it off.

The pages in `examples/` are checked by `RuleDocsExamplesTests`. After changing the renderer or a sample rule, regenerate them:

```powershell
$env:SAGARO_UPDATE_DOCS = '1'; dotnet test tests/Sagaro.Rules.Core.Tests -- --filter-class "*RuleDocsExamplesTests"; Remove-Item Env:SAGARO_UPDATE_DOCS
```
