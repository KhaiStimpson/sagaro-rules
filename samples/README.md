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
