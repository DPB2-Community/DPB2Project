<p>
  <img src="../docs/images/logo.png" alt="DPB2Project" width="44" align="left" />
  <strong>DPB2Project — Utility Scripts</strong><br/>
  <sub>
    <a href="../README.md">🏠 Home</a> ·
    <a href="../ForbiddenRitesSuite/README.md">🤖 Suite</a> ·
    <a href="../Dpb2Supervisor/README.md">🖥️ Supervisor</a> ·
    <a href="../ForbiddenRitesMarketApp/README.md">💰 MarketApp</a> ·
    <a href="../DPBMcpEval/README.md">🔌 Plugins (McpEval)</a> ·
    <a href="../BuildProfiles/README.md">🧬 Build Profiles</a> ·
    <b>🛠️ Scripts</b> ·
    <a href="../knowledgebase/README.md">📚 Knowledgebase</a>
  </sub>
</p>
<br clear="left"/>

# Utility Scripts (`scripts/`)

Helper PowerShell and Python scripts for building, launching, verifying, and monitoring **DPB2Project**.

> **Most Used**: [`Start-Supervisor.ps1`](Start-Supervisor.ps1) (launch), [`Verify-Dpb2Stack.ps1`](Verify-Dpb2Stack.ps1) (full test suite), [`Sync-ItemFilters.ps1`](Sync-ItemFilters.ps1) (copy PoE2 filters), and [`Invoke-McpTool.ps1`](Invoke-McpTool.ps1) (`@poe` in-game control).

## Setup, Build & Sync
| Script | Purpose |
| :--- | :--- |
| [`Setup-Dpb2Project.ps1`](Setup-Dpb2Project.ps1) | One-command interactive setup wizard (`.NET 10`, paths, timezone, `appsettings.json`, build, and filter sync). |
| [`Sync-ItemFilters.ps1`](Sync-ItemFilters.ps1) | Copies staged PoE2 `.filter` files from `ItemFilters/` to `Documents\My Games\Path of Exile 2\` (and detected MultiABF profiles). |
| [`New-Poe2Build.ps1`](New-Poe2Build.ps1) | Interactive Build Creator & Recommender (4-question Q&A or PoB2 / `pobb.in` / Mobalytics / `poe.ninja` import → `BuildProfiles/*.json` + `docs/builds/*.md` guide). |
| [`Export-Pob2BuildProfile.ps1`](Export-Pob2BuildProfile.ps1) | Decodes any Path of Building 2 (`PoB2`) share code or XML file into a stage-ready `BuildProfiles/*.json`. |
| [`Sync-PobReduxLive.ps1`](Sync-PobReduxLive.ps1) | Syncs live DPB2 character level into local PoB Redux MCP (`127.0.0.1:7315`). |
| [`Sync-ExileData.ps1`](Sync-ExileData.ps1) | Syncs local PoE2 data tables/snapshots. |

## Launch, Reload & Monitoring
| Script | Purpose |
| :--- | :--- |
| [`Start-Supervisor.ps1`](Start-Supervisor.ps1) | Builds and launches `Dpb2Supervisor.App` in the interactive desktop session. |
| [`Launch-DPB2.ps1`](Launch-DPB2.ps1) | Launches `DreamPoeBot.exe` with `--autostart` against a running `PathOfExile.exe` (`-DpbDir` configurable). |
| [`Invoke-Dpb2RebuildRestart.ps1`](Invoke-Dpb2RebuildRestart.ps1) | Rebuilds `ForbiddenRitesSuite` and triggers a hot-reload via `Dpb2Supervisor` (`POST /api/control/restart-dpb2`). |
| [`Watch-Dpb2Session.ps1`](Watch-Dpb2Session.ps1) | Zero-token local session monitor: polls `McpEval` (`:5100`) + tails DPB2 logs and exits with a diagnostic snapshot if a stall or crash occurs. |
| [`Tail-LatestLog.ps1`](Tail-LatestLog.ps1) | Tails the newest DPB2 log file in `DPB2_Live\Logs`. |
| [`Wait-BotStart.ps1`](Wait-BotStart.ps1) | Waits for DPB2 + `McpEval` to finish initializing. |
| [`Show-DpbWindow.ps1`](Show-DpbWindow.ps1) | Brings the DPB2 or PoE2 window to the foreground. |
| [`Watch-TradeProfit.py`](Watch-TradeProfit.py) | Monitors Trade2 / flip profit logs. |

## `@poe` MCP & MultiABF Helpers
| Script | Purpose |
| :--- | :--- |
| [`Invoke-McpTool.ps1`](Invoke-McpTool.ps1) | Calls structured `DPBMcpEval` tools (`get_health`, `get_stash_info`, `stash_withdraw`, `stash_deposit`, etc.) on `http://localhost:5100/mcp`. |
| [`Invoke-McpEval.ps1`](Invoke-McpEval.ps1) | Fallback helper for running one-off C# snippets against `DPBMcpEval`. |
| [`Invoke-MultiAbfApi.ps1`](Invoke-MultiAbfApi.ps1) | Queries or controls MultiABF's local HTTP API (`127.0.0.1:17841/api/v1`). |
| [`Sync-TradeMulePlugins.ps1`](Sync-TradeMulePlugins.ps1) | Syncs compiled `ForbiddenRitesSuite` plugins into a MultiABF profile's DPB2 folder. |
| [`Apply-Poe2LowGpuConfig.ps1`](Apply-Poe2LowGpuConfig.ps1) | Applies low-GPU / `1280×720` / `30 FPS` / `15 FPS` background settings to PoE2 Direct profile INIs. |
| [`Restore-WindowLayout.ps1`](Restore-WindowLayout.ps1) | Restores saved dual-bot PoE2 + DPB2 window positions from `config/window-layout.json`. |
| [`Watch-ClientResolution.ps1`](Watch-ClientResolution.ps1) | Enforces `1280×720` client sizing on MultiABF-managed PoE2 windows. |
| [`Capture-Poe2Screen.ps1`](Capture-Poe2Screen.ps1) & [`Start-Dpb2FlightRecorder.ps1`](Start-Dpb2FlightRecorder.ps1) | Captures live PoE2 window screenshots and starts flight-recorder diagnostics. |

## Verification & Tests
| Script | Purpose |
| :--- | :--- |
| [`Verify-Dpb2Stack.ps1`](Verify-Dpb2Stack.ps1) | Canonical end-to-end verification suite (R1 scan, Release builds, unit tests, `EmpiricalTests`, and smoke checks; supports `-NoDeploy`). |
| [`Test-R1Boundary.ps1`](Test-R1Boundary.ps1) | Verifies DPB2 SDK boundaries, `<Private>false</Private>`, and coroutine rules (supports `-SourceOnly` for CI). |
| [`Test-DeploymentSmoke.ps1`](Test-DeploymentSmoke.ps1) | Runs `.NET 10` reflection, JSON/filter, and ephemeral Supervisor smoke checks. |
| [`Test-WatchDpb2Session.ps1`](Test-WatchDpb2Session.ps1) | Synthetic test harness for `Watch-Dpb2Session.ps1`. |
