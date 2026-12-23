# Samples

`samples/` stands in for a customer repo: it has its own `.editorconfig` and `Directory.Build.props`, and wires the engine in from source (see `Directory.Build.props`). Every diagnostic below is deliberate.

Build each project on its own. After changing `Sagaro.Rules.Core`, run `dotnet build-server shutdown` first (a running compiler server keeps the old analyzer), or pass `-p:UseSharedCompilation=false`.

## Contoso.Orders

`dotnet build samples/Contoso.Orders` fails on purpose:

| Id | Severity | Where | Rule |
|---|---|---|---|
| SR0002 | warning | `OrderService.cs` `DateTime.Now` | repo rule `samples/.sagaro/rules/SR0002-no-datetime-now.yaml` |
| SR0003 | error | `OrderService.cs` `new HttpClient()` | project rule `Contoso.Orders/.sagaro/rules/SR0003-no-new-httpclient.yaml` |
| SR9000 | info | `StringExtensions.cs` `IsBlank` | discovery: an unused wrapper |

## Contoso.Orders.Api

An ASP.NET Core controllers project on top of Contoso.Orders. `dotnet build samples/Contoso.Orders.Api` succeeds with two warnings:

| Id | Severity | Where | Rule |
|---|---|---|---|
| SR0010 | warning | `ReportsController` (its name) | `require`: controllers need `[Authorize]` or `[AllowAnonymous]`; Ctrl+. offers "Add [Authorize]" and "Add [AllowAnonymous]" |
| SR0011 | warning | `ReportFormatter.cs` `if (customer == null) throw ...;` | statement pattern → `ArgumentNullException.ThrowIfNull(customer);` (code fix) |

Contoso.Orders is built as a dependency with `RunAnalyzers=false` (its SR0003 error would otherwise stop the API from compiling). For the same reason the API is in `SagaroRules.sln` but not part of the solution build: the solution would build Contoso.Orders twice with different settings.

## EssentialsConsumer

A repo that references only `Sagaro.Rules` and the [`Sagaro.Rules.Essentials`](../packs/Sagaro.Rules.Essentials/README.md) pack, from `artifacts/packages`. `./tools/pack-and-verify.ps1` packs both and builds it.

| Project | Target | Reported |
|---|---|---|
| Contoso.Pricing | .NET Standard 2.0 | SR5000, SR5010, SR5011, SR5020 |
| Contoso.Legacy | .NET Framework 4.7.2 | the same |
| Contoso.Till | .NET 10 | the same, and SR5030, which its own `.sagaro/rules` switches on |
| Contoso.Pricing.Tests | .NET 10 | nothing: the pack leaves test code out |

## RulePack

A [rule pack](../docs/packs.md), `Contoso.Rules.Sample`, and `consumer/`, a repo that uses it. Both use the real packages from `artifacts/packages`, not the engine from source:

```powershell
dotnet pack src/Sagaro.Rules.Package -c Release
dotnet pack samples/RulePack/Contoso.Rules.Sample
dotnet build samples/RulePack/consumer/PackConsumer.slnx
```

| Id | In the pack | In `consumer/` | Reported |
|---|---|---|---|
| SR8900 | on | | `Basket.cs`, by the pack |
| SR8901 | off | repo: `enabled: true` | `Basket.cs`, by the pack |
| SR8902 | on | repo rule, and a project rule in Backoffice | `Basket.cs` by the repo's rule, `Refunds.cs` by the project's |
| SR8903 | on | repo: `enabled: false` | nowhere |
