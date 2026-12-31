# Start-Supervisor.ps1 — Build and launch DPB2 Autonomous Supervisor in the interactive desktop session
param(
    [switch]$IncludeMarketApp = $false
)

$csproj = Join-Path $PSScriptRoot "..\Dpb2Supervisor\Dpb2Supervisor.App\Dpb2Supervisor.App.csproj"
$exe = Join-Path $PSScriptRoot "..\Dpb2Supervisor\Dpb2Supervisor.App\bin\Release\net10.0-windows\Dpb2Supervisor.App.exe"

$existing = Get-Process -Name "Dpb2Supervisor.App" -ErrorAction SilentlyContinue
if ($existing) {
    Write-Host "Stopping existing Dpb2Supervisor.App..." -ForegroundColor Yellow
    $existing | Stop-Process -Force
    Start-Sleep -Milliseconds 500
}

Write-Host "Building Dpb2Supervisor.App (Release)..." -ForegroundColor Cyan
dotnet build $csproj -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "Starting DPB2 Autonomous Supervisor on http://localhost:5150 ..." -ForegroundColor Green
Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe)

# Ensure PoB Redux is running (MCP server on http://127.0.0.1:7315/mcp)
$pobRunning = Get-Process -Name "pob-redux" -ErrorAction SilentlyContinue
if (-not $pobRunning) {
    $pobExe = Join-Path $env:LOCALAPPDATA "PoB Redux\pob-redux.exe"
    if (Test-Path $pobExe) {
        Write-Host "Starting PoB Redux (MCP on http://127.0.0.1:7315/mcp)..." -ForegroundColor Green
        Start-Process -FilePath $pobExe -WorkingDirectory (Split-Path $pobExe)
    }
}

# Optionally launch DPB2MarketApp when -IncludeMarketApp is explicitly enabled
if ($IncludeMarketApp) {
    $marketRunning = Get-Process -Name "DPB2MarketApp" -ErrorAction SilentlyContinue
    if (-not $marketRunning) {
        $marketCsproj = Join-Path $PSScriptRoot "..\DPB2MarketApp\DPB2MarketApp.csproj"
        $marketExe = Join-Path $PSScriptRoot "..\DPB2MarketApp\bin\Release\net10.0-windows\DPB2MarketApp.exe"
        if (-not (Test-Path $marketExe)) {
            Write-Host "Building DPB2MarketApp (Release)..." -ForegroundColor Cyan
            dotnet build $marketCsproj -c Release
        }
        if (Test-Path $marketExe) {
            Write-Host "Starting DPB2MarketApp (Trade2 proxy on http://127.0.0.1:17890)..." -ForegroundColor Green
            Start-Process -FilePath $marketExe -WorkingDirectory (Split-Path $marketExe)
        }
    }
}

Start-Sleep -Seconds 2
$syncScript = Join-Path $PSScriptRoot "Sync-PobReduxLive.ps1"
if (Test-Path $syncScript) {
    & $syncScript
}
Start-Process "http://localhost:5150"
