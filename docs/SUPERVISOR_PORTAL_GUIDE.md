# Dpb2Supervisor Web Portal Guide (`http://localhost:5150/`)

When **`Dpb2Supervisor.App`** is running, open **`http://localhost:5150/`** in any browser to monitor, control, and configure your Path of Exile 2 + DreamPoeBot2 stack.

*(Note: Screenshots below have personal character names and local user paths redacted.)*

---

## Global Header Controls

At the top right of every page, the global action bar lets you control the primary slot without switching tabs:

- **Start Bot / Stop**: Starts or stops `ForbiddenRitesBot` inside DPB2 via `DPBMcpEval`.
- **Restart DPB2**: Hot-reloads `DreamPoeBot.exe` (useful after rebuilding `ForbiddenRitesSuite` plugins).
- **Restart All**: Cleanly restarts both `PathOfExile.exe` and `DreamPoeBot.exe`.
- **Resume Heal**: Clears a dynamic loop-breaker pause if `Dpb2Supervisor` paused auto-recovery after repeated crashes or deaths.

---

## MONITOR

### 1. Overview
![Overview](images/portal/01-overview.png)

- **Process & Hook Status**: Live health tiles for `PathOfExile.exe`, `DreamPoeBot.exe`, `PoB Redux`, `MarketApp`, `In Game`, `Bot Running`, `Process Hook`, and `Auto-Healing`, plus quick badges for `Town` / `Hideout` / `Map` and nearby `Hostiles`.
- **Live Game Telemetry**: Real-time `Health`, `Energy Shield`, and `Mana` bars alongside zone name, level, area hash, FPS, and latency.
- **Summary Cards**: Clickable shortcuts to `Schedule`, `Performance`, `Incidents`, and `Learning`, plus a **Latest Log Preview** (`Open Logs`).

### 2. Orchestrator
![Orchestrator](images/portal/02-orchestrator.png)

- **Unified Multi-Client Orchestrator**: Manages up to `7` isolated slots (`Mule`, `Main`, `Follower 1–5`) with live `Physical RAM` and `Commit Charge` host meters.
- **Per-Slot Cards**: Shows each slot's assigned `MCP` & `MarketBridge` ports, CPU affinity mask (`EcoQoS`), active routine (`ForbiddenRitesRoutine` or `SquirechairRoutine`), and current location.
- **Controls**: Configure slot credentials/settings (gear icon), `Start PoE2`, `Start DPB2`, `Start/Stop Bot`, `Log In`, `Hot-Reload DPB2`, `Provision 6+1`, and `Active First` sorting.

### 3. Live Radar
![Live Radar](images/portal/03-live-radar.png)

- **Layer0 Walkability Map**: Streams live terrain walkability, player position, navigation path, exits/landmarks, quest items, POIs, and monster rarities while in a zone.
- **Controls**: Toggle layers (`Enemies`, `Exits / Landmarks`, `Quest Items`, `POIs`, `Path`), `Center Player`, `North Up`, zoom controls, `Fit`, and `Reload Terrain`.

### 4. Schedule
![Schedule](images/portal/04-schedule.png)

- **Humanized Play / Break / Sleep Scheduler**: Displays your local time, next state transition countdown, day profile (`Weekday` / `Extended`), and total planned play vs. break hours.
- **24h Timeline & Window Breakdown**: Shows every jittered play/break/sleep window for today.
- **Mode Controls**: Switch between `Auto` (scheduled), `Force Play` (24/7 override), `Force Sleep`, or `Reroll Today` to regenerate randomized window boundaries.

### 5. Performance
![Performance](images/portal/05-performance.png)

- **Session Metrics**: Tracks session uptime, `XP / hr`, `Combined Profit / hr`, `Farming Loot / hr`, `Market Flipping / hr`, `Gold / hr`, `Zones / hr`, `General Avg DPS`, and `Boss-Only Avg DPS` (with `Reset Session`).
- **Notable Drops Log**: Sortable table of high-value drops and currency counts recorded during the session.

### 6. Incidents
![Incidents](images/portal/06-incidents.png)

- **Automatic Incident Detection**: Captures stalls, freezes, crashes, deaths, and loop-breaker triggers with filter tabs (`All`, `Major Issues`, `Improvements`, `Auto-Handled`) and text search.
- **AI Debugging & Direct GitHub Reporting**: Click **`Details`** to inspect the diagnostic context, **`Copy for Antigravity`** to copy a ready-to-paste AI prompt, or **`Report on GitHub`** to open a pre-filled, auto-sanitized bug report directly in your browser (with local usernames, `POESESSID`, and tokens stripped).

### 7. Live Logs
![Live Logs](images/portal/07-live-logs.png)

- **Real-Time Log Viewer**: Tails the latest 200 Supervisor & DPB2 log lines with severity filters (`All`, `INFO+`, `WARN+`, `ERROR`), text search, `Auto-Scroll`, `Download .log`, and automatic `C:\Users\<User>` path sanitization.

---

## ECONOMY & BUILD

### 8. Market & Build
![Market & Build](images/portal/08-market-build.png)

- **MarketApp Bridge**: Shows `Realized Profit`, `Expected Profit`, `Active Arbitrage Orders`, and `Tracked Exchange Pairs` from `ForbiddenRitesMarketApp`.
- **Live Character State & Links**: Displays current level, XP%, and Gold alongside quick links to `poe.ninja`, `poe2db.tw`, `poe2wiki.net`, and `pathofexile.com/trade2`, plus live arbitrage order & currency ratio tables.

### 9. Learning
![Learning](images/portal/09-learning.png)

- **Adaptive Learning (`main` / `mule`)**: Displays `Atlas EV Warmup` sample count, `6-Mod Waystone Risk` EWMA, `Auto-Blacklisted Mods`, and `Market Learning` status.
- **Atlas EV Multipliers**: Visualizes learned node weights (`Boss`, `Irradiated`, `Corrupted`, `League`) and mods automatically blacklisted after repeated deaths.

---

## TOOLS & CONTROL

### 10. Co-Pilot HUD
![Co-Pilot HUD](images/portal/10-copilot-hud.png)

- **Gameplay Companion**: Displays live boss/combat telemetry (`Nearby Hostiles`, `Bosses`, `Active Hazards`), Atlas strategy goals, an interactive 5-step **Pre-Run Gameplay Checklist**, and quick PoE2 companion links (`poe2.re`, `poe2db.tw`, `poe2wiki.net`, `poe.ninja`).

### 11. Regex Helper
![Regex Helper](images/portal/11-regex-helper.png)

- **250-Character PoE2 Regex Builder**: Generates stash/vendor/waystone/tablet/relic filter strings under PoE2's 250-char limit. Pick modifiers as `Show Only`, `Match Any`, or `Hide / Exclude`, add custom terms, and click **`Copy Regex`**.

### 12. Config Editor
![Config Editor](images/portal/12-config-editor.png)

- **Live `SupervisorConfig` Editor**: Edit `AutoStartBot`, `PauseAutoHealing` (startup default), `AutoLaunchMarketApp`, `McpEvalBaseUrl`, `SupervisorPort`, `Dpb2CliArguments`, executable paths, and Watchdog/Loop-Breaker thresholds (`StuckThresholdSeconds`, `CombatStallSeconds`, `MaxCrashesInWindow`, etc.) via `GET` / `POST /api/config`.
