# Launch-DPB2.ps1 — Helper script to launch DreamPoeBot2 with DPB2BotSuite
param(
    [string]$DpbDir = (Join-Path (Split-Path -Parent $PSScriptRoot) "DPB2_Live")
)
$dpbExe = Join-Path $DpbDir "DreamPoeBot.exe"

$poe = Get-Process -Name "PathOfExile*" -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $poe) {
    Write-Warning "PathOfExile.exe is not running. Please start Path of Exile 2 first."
    exit 1
}

Write-Host "Found PathOfExile PID $($poe.Id). Launching DreamPoeBot..." -ForegroundColor Green
Start-Process -FilePath $dpbExe -WorkingDirectory $dpbDir -ArgumentList "--autostart", "--bot:DPB2CoreBot", "--routine:LichChaosRoutine", "--mover:DPB2PathMover"
Write-Host "DreamPoeBot launched. Waiting for McpEval on http://localhost:5100/mcp..." -ForegroundColor Cyan
