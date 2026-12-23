#!/usr/bin/env pwsh
<#
.SYNOPSIS
  Builds every file a GitHub release of Sagaro Rules attaches, and its release notes.

.DESCRIPTION
  The release workflow (.github/workflows/release.yml) runs this; run it locally to check a release before tagging.
  Windows only: the Visual Studio extension needs Visual Studio 2026 (or Build Tools) MSBuild.

  1. Checks every version that ships equals VersionPrefix (Directory.Build.props): the VS Code and Visual Studio
     manifests, the Visual Studio extension's build, and the Claude Code plugin's plugin.json and marketplace.json.
  2. ./tools/pack-and-verify.ps1: packs Sagaro.Rules and Sagaro.Rules.Essentials and proves them from clean consumers.
  3. Packs the sagaro-rules .NET tool (Sagaro.Rules.Cli), and ./tools/verify-tool.ps1 proves it in a clean project.
  4. Publishes the server both extensions bundle (artifacts/server).
  5. Packages the VS Code extension and builds the Visual Studio extension, each with the server bundled.
  6. Copies them, with versioned names, to -OutDir, writes SHA256SUMS.txt there, and writes the CHANGELOG section for
     the version to -NotesPath.

.EXAMPLE
  ./tools/build-release.ps1
  ./tools/build-release.ps1 -VersionSuffix preview.1
#>
[CmdletBinding()]
param(
  # Prerelease label, e.g. preview.1 -> 0.2.0-preview.1. Empty builds the release version from Directory.Build.props.
  [string] $VersionSuffix = '',
  [string] $OutDir = '',
  [string] $NotesPath = ''
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $root 'artifacts/release' }
if (-not $NotesPath) { $NotesPath = Join-Path $root 'artifacts/release-notes.md' }
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
# As in CI, also when run locally: source paths in the DLLs and symbols are /_/..., not this machine's folders.
$env:ContinuousIntegrationBuild = 'true'

function Write-Step([string] $text) { Write-Host "==> $text" -ForegroundColor Cyan }
function Invoke-Native([scriptblock] $command) {
  & $command
  if ($LASTEXITCODE -ne 0) { throw "failed ($LASTEXITCODE): $command" }
}

# 1. Versions
Write-Step 'Versions'
[xml] $props = Get-Content (Join-Path $root 'Directory.Build.props') -Raw
$prefix = @($props.Project.PropertyGroup | ForEach-Object { $_['VersionPrefix'] } | Where-Object { $_ })[0].InnerText.Trim()
$version = if ($VersionSuffix) { "$prefix-$VersionSuffix" } else { $prefix }
[xml] $vsManifest = Get-Content (Join-Path $root 'extensions/vs/src/Sagaro.Rules.VisualStudio/source.extension.vsixmanifest') -Raw
[xml] $vsProps = Get-Content (Join-Path $root 'extensions/vs/Directory.Build.props') -Raw
$shipped = [ordered]@{
  'extensions/vscode/package.json'                     = (Get-Content (Join-Path $root 'extensions/vscode/package.json') -Raw | ConvertFrom-Json).version
  'extensions/vs/.../source.extension.vsixmanifest'    = $vsManifest.PackageManifest.Metadata.Identity.Version
  'extensions/claude/.claude-plugin/plugin.json'       = (Get-Content (Join-Path $root 'extensions/claude/.claude-plugin/plugin.json') -Raw | ConvertFrom-Json).version
  'extensions/vs/Directory.Build.props'                = $vsProps.SelectSingleNode('//VersionPrefix').InnerText.Trim()
  '.claude-plugin/marketplace.json'                    = @((Get-Content (Join-Path $root '.claude-plugin/marketplace.json') -Raw | ConvertFrom-Json).plugins | ForEach-Object version)[0]
}
foreach ($entry in $shipped.GetEnumerator()) {
  if ($entry.Value -ne $prefix) { throw "$($entry.Key) has version $($entry.Value), but VersionPrefix is $prefix" }
  Write-Host "  $($entry.Key): $($entry.Value)"
}
Write-Host "  release version: $version"
$suffixArgs = @()
if ($VersionSuffix) { $suffixArgs = @("-p:VersionSuffix=$VersionSuffix") }

