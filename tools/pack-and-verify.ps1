#!/usr/bin/env pwsh
<#
.SYNOPSIS
  Packs Sagaro.Rules and the Sagaro.Rules.Essentials rule pack, and proves both work from clean consumers that only have
  PackageReferences.

.DESCRIPTION
  1. dotnet pack src/Sagaro.Rules.Package and packs/Sagaro.Rules.Essentials -> artifacts/packages/<id>.<version>.nupkg
  2. Checks each package holds exactly the expected files.
  3. Gives the consumers a new package cache, artifacts/consumer-packages, so they restore the fresh packages. The global
     one keeps the released packages: src/SelfCheck.targets uses them, and they can have the same version.
  4. Builds samples/PackageConsumer (Billing + Shipping on the SDK compiler, Roslyn48 on the Roslyn 4.8 compiler) and
     samples/EssentialsConsumer (.NET, .NET Standard and .NET Framework).
  5. Asserts the diagnostics: repo rule everywhere, Billing's project override and project-only rule,
     the 4.8 compiler was used, every Essentials rule that is on in every project that should get it, and no analyzer
     failed to load or threw.
  Exits 1 on the first failed check. Runs on Windows, Linux and macOS (PowerShell 7).

.EXAMPLE
  ./tools/pack-and-verify.ps1
  ./tools/pack-and-verify.ps1 -VersionSuffix preview.1
