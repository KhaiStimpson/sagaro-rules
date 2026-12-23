# Sagaro Rules

Your team's coding rules as real Roslyn analyzers and code fixes, without writing analyzer code. A rule is a small YAML file in the repo; it runs in Visual Studio 2026, VS Code (C# Dev Kit), Rider and `dotnet build`.

## Install

```xml
<PackageReference Include="Sagaro.Rules" Version="0.2.1" PrivateAssets="all" />
```

Put it in a project, or in `Directory.Build.props` for every project in the repo. No other csproj edits: the package adds your rule files as `AdditionalFiles`.

## Write a rule

```yaml
# .sagaro/rules/SR0001-use-isblank.yaml
id: SR0001
title: Use IsBlank() instead of string.IsNullOrWhiteSpace
severity: warning
message: "Use $value$.IsBlank() instead of string.IsNullOrWhiteSpace"
match: "string.IsNullOrWhiteSpace($value:string$)"
replace: "$value$.IsBlank()"
```

Or highlight code, press Ctrl+. and pick *Sagaro Rules: …*.

## Where rules are picked up

| Folder | Applies to |
|---|---|
| `<repo root>/.sagaro/rules/**/*.yaml` | every project under the repo root |
| `<project folder>/.sagaro/rules/**/*.yaml` | only that project (the same id here overrides the repo rule) |
| a rule pack you reference (a NuGet package of rules) | projects that reference it (the repo's rules override it) |

The repo root is the nearest folder above the project that has a `.sagaro` folder, never above the folder holding `.git`. Set `<SagaroRulesRoot>` to choose it yourself, or `<SagaroRulesAutoInclude>false</SagaroRulesAutoInclude>` to wire the files in by hand.

To make a rule fail the build, use `severity: error` in its file, or name it in `Directory.Build.props`, which also works for a rule pack's rules: `<WarningsAsErrors>$(WarningsAsErrors);SR0001</WarningsAsErrors>`. Violations you have baselined with the `sagaro-rules` tool don't fail it. For some files only, set the severity in `.editorconfig` (`dotnet_diagnostic.SR0001.severity = suggestion`).

Docs, rule format and design: https://github.com/KhaiStimpson/sagaro-rules
