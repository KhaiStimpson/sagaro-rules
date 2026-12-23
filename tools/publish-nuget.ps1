#!/usr/bin/env pwsh
<#
.SYNOPSIS
  Pushes the Sagaro.Rules, Sagaro.Rules.Essentials and Sagaro.Rules.Cli packages of a release to NuGet.org, and waits until NuGet.org serves
  exactly those files. Safe to run again after any failure.

.DESCRIPTION
  Only the release workflow (.github/workflows/release.yml) runs this, on the files its build job made. It never builds.
  A version on NuGet.org can't be replaced or deleted, so:

  1. Checks the files against SHA256SUMS.txt.
  2. Looks up all versions first. One that is already there with the same content is skipped. One with different content
     stops the script before anything is pushed.
  3. Pushes the rest, Sagaro.Rules first: the others are no use without it.
  4. Waits until all can be downloaded, and compares them with the files.

  Not --skip-duplicate: NuGet.org answers 409 both for a version it already has (pushed by an earlier run and still being
  validated, so fine) and for an id under a prefix someone else has reserved, and that option hides which.

  NuGet.org adds its signature to a package, so the comparison is per file inside it, without the signature.

.EXAMPLE
  $env:NUGET_API_KEY = '<short-lived key>'; ./tools/publish-nuget.ps1 -Dir dist/release -Version 0.2.0
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory)] [string] $Dir,
  [Parameter(Mandatory)] [string] $Version,
  [string] $Source = 'https://api.nuget.org/v3/index.json',
  # NuGet.org validates and indexes a new version before it serves it: usually under 15 minutes.
  [int] $TimeoutMinutes = 45,
  [int] $PollSeconds = 30
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.IO.Compression.FileSystem

if (-not $env:NUGET_API_KEY) { throw 'NUGET_API_KEY is not set' }

# 1. The files the build job made, unchanged
$sums = @{}
foreach ($line in Get-Content (Join-Path $Dir 'SHA256SUMS.txt')) {
  $hash, $name = $line -split '  ', 2
  $sums[$name] = $hash
}
$packages = foreach ($id in 'Sagaro.Rules', 'Sagaro.Rules.Essentials', 'Sagaro.Rules.Cli') {
  $name = "$id.$Version.nupkg"
  $path = (Resolve-Path (Join-Path $Dir $name)).Path
  if (-not $sums.ContainsKey($name)) { throw "SHA256SUMS.txt has no $name" }
  if ((Get-FileHash $path -Algorithm SHA256).Hash -ne $sums[$name]) { throw "$name doesn't match SHA256SUMS.txt" }
  [pscustomobject]@{ Id = $id; Name = $name; Path = $path }
}

$index = Invoke-RestMethod $Source -MaximumRetryCount 5 -RetryIntervalSec 5
$flat = @($index.resources | Where-Object '@type' -EQ 'PackageBaseAddress/3.0.0')[0].'@id'.TrimEnd('/')
$scratch = Join-Path ([IO.Path]::GetTempPath()) "sagaro-publish-$([guid]::NewGuid().ToString('n'))"
New-Item -ItemType Directory $scratch | Out-Null

function Get-ContentHashes([string] $nupkg) {
  $zip = [IO.Compression.ZipFile]::OpenRead($nupkg)
  try {
    # NuGet.org's signature, and the packaging metadata whose names and ids change with every pack.
    $zip.Entries | Where-Object { $_.FullName -notin '.signature.p7s', '[Content_Types].xml', '_rels/.rels' -and $_.FullName -notlike 'package/services/metadata/*' } | ForEach-Object {
      $stream = $_.Open()
      try { "$($_.FullName) $((Get-FileHash -InputStream $stream -Algorithm SHA256).Hash)" } finally { $stream.Dispose() }
    } | Sort-Object
  } finally { $zip.Dispose() }
}

# 'missing', 'same', 'different', or 'unknown' when the feed doesn't answer properly
function Get-FeedState($package) {
  $lowerId = $package.Id.ToLowerInvariant()
  $lowerVersion = $Version.ToLowerInvariant()
  $copy = Join-Path $scratch $package.Name
  $response = try { Invoke-WebRequest "$flat/$lowerId/$lowerVersion/$lowerId.$lowerVersion.nupkg" -OutFile $copy -PassThru -SkipHttpErrorCheck -TimeoutSec 100 } catch { $null }
  if (-not $response -or $response.StatusCode -notin 200, 404) { return 'unknown' }
  if ($response.StatusCode -eq 404) { return 'missing' }
  if (Compare-Object @(Get-ContentHashes $package.Path) @(Get-ContentHashes $copy)) { 'different' } else { 'same' }
}

try {
  # 2. All, before pushing any
  foreach ($package in $packages) {
    $package | Add-Member State (Get-FeedState $package)
    Write-Host "$($package.Name): $($package.State) on the feed"
  }
  if ($packages | Where-Object State -EQ 'unknown') { throw "$flat didn't answer properly. Nothing was pushed: run this job again later." }
  $different = @($packages | Where-Object State -EQ 'different')
  if ($different) {
    throw "The feed already has $($different.Name -join ', ') with different content. A version can't be replaced: release a new patch version."
  }

  # 3. Push
  $pushArgs = @()
  if ($Source -like 'http://localhost*') { $pushArgs = @('--allow-insecure-connections') } # a stand-in feed, to try this script
  foreach ($package in $packages | Where-Object State -EQ 'missing') {
    Write-Host "Pushing $($package.Name)"
    dotnet nuget push $package.Path --source $Source --api-key $env:NUGET_API_KEY @pushArgs 2>&1 | ForEach-Object { "$_" } | Tee-Object -Variable output | Out-Host
    if ($LASTEXITCODE -eq 0) { continue }
    $text = $output -join "`n"
    if ($text -notmatch '\b409\b' -or $text -match 'reserved') { throw "Pushing $($package.Name) failed: see the output above" }
    Write-Host "NuGet.org answered 409: an earlier run probably pushed $($package.Name). Checking that it is the same file."
  }

  # 4. Wait for all, and compare
  $deadline = [DateTime]::UtcNow.AddMinutes($TimeoutMinutes)
  foreach ($package in $packages) {
    while (($state = Get-FeedState $package) -in 'missing', 'unknown') {
      if ([DateTime]::UtcNow -ge $deadline) {
        throw "The feed doesn't serve $($package.Name) after $TimeoutMinutes minutes. NuGet.org may still be validating it: check its page, and run this job again later."
      }
      Write-Host "Waiting for $($package.Name)"
      Start-Sleep -Seconds $PollSeconds
    }
    if ($state -ne 'same') { throw "The feed serves $($package.Name) with different content than this release built." }
    Write-Host "$($package.Name): on the feed, with the content this release built" -ForegroundColor Green
  }
} finally {
  Remove-Item -Recurse -Force $scratch
}
