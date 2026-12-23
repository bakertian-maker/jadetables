<#
.SYNOPSIS
    Installs a Jade Tables release on the server, keeping the previous version so it can be put back.

.DESCRIPTION
    Run on the server in an administrator PowerShell:
        powershell -ExecutionPolicy Bypass -File install-release.ps1 -Zip C:\Deploy\jadetables-20261111-1200-abc1234.zip

    Without -Zip it installs the newest jadetables-*.zip in the script's folder. To install a published
    folder instead of a zip, use -Folder C:\Deploy\iis.

    What it does:
      1. Copies the current site to <BackupRoot>\site-<date> (the last 5 are kept).
      2. Tells the site an update is coming (update-pending.json): players see a notice, no new games start,
         and the script waits until nobody is playing, for at most -MaxWait minutes.
      3. Puts app_offline.htm in the site folder: IIS stops the app and shows a short "back in a moment" page.
         If the old process doesn't let go of the files, the script ends it (only this site's application pool).
      4. Copies the new files over the site (logs and app_offline.htm are left alone).
      5. Removes app_offline.htm, so the site starts again, and checks that the home page answers.
    If the check fails, it tells you how to roll back:
        powershell -ExecutionPolicy Bypass -File install-release.ps1 -Rollback

    Note: rooms are kept in memory, so games still in progress after -MaxWait minutes end when the site restarts.

.PARAMETER Zip
    The release zip made by build-release.ps1.

.PARAMETER Folder
    A published folder to install instead of a zip (the one with GameWeb.dll in it).

.PARAMETER MaxWait
    The most minutes to wait for games to finish. Default 15.

.PARAMETER Now
    Don't wait for games to finish: they end at once.

.PARAMETER AppPool
    The site's application pool in IIS. Default JadeTables.

.PARAMETER Site
    The site's folder in IIS. Default C:\Websites\JadeTables.

.PARAMETER BackupRoot
    Where copies of previous versions are kept. Default C:\Websites\_releases.

.PARAMETER Url
    Address to check after installing. Default https://www.jadetables.com/.

.PARAMETER NoCheck
    Don't check the site afterwards (e.g. when trying the script on a copy).

.PARAMETER Rollback
    Put back the most recent copy from BackupRoot instead of installing. Doesn't wait for games.
#>
[CmdletBinding()]
param(
    [string]$Zip,
    [string]$Folder,
    [string]$Site = 'C:\Websites\JadeTables',
    [string]$BackupRoot = 'C:\Websites\_releases',
    [string]$Url = 'https://www.jadetables.com/',
    [string]$AppPool = 'JadeTables',
    [int]$MaxWait = 15,
    [switch]$Now,
    [switch]$Rollback,
    [switch]$NoCheck,
    [int]$Keep = 5
)

$ErrorActionPreference = 'Stop'
function Step($text) { Write-Host "`n== $text" -ForegroundColor Cyan }

