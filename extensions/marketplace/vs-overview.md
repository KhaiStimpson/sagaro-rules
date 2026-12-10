# Sagaro Rules

**Does this code follow our rules?** Sagaro Rules turns your team's unwritten coding rules into real C# analyzers and code fixes, without writing analyzer code. Each finding says what to do and names the rule file behind it.

![Sagaro rules in the Error List and as squiggles in Visual Studio, with the rule editor beside them](https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/docs/screenshots/vs-new-rule-fires-without-reload.png)

## Plain answers first

A rule is a small YAML file in your repo, `.sagaro/rules/SR0003-no-new-httpclient.yaml`:

```yaml
id: SR0003
title: "Don't new up HttpClient"
severity: error
message: "Inject IHttpClientFactory instead of new HttpClient() (socket exhaustion)"
match: "new System.Net.Http.HttpClient()"
```

It's a squiggle as you type, an entry in the Error List, and a failed build in CI. Rules with a `replace` come with a code fix, a diff preview and *Fix All* across the document, project or solution.

![The lightbulb for a require rule, with the diff preview and Fix All scopes](https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/docs/screenshots/vs-require-rule-lightbulb.png)

## What it does

- **Highlight → rule.** Select code, press Ctrl+., pick *Sagaro Rules: create rule*, or use *Extensions > Sagaro Rules > Create Rule from Selection* to open the rule editor, which shows every place the rule would match before you save and can work the rule out from a *before* and *after* example. A new rule runs within seconds.

  ![The rule editor tool window with a live preview of every match](https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/docs/screenshots/vs-rule-editor-live-preview.png)

- **Discovery.** Finds rules your code already implies, such as a wrapper method that call sites bypass, and offers to write them.
- **Repo and project layers.** A project's rule overrides the repo's rule with the same id.
- **Ordinary diagnostics.** Per-rule ids (`SR0001`–`SR4999`) work with `.editorconfig`, `#pragma` and `NoWarn`.
- **Help that points somewhere.** Every diagnostic links to a page that explains it, or to your team's own page for the rule.

## Requirements

- Visual Studio 2026 and the .NET 10 SDK. The extension runs a small local server (`sagaro-rules serve`) that loads your solution with MSBuild; it talks to Visual Studio over stdio, with no network and no ports.
- The `Sagaro.Rules` NuGet package in your projects. The analyzers and fixes live in the package, so they work without this extension too, in VS Code and in `dotnet build`. The extension adds the authoring and discovery panels.

## Learn more

[Rule format](https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/rule-format.md) · [Diagnostics](https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/diagnostics/README.md) · [Source and issues](https://github.com/KhaiStimpson/sagaro-rules)