# 2. The packages, verified from clean consumers
Write-Step 'Pack and verify Sagaro.Rules and Sagaro.Rules.Essentials'
$packArgs = @{}
if ($VersionSuffix) { $packArgs.VersionSuffix = $VersionSuffix }
& (Join-Path $PSScriptRoot 'pack-and-verify.ps1') @packArgs
if ($LASTEXITCODE -ne 0) { throw "pack-and-verify failed ($LASTEXITCODE)" }

# 3. The CLI (.NET tool)
Write-Step 'Pack the sagaro-rules tool'
$packages = Join-Path $root 'artifacts/packages'
Invoke-Native { dotnet pack (Join-Path $root 'src/Sagaro.Rules.Cli') -c Release -o $packages @suffixArgs --disable-build-servers -tl:off }
& (Join-Path $PSScriptRoot 'verify-tool.ps1') -Packages $packages -Version $version

# 4. The bundled server
Write-Step 'Publish the server the extensions bundle'
Invoke-Native { dotnet publish (Join-Path $root 'src/Sagaro.Rules.Cli') -c Release -p:PublishProfile=server --disable-build-servers -tl:off }
if (-not (Test-Path (Join-Path $root 'artifacts/server/sagaro-rules.dll'))) { throw 'artifacts/server/sagaro-rules.dll is missing' }

# 5a. VS Code extension (npm run package fails without the server)
Write-Step 'Package the VS Code extension'
$vscode = Join-Path $root 'extensions/vscode'
$vscodeVsix = Join-Path $vscode 'sagaro-rules-vscode.vsix'
Push-Location $vscode
try {
  Invoke-Native { npm ci --no-audit --no-fund }
  Invoke-Native { npm run package -- --out $vscodeVsix }
} finally { Pop-Location }

# 5b. Visual Studio extension
Write-Step 'Build the Visual Studio extension'
$msbuild = Get-Command msbuild -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1
if (-not $msbuild) {
  $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
  if (Test-Path $vswhere) {
    $msbuild = & $vswhere -latest -prerelease -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
  }
}
if (-not $msbuild) { throw 'MSBuild not found: install Visual Studio 2026 or its Build Tools with the extension development workload' }
$vsSolution = Join-Path $root 'extensions/vs/Sagaro.Rules.VisualStudio.sln'
Invoke-Native { & $msbuild $vsSolution /restore /m /nologo /v:minimal /p:Configuration=Release /p:DeployExtension=false /p:RequireBundledServer=true /p:TreatWarningsAsErrors=true }
$vsVsix = Join-Path $root 'extensions/vs/src/Sagaro.Rules.VisualStudio/bin/Release/net48/Sagaro.Rules.VisualStudio.vsix'
if (-not (Test-Path $vsVsix)) { throw "Expected $vsVsix" }

# 6. Collect, checksum, notes
Write-Step "Collect the release files in $OutDir"
if (Test-Path $OutDir) { Remove-Item -Recurse -Force $OutDir }
New-Item -ItemType Directory -Force $OutDir | Out-Null
$files = [ordered]@{
  (Join-Path $packages "Sagaro.Rules.$version.nupkg")     = "Sagaro.Rules.$version.nupkg"
  (Join-Path $packages "Sagaro.Rules.Essentials.$version.nupkg") = "Sagaro.Rules.Essentials.$version.nupkg"
  (Join-Path $packages "Sagaro.Rules.Cli.$version.nupkg") = "Sagaro.Rules.Cli.$version.nupkg"
  $vscodeVsix                                              = "sagaro-rules-vscode-$version.vsix"
  $vsVsix                                                  = "Sagaro.Rules.VisualStudio-$version.vsix"
}
foreach ($entry in $files.GetEnumerator()) {
  if (-not (Test-Path $entry.Key)) { throw "Expected $($entry.Key)" }
  Copy-Item $entry.Key (Join-Path $OutDir $entry.Value)
}

