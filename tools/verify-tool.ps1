#!/usr/bin/env pwsh
<#
.SYNOPSIS
  Proves the packed sagaro-rules tool in a clean project: installs it from a tool manifest, baselines the project's
  Sagaro.Rules.Essentials findings, and checks that dotnet build then reports only a new one.

.DESCRIPTION
  tools/build-release.ps1 runs this. The project is in a temp folder, with its own package cache, user store and
  .NET CLI home, and its only package source is -Packages, so nothing installed on this machine can stand in for the
  packages being released, and nothing is left behind.

.EXAMPLE
  ./tools/verify-tool.ps1 -Packages artifacts/packages -Version 0.2.0
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory)] [string] $Packages,
  [Parameter(Mandatory)] [string] $Version
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$Packages = (Resolve-Path $Packages).Path
$work = Join-Path ([IO.Path]::GetTempPath()) "sagaro-tool-$([guid]::NewGuid().ToString('n'))"
New-Item -ItemType Directory $work | Out-Null
$saved = @{}
foreach ($name in 'NUGET_PACKAGES', 'SAGARO_HOME', 'DOTNET_CLI_HOME', 'DOTNET_ADD_GLOBAL_TOOLS_TO_PATH', 'DOTNET_GENERATE_ASPNET_CERTIFICATE') { $saved[$name] = [Environment]::GetEnvironmentVariable($name) }

function Invoke-Checked([scriptblock] $command) {
  $output = & $command 2>&1 | ForEach-Object { "$_" }
  if ($LASTEXITCODE -ne 0) { $output | Out-Host; throw "failed ($LASTEXITCODE): $command" }
  $output
}
# The ids dotnet build reports, sorted.
function Get-BuildFindings {
  $output = Invoke-Checked { dotnet build --no-incremental --disable-build-servers -tl:off }
  @($output | Select-String 'warning (SR\d+)' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Sort-Object -Unique) -join ','
}
function Assert-Findings([string] $expected, [string] $when) {
  $actual = Get-BuildFindings
  if ($actual -ne $expected) { throw "dotnet build $when reported '$actual', expected '$expected'" }
  Write-Host "  ok   dotnet build $when reports: $(if ($actual) { $actual } else { 'nothing' })" -ForegroundColor Green
}

Push-Location $work
try {
  $env:NUGET_PACKAGES = Join-Path $work 'cache'
  $env:SAGARO_HOME = Join-Path $work 'store/.sagaro'
  # dotnet remembers where a tool version was installed, by default in the user's profile. That entry would outlive $work,
  # and the next run of the same version would look for the tool in the deleted folder.
  $env:DOTNET_CLI_HOME = Join-Path $work 'cli-home'
  # What the first command in a new CLI home would otherwise do to the machine.
  $env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
  $env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
  Set-Content nuget.config "<configuration><packageSources><clear /><add key=`"local`" value=`"$Packages`" /></packageSources></configuration>"
  Set-Content App.csproj @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
  <ItemGroup>
    <Compile Remove="cache/**;store/**;cli-home/**" />
    <PackageReference Include="Sagaro.Rules" Version="$Version" PrivateAssets="all" />
    <PackageReference Include="Sagaro.Rules.Essentials" Version="$Version" PrivateAssets="all" />
  </ItemGroup>
</Project>
"@
  Set-Content Old.cs @'
public class Old
{
    public DateTime Now() => DateTime.UtcNow;
    public void Wait(Task task) { Thread.Sleep(5); task.Wait(); }
    public HttpClient Client() => new HttpClient { Timeout = TimeSpan.FromSeconds(1) };
}
'@
  Invoke-Checked { git init -q . } | Out-Null
  Invoke-Checked { dotnet new tool-manifest } | Out-Null
  Invoke-Checked { dotnet tool install Sagaro.Rules.Cli --version $Version } | Out-Null
  Write-Host "  ok   sagaro-rules $Version installs from a tool manifest" -ForegroundColor Green

  Assert-Findings 'SR5000,SR5010,SR5011,SR5020' 'before the baseline'
  Invoke-Checked { dotnet sagaro-rules baseline --all } | ForEach-Object { Write-Host "       $_" }
  Assert-Findings '' 'after the baseline'
  Set-Content New.cs 'public class New { public DateTime Now() => DateTime.UtcNow; }'
  Assert-Findings 'SR5000' 'after new code'
} finally {
  Pop-Location
  # Set-Item with $null removes the variable. SetEnvironmentVariable would get '' instead, and an empty DOTNET_CLI_HOME
  # makes later restores look for packages in a relative .nuget folder.
  foreach ($name in $saved.Keys) { Set-Item "env:$name" $saved[$name] }
  try { Remove-Item -Recurse -Force $work } catch { Write-Host "  left $work behind: $_" }
}