#>
[CmdletBinding()]
param(
  # Prerelease label, e.g. preview.1 -> 0.2.0-preview.1. Empty packs the release version from Directory.Build.props.
  [string] $VersionSuffix = '',
  [string] $Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
$packages = Join-Path $root 'artifacts/packages'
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
$version = (dotnet msbuild (Join-Path $root 'src/Sagaro.Rules.Package') -getProperty:PackageVersion @suffixArgs).Trim()
foreach ($project in 'src/Sagaro.Rules.Package', 'packs/Sagaro.Rules.Essentials') {
  dotnet pack (Join-Path $root $project) -c $Configuration -o $packages @suffixArgs --disable-build-servers -tl:off
  if ($LASTEXITCODE -ne 0) { throw "dotnet pack $project failed ($LASTEXITCODE)" }
}

# 2. Package contents
Write-Step 'Package contents'
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Assert-Contents([string] $id, [string[]] $files) {
  $nupkg = Join-Path $packages "$id.$version.nupkg"
  if (-not (Test-Path $nupkg)) { throw "Expected $nupkg" }
  Write-Host "  $nupkg"
  $zip = [System.IO.Compression.ZipFile]::OpenRead($nupkg)
  try {
    $entries = $zip.Entries | ForEach-Object { if ($_.FullName -like '*.psmdcp') { 'package/services/metadata/core-properties/*.psmdcp' } else { $_.FullName } } | Sort-Object
  } finally { $zip.Dispose() }
  $expected = $files + @('[Content_Types].xml', '_rels/.rels', "$id.nuspec", 'README.md', 'icon.png', 'package/services/metadata/core-properties/*.psmdcp') | Sort-Object
  $diff = Compare-Object $expected $entries
  Assert-That ($null -eq $diff) "$id holds exactly: $($expected -join ', ')"
  if ($diff) { $diff | Format-Table | Out-String | Write-Host }
}
Assert-Contents 'Sagaro.Rules' @(
  'analyzers/dotnet/cs/Sagaro.Rules.Core.dll', 'analyzers/dotnet/cs/Sagaro.Rules.Engine.dll',
  'build/Sagaro.Rules.props', 'build/Sagaro.Rules.targets',
  'buildTransitive/Sagaro.Rules.props', 'buildTransitive/Sagaro.Rules.Store.targets', 'buildTransitive/Sagaro.Rules.targets'
)
Assert-Contents 'Sagaro.Rules.Essentials' (@('build/Sagaro.Rules.Essentials.props', 'buildTransitive/Sagaro.Rules.Essentials.props') +
  @(Get-ChildItem (Join-Path $root 'packs/Sagaro.Rules.Essentials/sagaro/rules') -File | ForEach-Object { "sagaro/rules/$($_.Name)" }))

# 3. Fresh restore
Write-Step 'New package cache, and clear the consumer outputs'
$consumerPackages = Join-Path $root 'artifacts/consumer-packages'
if (Test-Path $consumerPackages) { Remove-Item -Recurse -Force $consumerPackages }
foreach ($consumer in 'PackageConsumer', 'EssentialsConsumer') {
  Get-ChildItem (Join-Path $root "samples/$consumer") -Recurse -Directory -Include bin, obj | Remove-Item -Recurse -Force
}

# 4. Build the consumers
$pattern = '^\s*(?<file>.*?)(\((?<line>\d+),(?<col>\d+)\))?\s*:\s*(?<severity>warning|error) (?<id>[A-Z]+\d+)\s*:\s*(?<message>.*)\[(?<project>[^\[\]]+)\]\s*$'
function Build-Consumer([string] $consumer) {
  Write-Step "Build samples/$consumer against version $version"
  $savedPackages = $env:NUGET_PACKAGES
  try {
    $env:NUGET_PACKAGES = $consumerPackages
    $output = dotnet build (Join-Path $root "samples/$consumer/$consumer.slnx") "-p:SagaroRulesVersion=$version" --disable-build-servers -tl:off -clp:NoSummary 2>&1 | ForEach-Object { "$_" }
    $exit = $LASTEXITCODE
  } finally { $env:NUGET_PACKAGES = $savedPackages }
  if ($exit -ne 0) { $output | Write-Host }
  $diagnostics = $output | ForEach-Object {
    if ($_ -match $pattern) {
      [pscustomobject]@{ Id = $Matches.id; Severity = $Matches.severity; Message = $Matches.message.Trim(); Project = [IO.Path]::GetFileNameWithoutExtension($Matches.project.Trim()) }
    }
  } | Sort-Object Id, Project, Message -Unique
  $diagnostics | ForEach-Object { Write-Host "  $($_.Project): $($_.Severity) $($_.Id): $($_.Message)" }
  $output | Where-Object { $_ -match 'SagaroCompiler:' } | Select-Object -First 1 | ForEach-Object { Write-Host "  $($_.Trim())" }

  Assert-That ($exit -eq 0) "$consumer builds"
  foreach ($id in 'SR9999', 'CS8032', 'CS8033', 'CS9057', 'AD0001') {
    Assert-That (@($diagnostics | Where-Object Id -eq $id).Count -eq 0) "no $id in $consumer (invalid rule file / analyzer failed to load or threw)"
  }
  [pscustomobject]@{ Output = $output; Diagnostics = @($diagnostics) }
}

# 5. Assertions
$build = Build-Consumer 'PackageConsumer'
function Find-Diagnostic([string] $id, [string] $project) { @($build.Diagnostics | Where-Object { $_.Id -eq $id -and (-not $project -or $_.Project -eq $project) }) }
foreach ($project in 'Contoso.Billing', 'Contoso.Shipping', 'Contoso.Roslyn48') {
  Assert-That (@(Find-Diagnostic 'SR0100' $project).Count -eq 1) "repo rule SR0100 reported in $project"
}
Assert-That (@(Find-Diagnostic 'SR0101' 'Contoso.Billing' | Where-Object Message -like '*IAuditLog*').Count -eq 1) 'project rule SR0101 overrides the repo rule in Contoso.Billing'
Assert-That (@(Find-Diagnostic 'SR0101' 'Contoso.Shipping' | Where-Object Message -like '*ILogger*').Count -eq 1) 'repo rule SR0101 still applies in Contoso.Shipping'
Assert-That ((@(Find-Diagnostic 'SR0102' '' | ForEach-Object Project) -join ',') -eq 'Contoso.Billing') 'project-only rule SR0102 reported only in Contoso.Billing'
$compiler = @($build.Output | Where-Object { $_ -match 'SagaroCompiler:' })
Assert-That ($compiler.Count -eq 1 -and $compiler[0] -match 'microsoft\.net\.compilers\.toolset' -and $compiler[0] -match '4\.8\.0') 'Contoso.Roslyn48 was compiled by the Roslyn 4.8 compiler'

$build = Build-Consumer 'EssentialsConsumer'
$on = 'SR5000,SR5010,SR5011,SR5020'
$essentials = [ordered]@{
  'Contoso.Pricing' = $on, 'the rules that are on (.NET Standard 2.0)'
  'Contoso.Legacy' = $on, 'the rules that are on (.NET Framework)'
  'Contoso.Till' = "$on,SR5030", 'the console rule too, which it switches on'
  'Contoso.Pricing.Tests' = '', 'nothing: test code is left out'
}
foreach ($entry in $essentials.GetEnumerator()) {
  $ids = @($build.Diagnostics | Where-Object { $_.Project -eq $entry.Key -and $_.Id -like 'SR*' } | ForEach-Object Id) -join ','
  Assert-That ($ids -eq $entry.Value[0]) "$($entry.Key) gets $($entry.Value[1])"
}

if ($failures.Count -gt 0) {
  Write-Host "`n$($failures.Count) check(s) failed." -ForegroundColor Red
  exit 1
}
Write-Host "`nSagaro.Rules and Sagaro.Rules.Essentials $version verified: $packages" -ForegroundColor Green