# Both VSIXs must carry the server (a VSIX without it installs but can't start), and every file the licence and the
# third-party notices (the Sagaro.Rules and Essentials packages bundle no third-party code).
Add-Type -AssemblyName System.IO.Compression.FileSystem
function Get-Entries([string] $file) {
  $zip = [System.IO.Compression.ZipFile]::OpenRead((Join-Path $OutDir $file))
  try { return @($zip.Entries | ForEach-Object FullName) } finally { $zip.Dispose() }
}
$required = [ordered]@{
  "sagaro-rules-vscode-$version.vsix"       = 'extension/server/sagaro-rules.dll', 'extension/LICENSE*', 'extension/THIRD-PARTY-NOTICES.md'
  "Sagaro.Rules.VisualStudio-$version.vsix" = 'server/sagaro-rules.dll', 'Resources/LICENSE.txt', 'Resources/THIRD-PARTY-NOTICES.md'
  "Sagaro.Rules.Cli.$version.nupkg"         = 'LICENSE', 'THIRD-PARTY-NOTICES.md'
}
foreach ($entry in $required.GetEnumerator()) {
  $entries = Get-Entries $entry.Key
  foreach ($pattern in $entry.Value) {
    if (-not @($entries | Where-Object { $_ -like $pattern }).Count) { throw "$($entry.Key) has no $pattern" }
  }
  Write-Host "  $($entry.Key): $($entry.Value -join ', ')"
}
# The VSIX's licence is a committed copy (VSSDK needs Resources\LICENSE.txt); it must match the repo's.
$vsLicense = Join-Path $root 'extensions/vs/src/Sagaro.Rules.VisualStudio/Resources/LICENSE.txt'
if ((Get-Content $vsLicense -Raw).Replace("`r", '') -ne (Get-Content (Join-Path $root 'LICENSE') -Raw).Replace("`r", '')) {
  throw "$vsLicense differs from LICENSE: copy LICENSE over it"
}
foreach ($id in 'Sagaro.Rules', 'Sagaro.Rules.Essentials', 'Sagaro.Rules.Cli') {
  $zip = [System.IO.Compression.ZipFile]::OpenRead((Join-Path $OutDir "$id.$version.nupkg"))
  try { $nuspec = [IO.StreamReader]::new(($zip.Entries | Where-Object FullName -EQ "$id.nuspec").Open()).ReadToEnd() } finally { $zip.Dispose() }
  foreach ($element in '<license type="expression">MIT</license>', '<readme>README.md</readme>', '<icon>icon.png</icon>', '<projectUrl>https://', '<releaseNotes>') {
    if (-not $nuspec.Contains($element)) { throw "$id.$version.nupkg has no $element" }
  }
  if ($nuspec -match '\]\((?!https?:|#|mailto:)') { throw "$id.$version.nupkg has a relative link in its release notes" }
  Write-Host "  $id.$version.nupkg: MIT, readme, icon, project link, release notes"
}

# Our DLLs name no folder of the machine that built them, and carry their symbols with a link to the source.
foreach ($id in 'Sagaro.Rules', 'Sagaro.Rules.Cli') {
  $zip = [System.IO.Compression.ZipFile]::OpenRead((Join-Path $OutDir "$id.$version.nupkg"))
  try {
    foreach ($entry in $zip.Entries | Where-Object Name -Match '^sagaro[.-]rules.*\.dll$') {
      $bytes = [IO.MemoryStream]::new()
      $stream = $entry.Open()
      try { $stream.CopyTo($bytes) } finally { $stream.Dispose() }
      $bytes.Position = 0
      $pe = [System.Reflection.PortableExecutable.PEReader]::new($bytes)
      $debug = $pe.ReadDebugDirectory()
      $embedded = @($debug | Where-Object Type -EQ 'EmbeddedPortablePdb')
      if (-not $embedded) { throw "$($entry.FullName) has no embedded symbols" }
      $reader = $pe.ReadEmbeddedPortablePdbDebugDirectoryData($embedded[0]).GetMetadataReader()
      $paths = @($reader.Documents | ForEach-Object { $reader.GetString($reader.GetDocument($_).Name) }) + @($debug | Where-Object Type -EQ 'CodeView' | ForEach-Object { $pe.ReadCodeViewDebugDirectoryData($_).Path })
      $local = @($paths | Where-Object { [IO.Path]::IsPathRooted($_) -and $_ -notlike '/_*' })
      if ($local) { throw "$($entry.FullName) names local paths: $($local[0])" }
      $sourceLink = @($reader.CustomDebugInformation | ForEach-Object { $reader.GetCustomDebugInformation($_) } | Where-Object { $reader.GetGuid($_.Kind) -eq 'cc110556-a091-4d38-9fec-25ab9a351a6a' })
      if (-not $sourceLink) { throw "$($entry.FullName) has no source link" }
      Write-Host "  $id $($entry.FullName): symbols with source link, no local paths ($($paths.Count) checked)"
    }
  } finally { $zip.Dispose() }
}

