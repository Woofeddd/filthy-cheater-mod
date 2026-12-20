# Builds the Waypoint release asset filthy-cheater-mod-<version>.zip (+ .sha256) for the GitHub release tagged
# filthy-cheater-mod-v<version>. Zip layout as Waypoint installs it (mod.json nativeClient): server DLL and mod.json at the
# root, the LECE client DLL at the root too (Waypoint puts it into Client\Mods\filthy-cheater-mod\; a client\ folder would
# be the default payloadDir, where a DLL fails validation), client-settings.json beside the server DLL (the mod copies it
# into the client folder at load, Waypoint writes no client settings.json).
#   -LocalExileRoot <folder>   the LocalExile folder to compile against (its app\GameServer.*.dll and game.dll)
#   -Out <folder>              where the zip goes (default: <repo>\release)
param(
    [Parameter(Mandatory = $true)][string]$LocalExileRoot,
    [string]$Out
)
$ErrorActionPreference = 'Stop'
function Check([string]$what) { if ($LASTEXITCODE -ne 0) { throw "$what failed (exit $LASTEXITCODE)" } }

$repo = Resolve-Path (Join-Path $PSScriptRoot '..')
$mod = Get-Content (Join-Path $repo 'mods\filthy-cheater-mod\mod.json') -Raw | ConvertFrom-Json
$row = (Get-Content (Join-Path $repo 'mods.json') -Raw | ConvertFrom-Json).mods | Where-Object id -eq $mod.id
if ($row.version -ne $mod.version) { throw "mods.json has $($row.version), mod.json $($mod.version)" }
if (-not $Out) { $Out = Join-Path $repo 'release' }
$Out = [IO.Path]::GetFullPath($Out)
$stage = Join-Path $Out "stage\filthy-cheater-mod-$($mod.version)\"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null

dotnet build (Join-Path $repo 'mods\filthy-cheater-mod') -c Release -nologo -v q "-p:LocalExileRoot=$LocalExileRoot" "-p:ModOutput=$stage" | Out-Host
Check 'build'
$client = Join-Path $stage 'filthy-cheater-mod.Client.dll'
if (-not (Test-Path $client)) { throw "no client DLL: build with the LECE SDK (-p:LeceSdk=<path> or Directory.Build.props)" }

$zip = Join-Path $Out "filthy-cheater-mod-$($mod.version).zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
# Windows' own tar (bsdtar) writes standard zip paths (/); PowerShell 5.1's Compress-Archive writes "\".
& "$env:SystemRoot\System32\tar.exe" -a -c -f $zip -C $stage filthy-cheater-mod.dll mod.json client-settings.json filthy-cheater-mod.Client.dll
Check 'zip'
$sha = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$sha  filthy-cheater-mod-$($mod.version).zip" | Set-Content -Encoding ascii "$zip.sha256"
Write-Host "built $zip, sha256 $sha"