[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$offline = Join-Path $Site 'app_offline.htm'
$pending = Join-Path $Site 'update-pending.json'
$offlinePage = @'
<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<meta http-equiv="refresh" content="15"><title>Jade Tables · back in a moment</title>
<style>body{margin:0;min-height:100vh;display:grid;place-items:center;background:#0b2e26;color:#f3ead4;font:18px/1.5 system-ui,sans-serif;text-align:center}</style>
</head><body><div><h1>Jade Tables</h1><p>We're updating the site. Back in a moment.</p><p>玉桌正在更新，請稍候。</p></div></body></html>
'@

# Copy a folder's contents over another, leaving logs and app_offline.htm alone. robocopy exit codes below 8 mean success.
function Mirror($from, $to) {
    robocopy $from $to /E /R:3 /W:2 /NFL /NDL /NJH /NJS /NP /XD logs /XF app_offline.htm update-pending.json | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Copying files failed (robocopy exit code $LASTEXITCODE)." }
}

function TakeOffline {
    Set-Content -Path $offline -Value $offlinePage -Encoding UTF8
    if (WaitForFiles 40) { return }

    # The old process is stuck, usually on players' open connections. End it, but no other site's process.
    Write-Host "  The site hasn't stopped by itself: ending the $AppPool process."
    Get-CimInstance Win32_Process -Filter "Name='w3wp.exe'" |
        Where-Object { $_.CommandLine -like "*-ap `"$AppPool`"*" } |
        ForEach-Object { Stop-Process -Id $_.ProcessId -Force }
    if (WaitForFiles 15) { return }
    throw "Another program is using the files in $Site, so nothing was copied. Resource Monitor (resmon) > CPU > Associated Handles shows which one."
}

# True once the site's program file can be replaced, i.e. the old process has gone.
function WaitForFiles([int]$seconds) {
    $dll = Join-Path $Site 'GameWeb.dll'
    $end = (Get-Date).AddSeconds($seconds)
    do {
        Start-Sleep -Seconds 2   # IIS needs a moment to notice app_offline.htm
        if (-not (Test-Path $dll)) { return $true }
        try { [IO.File]::Open($dll, 'Open', 'ReadWrite', 'None').Dispose(); return $true } catch { }
    } while ((Get-Date) -lt $end)
    return $false
}

# Tells the site an update is coming and waits until nobody is playing.
function WaitForGames {
    Step "Waiting for games to finish (at most $MaxWait minutes)"
    $token = [guid]::NewGuid().ToString('N')
    $deadline = (Get-Date).AddMinutes($MaxWait)
    # The site opens again by itself at "until", in case this script is stopped halfway.
    $request = @{ token = $token; until = $deadline.AddMinutes(5).ToUniversalTime().ToString('o') } | ConvertTo-Json
    [IO.File]::WriteAllText($pending, $request)

    $statusUrl = $Url.TrimEnd('/') + '/update-status'
    $quiet = 0; $failures = 0; $answered = $false; $last = -1
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 5
        try {
            $games = [int](Invoke-RestMethod -Uri $statusUrl -Headers @{ 'X-Update-Token' = $token } -TimeoutSec 15).games
            $answered = $true; $failures = 0
        }
        catch {
            # A version from before update mode answers 404; a stopped site doesn't answer at all.
            if (++$failures -lt 4) { continue }
            if ($answered) { Write-Warning 'The site stopped answering, so there is nothing to wait for.' }
            else { Write-Warning "The running site can't say how many games are being played (an older version, or stopped). Installing now." }
            return
        }
        if ($games -ne $last) { Write-Host "  $(Get-Date -Format 'HH:mm:ss')  games being played: $games"; $last = $games }
        # Twice in a row, so nobody is caught between two hands.
        if ($games -eq 0) { if (++$quiet -ge 2) { return } } else { $quiet = 0 }
    }
    Write-Warning "$last game(s) still being played after $MaxWait minutes: installing anyway."
}

function EndWait {
    if (Test-Path $pending) { Remove-Item $pending -Force }
}

function BringOnline {
    if (Test-Path $offline) { Remove-Item $offline -Force }
}

function CheckSite {
    if ($NoCheck -or -not $Url) { return $true }
    Step "Checking $Url"
    for ($i = 1; $i -le 6; $i++) {
        try {
            $r = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 30
            if ($r.StatusCode -eq 200) { Write-Host "The site answers (HTTP 200)." -ForegroundColor Green; return $true }
        }
        catch { Write-Host "  attempt $i`: $($_.Exception.Message)" }
        Start-Sleep -Seconds 5
    }
    return $false
}

if (-not (Test-Path $Site)) { throw "Site folder not found: $Site" }
New-Item -ItemType Directory -Force -Path $BackupRoot | Out-Null

if ($Rollback) {
    $last = Get-ChildItem $BackupRoot -Directory -Filter 'site-*' | Sort-Object Name -Descending | Select-Object -First 1
    if (-not $last) { throw "No previous version found in $BackupRoot." }
    Step "Rolling back to $($last.Name)"
    try { TakeOffline; Mirror $last.FullName $Site } finally { BringOnline }
    if (CheckSite) { Write-Host "`nRolled back to $($last.Name)." -ForegroundColor Green }
    else { Write-Warning 'Rolled back, but the site still does not answer: check the logs (see DEPLOY.md).' }
    return
}

if ($Folder) {
    if (-not (Test-Path (Join-Path $Folder 'GameWeb.dll'))) { throw "No GameWeb.dll in $Folder." }
}
elseif (-not $Zip) {
    $Zip = Get-ChildItem $PSScriptRoot -Filter 'jadetables-*.zip' | Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (-not $Zip) { throw "No -Zip given and no jadetables-*.zip next to this script." }
}
if ($Folder) {
    Write-Host "Installing $Folder into $Site"
    $staging = (Resolve-Path $Folder).Path
}
else {
    if (-not (Test-Path $Zip)) { throw "Release zip not found: $Zip" }
    Write-Host "Installing $Zip into $Site"

    Step 'Unpacking the release'
    $staging = Join-Path $env:TEMP ("jadetables-" + [guid]::NewGuid().ToString('N'))
    Expand-Archive -Path $Zip -DestinationPath $staging -Force
}
if (-not (Test-Path (Join-Path $staging 'GameWeb.dll'))) { throw 'The zip does not look like a Jade Tables release (no GameWeb.dll).' }
if (Test-Path (Join-Path $staging 'release.json')) {
    $info = Get-Content (Join-Path $staging 'release.json') -Raw | ConvertFrom-Json
    Write-Host "Release $($info.name), built $($info.built)"
}

Step 'Keeping a copy of the current version'
$backup = Join-Path $BackupRoot ("site-" + (Get-Date -Format 'yyyyMMdd-HHmmss'))
Mirror $Site $backup
Get-ChildItem $BackupRoot -Directory -Filter 'site-*' | Sort-Object Name -Descending | Select-Object -Skip $Keep | Remove-Item -Recurse -Force
Write-Host "Saved to $backup"

try {
    if (-not $Now) { WaitForGames }
    Step 'Installing'
    TakeOffline
    Mirror $staging $Site
}
finally {
    EndWait
    BringOnline
    if (-not $Folder) { Remove-Item $staging -Recurse -Force -ErrorAction SilentlyContinue }
}

if (CheckSite) {
    Write-Host "`nDone. The previous version is in $backup." -ForegroundColor Green
}
else {
    Write-Warning "The site does not answer. To put the previous version back, run:`n  powershell -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Rollback"
    exit 1
}