$sums = Get-ChildItem $OutDir -File | Sort-Object Name | ForEach-Object {
  "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($_.Name)"
}
# LF line endings, so `sha256sum -c SHA256SUMS.txt` works on Linux and macOS too.
[IO.File]::WriteAllText((Join-Path $OutDir 'SHA256SUMS.txt'), (($sums -join "`n") + "`n"))

# Notes: the CHANGELOG section for VersionPrefix (a prerelease of 0.2.0 uses 0.2.0's section, else Unreleased).
$changelog = Get-Content (Join-Path $root 'CHANGELOG.md')
function Get-Section([string] $name) {
  $start = -1
  for ($i = 0; $i -lt $changelog.Count; $i++) {
    if ($start -lt 0) { if ($changelog[$i] -match "^## \[$([regex]::Escape($name))\]") { $start = $i + 1 } }
    elseif ($changelog[$i] -match '^## \[' -or $changelog[$i] -match '^\[[^\]]+\]: ') { return ($changelog[$start..($i - 1)] -join "`n").Trim() }
  }
  if ($start -ge 0) { return ($changelog[$start..($changelog.Count - 1)] -join "`n").Trim() }
  return $null
}
$section = Get-Section $prefix
if (-not $section -and $VersionSuffix) { $section = Get-Section 'Unreleased' }
if (-not $section) { throw "CHANGELOG.md has no section for $prefix" }
# Relative links (docs/cli.md) don't resolve on a release page; point them at the tag.
$section = [regex]::Replace($section, '\]\((?!https?:|#|mailto:)([^)\s]+)\)', "](https://github.com/KhaiStimpson/sagaro-rules/blob/v$version/`$1)")
$install = if ($VersionSuffix) {
  "a prerelease isn't on NuGet.org or the Marketplaces"
} else {
  "``Sagaro.Rules``, ``Sagaro.Rules.Essentials`` and ``Sagaro.Rules.Cli`` are [on NuGet.org](https://www.nuget.org/packages/Sagaro.Rules/$version); both extensions are the files below"
}
$notes = @"
$section

---

**Install** ($install): see [Install](https://github.com/KhaiStimpson/sagaro-rules#install). ``SHA256SUMS.txt`` lists each file's checksum.
"@
New-Item -ItemType Directory -Force (Split-Path -Parent $NotesPath) | Out-Null
$notes | Set-Content $NotesPath -Encoding utf8NoBOM

Get-ChildItem $OutDir -File | Sort-Object Name | ForEach-Object { Write-Host ("  {0,-48} {1,12:N0} bytes" -f $_.Name, $_.Length) }
Write-Host "  notes: $NotesPath"
if ($env:GITHUB_OUTPUT) {
  "version=$version" >> $env:GITHUB_OUTPUT
  "dir=$OutDir" >> $env:GITHUB_OUTPUT
  "notes=$NotesPath" >> $env:GITHUB_OUTPUT
}
Write-Host "`nSagaro Rules $version release files are in $OutDir" -ForegroundColor Green
