---
trigger: always_on
description: Autonomous root-cause fix, verify, sync, hot-reload, and live-monitor loop whenever any DPB2 bot/routine/stack failure or warning is observed.
---

# Autonomous Fix -> Verify -> Reload -> Monitor Loop

Whenever any failure, stall, deadlock, unhandled exception, or broken feature is observed in live DPB2 logs, `/health`, `DPBMcpEval`, or `Watch-Dpb2Session.ps1`:

1. **Do NOT stop to ask permission before fixing obvious bugs** — investigate the exact root cause immediately (live `DPBMcpEval` read-only state + log lines + SDK IL/signatures when needed).
2. **Patch cleanly & add a focused unit test** covering the exact failure condition (keeping edits surgical and never copying host DLLs).
3. **Verify offline** with `scripts/Verify-Dpb2Stack.ps1 -NoDeploy` (confirm all active gates PASS with 0 errors and 0 R1 violations).
4. **Sync compiled `.dll` + modified `.cs` files** into `DPB2_Live/Plugins/<ExtensionName>/` **AND** active slot plugin directories (`Dpb2Supervisor/.../slots/main/dpb/Plugins/<ExtensionName>/` and `slots/mule/dpb/Plugins/<ExtensionName>/` when present).
5. **Hot-reload safely** via the Orchestrator per-slot endpoint **`POST http://localhost:5150/api/v2/slots/{id}/dpb/hot-reload?codeChanged=true`** (never the global top-bar `POST /api/control/restart-dpb2` or back-to-back `?slot=` calls) once in `Shoreline Hideout`. If it returns **`401 Unauthorized`**, **do not retry or bypass auth** — surface a `MANUAL ACTION REQUIRED` callout asking the user to click **Hot-Reload** in the Dpb2Supervisor UI, then verify each new PID + `/health` afterward.
6. **Monitor live to prove the fix worked** (`Watch-Dpb2Session.ps1` + `/health` + log verification). If the issue recurs or a new failure appears, **repeat from Step 1** until verified clean.
