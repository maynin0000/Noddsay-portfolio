<#
Builds the Windows installer from the Unity output (S15P31A206-264).
Run after noddsay > Build Windows. Prints the file, version, SHA-256 and size to register in client_releases.

  powershell -ExecutionPolicy Bypass -File unity\installer\build-installer.ps1         # release build (production API only)
  powershell -ExecutionPolicy Bypass -File unity\installer\build-installer.ps1 -Test   # local update test builds

Guide: docs/development/client-installer-update.md
#>
param([switch]$Test)
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$production = 'https://k15a206.p.ssafy.io/api/v1'
$source = Join-Path $root 'Builds\Windows'
$infoPath = Join-Path $root 'Builds\build-info.json'
$iss = Join-Path $PSScriptRoot 'noddsay.iss'
$output = Join-Path $root 'Builds\Installer'

if (-not (Test-Path (Join-Path $source 'noddsay.exe'))) { throw "No game build in $source. Run noddsay > Build Windows first." }
if (-not (Test-Path $infoPath)) { throw "Missing $infoPath. Build again with noddsay > Build Windows, which writes it." }
$info = Get-Content $infoPath -Raw -Encoding UTF8 | ConvertFrom-Json
# build-info.json is written after the player build; a newer exe means the game was rebuilt another way (e.g. the
# Build Profiles window), so this file may describe an older build.
if ((Get-Item (Join-Path $source 'noddsay.exe')).LastWriteTimeUtc -gt ([DateTimeOffset]$info.builtAt).UtcDateTime) {
  throw "Builds\Windows is newer than build-info.json. Build again with noddsay > Build Windows."
}

$settings = Get-Content (Join-Path $root 'ProjectSettings\ProjectSettings.asset') -Encoding UTF8
$bundle = ($settings | Select-String '^\s*bundleVersion:\s*(\S+)\s*$' | Select-Object -First 1).Matches[0].Groups[1].Value
# The server accepts only x.y.z, and the game compares this exact string with the registered version.
if ($info.version -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') { throw "Build version '$($info.version)' is not x.y.z without leading zeros." }
if ($info.version -ne $bundle) { throw "Build version $($info.version) differs from bundleVersion $bundle in ProjectSettings. Build again." }
if ($info.apiBaseUrl -ne $production -and -not $Test) {
  throw "This build uses $($info.apiBaseUrl), not $production. Restore Assets/_Project/Resources/noddsay-api.json and build again (-Test is for local update tests only)."
}

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") |
  Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 is not installed. Install it with: winget install --id JRSoftware.InnoSetup -e --scope user' }

New-Item -ItemType Directory -Force $output | Out-Null
# ISCC resolves relative paths against the .iss folder, so pass absolute ones.
& $iscc /Q "/DAppVersion=$($info.version)" "/DSourceDir=$((Resolve-Path $source).Path)" "/O$((Resolve-Path $output).Path)" $iss
if ($LASTEXITCODE -ne 0) { throw "ISCC failed with exit code $LASTEXITCODE." }

$file = Join-Path $output "noddsay-setup-$($info.version).exe"
$item = Get-Item $file
"file     $($item.FullName)"
"version  $($info.version)"
"sha256   $((Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant())"
"size     $($item.Length)"
"api      $($info.apiBaseUrl)"
"commit   $($info.commit)"
if ($Test) { 'TEST BUILD: do not register this file in production.' }
