#!/usr/bin/env pwsh
<#
.SYNOPSIS
  Packs Sagaro.Rules and proves it works from a clean consumer that only has a PackageReference.

.DESCRIPTION
  1. dotnet pack src/Sagaro.Rules.Package -> artifacts/packages/Sagaro.Rules.<version>.nupkg
  2. Checks the package holds exactly the expected files.
  3. Removes that version from the NuGet global packages folder, so the consumer restores the fresh package.
  4. Builds samples/PackageConsumer (Billing + Shipping on the SDK compiler, Roslyn48 on the Roslyn 4.8 compiler).
  5. Asserts the diagnostics: repo rule everywhere, Billing's project override and project-only rule,
     the 4.8 compiler was used, and no analyzer failed to load or threw.
  Exits 1 on the first failed check. Runs on Windows, Linux and macOS (PowerShell 7).

.EXAMPLE
  ./tools/pack-and-verify.ps1
  ./tools/pack-and-verify.ps1 -VersionSuffix preview.1
#>
[CmdletBinding()]
param(
  # Prerelease label, e.g. preview.1 -> 0.1.0-preview.1. Empty packs the release version from Directory.Build.props.
  [string] $VersionSuffix = '',
  [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
$packProject = Join-Path $root 'src/Sagaro.Rules.Package/Sagaro.Rules.Package.csproj'
$packages = Join-Path $root 'artifacts/packages'
$consumer = Join-Path $root 'samples/PackageConsumer'
$failures = [System.Collections.Generic.List[string]]::new()

function Write-Step([string] $text) { Write-Host "==> $text" -ForegroundColor Cyan }
function Assert-That([bool] $condition, [string] $description) {
  if ($condition) { Write-Host "  ok   $description" -ForegroundColor Green }
  else { Write-Host "  FAIL $description" -ForegroundColor Red; $failures.Add($description) }
}

$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$suffixArgs = @()
if ($VersionSuffix) { $suffixArgs = @("-p:VersionSuffix=$VersionSuffix") }

# 1. Pack
Write-Step 'Pack'
$version = (dotnet msbuild $packProject -getProperty:PackageVersion @suffixArgs).Trim()
dotnet pack $packProject -c $Configuration -o $packages @suffixArgs --disable-build-servers -tl:off
if ($LASTEXITCODE -ne 0) { throw "dotnet pack failed ($LASTEXITCODE)" }
$nupkg = Join-Path $packages "Sagaro.Rules.$version.nupkg"
if (-not (Test-Path $nupkg)) { throw "Expected $nupkg" }
Write-Host "  $nupkg"

# 2. Package contents
Write-Step 'Package contents'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead($nupkg)
try {
  $entries = $zip.Entries | ForEach-Object { if ($_.FullName -like '*.psmdcp') { 'package/services/metadata/core-properties/*.psmdcp' } else { $_.FullName } } | Sort-Object
} finally { $zip.Dispose() }
$expected = @(
  '[Content_Types].xml', '_rels/.rels', 'Sagaro.Rules.nuspec', 'README.md',
  'analyzers/dotnet/cs/Sagaro.Rules.Core.dll', 'analyzers/dotnet/cs/Sagaro.Rules.Engine.dll',
  'build/Sagaro.Rules.props', 'build/Sagaro.Rules.targets',
  'buildTransitive/Sagaro.Rules.props', 'buildTransitive/Sagaro.Rules.Store.targets', 'buildTransitive/Sagaro.Rules.targets',
  'package/services/metadata/core-properties/*.psmdcp'
)
if (Test-Path (Join-Path $root 'assets/icon/sagaro-rules-128.png')) { $expected += 'icon.png' }
$expected = $expected | Sort-Object
$diff = Compare-Object $expected $entries
Assert-That ($null -eq $diff) "package holds exactly: $($expected -join ', ')"
if ($diff) { $diff | Format-Table | Out-String | Write-Host }

# 3. Fresh restore
Write-Step 'Clear cached Sagaro.Rules and consumer outputs'
$globalPackages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget/packages' }
$cached = Join-Path $globalPackages "sagaro.rules/$($version.ToLowerInvariant())"
if (Test-Path $cached) { Remove-Item -Recurse -Force $cached; Write-Host "  removed $cached" }
Get-ChildItem $consumer -Recurse -Directory -Include bin, obj | Remove-Item -Recurse -Force

# 4. Build the consumer
Write-Step "Build samples/PackageConsumer against Sagaro.Rules $version"
$output = dotnet build (Join-Path $consumer 'PackageConsumer.slnx') "-p:SagaroRulesVersion=$version" --disable-build-servers -tl:off -clp:NoSummary 2>&1 | ForEach-Object { "$_" }
$buildExit = $LASTEXITCODE
if ($buildExit -ne 0) { $output | Write-Host }

$pattern = '^\s*(?<file>.*?)(\((?<line>\d+),(?<col>\d+)\))?\s*:\s*(?<severity>warning|error) (?<id>[A-Z]+\d+)\s*:\s*(?<message>.*)\[(?<project>[^\[\]]+)\]\s*$'
$diagnostics = $output | ForEach-Object {
  if ($_ -match $pattern) {
    [pscustomobject]@{ Id = $Matches.id; Severity = $Matches.severity; Message = $Matches.message.Trim(); Project = [IO.Path]::GetFileNameWithoutExtension($Matches.project.Trim()) }
  }
} | Sort-Object Id, Project, Message -Unique
$diagnostics | ForEach-Object { Write-Host "  $($_.Project): $($_.Severity) $($_.Id): $($_.Message)" }
$output | Where-Object { $_ -match 'SagaroCompiler:' } | Select-Object -First 1 | ForEach-Object { Write-Host "  $($_.Trim())" }
function Find-Diagnostic([string] $id, [string] $project) { @($diagnostics | Where-Object { $_.Id -eq $id -and (-not $project -or $_.Project -eq $project) }) }

# 5. Assertions
Write-Step 'Verify'
Assert-That ($buildExit -eq 0) 'consumer builds'
foreach ($project in 'Contoso.Billing', 'Contoso.Shipping', 'Contoso.Roslyn48') {
  Assert-That (@(Find-Diagnostic 'SR0100' $project).Count -eq 1) "repo rule SR0100 reported in $project"
}
Assert-That (@(Find-Diagnostic 'SR0101' 'Contoso.Billing' | Where-Object Message -like '*IAuditLog*').Count -eq 1) 'project rule SR0101 overrides the repo rule in Contoso.Billing'
Assert-That (@(Find-Diagnostic 'SR0101' 'Contoso.Shipping' | Where-Object Message -like '*ILogger*').Count -eq 1) 'repo rule SR0101 still applies in Contoso.Shipping'
Assert-That ((@(Find-Diagnostic 'SR0102' '' | ForEach-Object Project) -join ',') -eq 'Contoso.Billing') 'project-only rule SR0102 reported only in Contoso.Billing'
$compiler = @($output | Where-Object { $_ -match 'SagaroCompiler:' })
Assert-That ($compiler.Count -eq 1 -and $compiler[0] -match 'microsoft\.net\.compilers\.toolset' -and $compiler[0] -match '4\.8\.0') 'Contoso.Roslyn48 was compiled by the Roslyn 4.8 compiler'
foreach ($id in 'SR9999', 'CS8032', 'CS8033', 'CS9057', 'AD0001') {
  Assert-That (@(Find-Diagnostic $id '').Count -eq 0) "no $id (invalid rule file / analyzer failed to load or threw)"
}

if ($failures.Count -gt 0) {
  Write-Host "`n$($failures.Count) check(s) failed." -ForegroundColor Red
  exit 1
}
Write-Host "`nSagaro.Rules $version verified: $nupkg" -ForegroundColor Green
