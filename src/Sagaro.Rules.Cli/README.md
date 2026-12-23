# Sagaro Rules command line

`sagaro-rules` is the .NET tool for [Sagaro Rules](https://github.com/KhaiStimpson/sagaro-rules): your team's coding rules as Roslyn diagnostics, written as small YAML files. The [`Sagaro.Rules`](https://www.nuget.org/packages/Sagaro.Rules) package reports them in the IDE and `dotnet build`. This tool does the rest: baselines, checks in CI, rule tests and discovery.

## Install

In the repo's tool manifest, at the same version as the `Sagaro.Rules` package. It needs the .NET 10 SDK.

```powershell
dotnet new tool-manifest    # once per repo
dotnet tool install Sagaro.Rules.Cli
```

## Use

Run `dotnet restore` first: the tool loads your solution, but never restores or builds it.

| Command | Does |
|---|---|
| `dotnet sagaro-rules baseline --all` | Records today's findings, so the build only reports new ones |
| `dotnet sagaro-rules check` | Reports findings, with an exit code for CI |
| `dotnet sagaro-rules test` | Runs every rule's examples |
| `dotnet sagaro-rules list` | Shows every rule, where it comes from and whether it runs |
| `dotnet sagaro-rules fix-all SR0001` | Applies a rule's fix everywhere |
| `dotnet sagaro-rules discover` | Suggests rules your code already follows |

Every command, option and exit code: [docs/cli.md](https://github.com/KhaiStimpson/sagaro-rules/blob/main/docs/cli.md).
