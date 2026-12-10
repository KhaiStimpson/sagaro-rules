<p align="center"><img src="https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/assets/icon/sagaro-rules-128.png" alt="" width="96"></p>

# Sagaro Rules

**Does this code follow our rules?** Sagaro Rules turns your team's unwritten coding rules into real C# analyzers and code fixes, without writing analyzer code. Each finding says what to do and names the rule file behind it.

![A Sagaro rule as a squiggle, with its message and the rule file it came from](https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/docs/screenshots/vscode-new-rule-fires-without-reload.png)

## Plain answers first

A rule is a small YAML file in your repo:

```yaml
# .sagaro/rules/SR0001-use-isblank.yaml
id: SR0001
title: "Use IsBlank() instead of string.IsNullOrWhiteSpace"
message: "Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace"
match: "string.IsNullOrWhiteSpace($value:string$)"
replace: "$value$.IsBlank()"
```

That's the whole rule. It shows up as a squiggle with a fix, *Fix All* cleans up the rest, and the same rule fails the build in CI. Matching follows the types, not the text, so `String.`, aliases and `using static` all count, and a lookalike method on another type doesn't.

## What it does

- **Highlight → rule.** Select some code, press Ctrl+., pick *Sagaro Rules: create rule*, or right-click *Create Rule from Selection* to open the rule editor: it shows every place the rule would match before you save, and can work the rule out from a *before* and *after* example. ![The rule editor with a live preview and a rule inferred from a before/after example](https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/docs/screenshots/vscode-rule-editor-live-preview.png)
- **Rules you didn't know you had.** Discovery spots wrappers your code bypasses (`IsBlank()` exists, but five call sites still call `string.IsNullOrWhiteSpace`) and offers the rule. ![The discovery panel with a suggestion and its evidence](https://raw.githubusercontent.com/KhaiStimpson/sagaro-rules/main/docs/screenshots/vscode-discovery-panel.png)
- **Layers.** Rules in the repo root apply everywhere; a project's own rules override them.
- **Ordinary diagnostics.** Each rule has its own id (`SR0001`–`SR4999`), so `.editorconfig`, `#pragma` and `NoWarn` work as you'd expect.

## Requirements

- VS Code with the **C# Dev Kit**, and the .NET SDK.
- The `Sagaro.Rules` NuGet package in your projects (`<PackageReference Include="Sagaro.Rules" PrivateAssets="all" />`). The analyzers, fixes and create-rule actions live in the package, so they also run in Visual Studio and `dotnet build`. This extension adds the richer authoring UI on top.

## Learn more

- [Rule format](https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/rule-format.md)
- [What each diagnostic means](https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/diagnostics/README.md)
- [Source and issues](https://github.com/KhaiStimpson/sagaro-rules)

Sagaro Rules is part of Sagaro: developer tools that read the hard stuff and tell you plainly.
