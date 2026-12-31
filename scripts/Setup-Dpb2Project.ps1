<#
.SYNOPSIS
    One-command interactive setup wizard for DPB2Project.
.DESCRIPTION
    Guides new users through:
      1. Checking .NET 10 SDK
      2. Locating PathOfExile.exe and DreamPoeBot2 (DPB2_Live)
      3. Selecting local TimeZoneId & Routine (ForbiddenRitesRoutine / SquirechairRoutine)
      4. Writing Dpb2Supervisor/Dpb2Supervisor.App/appsettings.json from appsettings.example.json
      5. Building Dpb2Supervisor.App + ForbiddenRitesSuite.sln and syncing ItemFilters
#>
[CmdletBinding()]
param(
    [string]$Poe2ExePath = "",
    [string]$Dpb2Dir = "",
    [string]$TimeZoneId = "",
    [ValidateSet("ForbiddenRitesRoutine", "SquirechairRoutine")]
    [string]$Routine = "ForbiddenRitesRoutine",
    [switch]$NonInteractive,
    [switch]$DryRun,
    [switch]$Launch
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$RepoRoot = Split-Path -Parent $PSScriptRoot
$AppDir = Join-Path $RepoRoot "Dpb2Supervisor\Dpb2Supervisor.App"
$ExampleJson = Join-Path $AppDir "appsettings.example.json"
$TargetJson = Join-Path $AppDir "appsettings.json"

Write-Host "=== DPB2Project Interactive Setup ===" -ForegroundColor Cyan

# 1. Check .NET 10 SDK
$sdks = & dotnet --list-sdks 2>$null
if (-not ($sdks -match '^10\.')) {
    Write-Warning ".NET 10 SDK was not detected in 'dotnet --list-sdks'. Install .NET 10 SDK (x64) before building."
} else {
    Write-Host "[OK] .NET 10 SDK detected." -ForegroundColor Green
}

# 2. Locate PathOfExile.exe
if ([string]::IsNullOrWhiteSpace($Poe2ExePath)) {
    $candidates = @(
        "C:\Program Files (x86)\Grinding Gear Games\Path of Exile 2\PathOfExile.exe",
        "C:\Program Files (x86)\Steam\steamapps\common\Path of Exile 2\PathOfExileSteam.exe",
        "C:\Program Files\Grinding Gear Games\Path of Exile 2\PathOfExile.exe"
    )
    $detectedPoe = $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
    if ($NonInteractive) {
        $Poe2ExePath = if ($detectedPoe) { $detectedPoe } else { $candidates[0] }
    } else {
        $hint = if ($detectedPoe) { " [$detectedPoe]" } else { "" }
        $ans = Read-Host "1) Full path to PathOfExile.exe$hint"
        $Poe2ExePath = if ([string]::IsNullOrWhiteSpace($ans) -and $detectedPoe) { $detectedPoe } else { $ans.Trim('"') }
    }
}

# 3. Locate DPB2 directory
if ([string]::IsNullOrWhiteSpace($Dpb2Dir)) {
    $defaultDpb = Join-Path $RepoRoot "DPB2_Live"
    if ($NonInteractive) {
        $Dpb2Dir = $defaultDpb
    } else {
        $ans = Read-Host "2) DreamPoeBot2 folder [$defaultDpb]"
        $Dpb2Dir = if ([string]::IsNullOrWhiteSpace($ans)) { $defaultDpb } else { $ans.Trim('"') }
    }
}

if (-not (Test-Path (Join-Path $Dpb2Dir "DreamPoeBot.dll"))) {
    Write-Warning "DreamPoeBot.dll not found in '$Dpb2Dir'. Copy your licensed DPB2 files there before building ForbiddenRitesSuite."
} else {
    Write-Host "[OK] Found DreamPoeBot.dll in $Dpb2Dir" -ForegroundColor Green
}

# 4. Timezone & Routine
if ([string]::IsNullOrWhiteSpace($TimeZoneId)) {
    $localTz = (Get-TimeZone).Id
    if ($NonInteractive) {
        $TimeZoneId = $localTz
    } else {
        $ans = Read-Host "3) Local Windows TimeZoneId for Play/Sleep schedule [$localTz]"
        $TimeZoneId = if ([string]::IsNullOrWhiteSpace($ans)) { $localTz } else { $ans.Trim() }
    }
}

if (-not $NonInteractive) {
    $rAns = Read-Host "4) Starting Routine? [1=ForbiddenRitesRoutine (Witch, default), 2=SquirechairRoutine (Duelist)]"
    if ($rAns.Trim() -eq "2") { $Routine = "SquirechairRoutine" }
}

$cliArgs = "--autostart --bot:ForbiddenRitesBot --routine:$Routine --mover:ForbiddenRitesMover"
$reportsDir = Join-Path $RepoRoot "Incidents"

if ($DryRun) {
    Write-Host "`n[DRY-RUN] Would write $TargetJson" -ForegroundColor Yellow
    Write-Host "  Poe2ExePath     = $Poe2ExePath"
    Write-Host "  Dpb2Dir         = $Dpb2Dir"
    Write-Host "  ReportsDir      = $reportsDir"
    Write-Host "  TimeZoneId      = $TimeZoneId"
    Write-Host "  Dpb2CliArguments= $cliArgs"
    exit 0
}

# 5. Write appsettings.json from appsettings.example.json
$cfg = Get-Content $ExampleJson -Raw | ConvertFrom-Json
$cfg.Supervisor.Poe2ExePath = $Poe2ExePath
$cfg.Supervisor.Dpb2Dir = $Dpb2Dir
$cfg.Supervisor.ReportsDir = $reportsDir
$cfg.Supervisor.Dpb2CliArguments = $cliArgs
if ($cfg.Supervisor.PlaySchedule) {
    $cfg.Supervisor.PlaySchedule.TimeZoneId = $TimeZoneId
}
$cfg | ConvertTo-Json -Depth 8 | Set-Content -Path $TargetJson -Encoding UTF8
Write-Host "[OK] Wrote $TargetJson" -ForegroundColor Green

# 6. Build Supervisor & ForbiddenRitesSuite
Write-Host "`nBuilding Dpb2Supervisor.App (Release)..." -ForegroundColor Cyan
& dotnet build (Join-Path $AppDir "Dpb2Supervisor.App.csproj") -c Release
if ($LASTEXITCODE -ne 0) { throw "Dpb2Supervisor.App build failed." }

if (Test-Path (Join-Path $Dpb2Dir "DreamPoeBot.dll")) {
    Write-Host "`nBuilding ForbiddenRitesSuite.sln (Release)..." -ForegroundColor Cyan
    & dotnet build (Join-Path $RepoRoot "ForbiddenRitesSuite\ForbiddenRitesSuite.sln") -c Release -p:DpbDirectory="$Dpb2Dir"
    if ($LASTEXITCODE -ne 0) { throw "ForbiddenRitesSuite build failed." }
}

# 7. Sync ItemFilters
$syncScript = Join-Path $PSScriptRoot "Sync-ItemFilters.ps1"
if (Test-Path $syncScript) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File $syncScript
}

Write-Host "`n=== Setup Complete! ===" -ForegroundColor Green
Write-Host "Next steps:"
Write-Host "  1. (Optional) Pick or create a build: .\scripts\New-Poe2Build.ps1"
Write-Host "  2. Launch Supervisor (from Desktop/interactive shell): .\scripts\Start-Supervisor.ps1"
Write-Host "  3. Open http://localhost:5150/ in your browser"

if ($Launch) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "Start-Supervisor.ps1")
}
