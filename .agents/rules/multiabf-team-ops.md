---
trigger: model_decision
description: MultiABF v1.0.69+ multi-client orchestration, native MCP server (multiabf), Local HTTP API (:17841/api/v1), dual PoE2 INI sync, autonomous DPB2 hot-reload, PartyFollowLeader guardrails, and PC RAM/VRAM/Commit monitoring.
---

# MultiABF Multi-Client Team Operations & Stack Rules

## 1. MultiABF Control Surfaces (`v1.0.69+`)
- **Native Stdio MCP (`multiabf`):** Registered in `~/.gemini/config/mcp_config.json` (`C:\Tools\MultiABF.exe --agent-mcp --data-directory %LOCALAPPDATA%\MultiABF\data --client Antigravity`).
  - Read-only scope: `multiabf_initialize`, `multiabf_profiles_list`, `multiabf_windows_list`.
  - **Elevation requirement (`Win32 740`):** `MultiABF.exe` carries `requireAdministrator` (`v1.0.61+`). Antigravity must run as Administrator for stdio MCP to spawn cleanly.
- **Local HTTP API (`http://127.0.0.1:17841/api/v1`):** Use `scripts/Invoke-MultiAbfApi.ps1` (reads `X-MultiClient-Token` at runtime from `%LOCALAPPDATA%\MultiABF\data\api.token`; **never** echo/hardcode the token).
  - Documented actions: `health`, `slots`, `instances`, `metrics`, `launches`, `start-profile`, `stop-profile`, `start-dpb`.
  - **GUI-only gaps:** No `POST /slots` (profile creation/deletion is GUI-only) and no standalone `dpb/stop` endpoint.
- **Known `v1.0.69` behavior:** `v1.0.65` auto-recovers `identity_firmware_source_changed`; `v1.0.66` keeps a redacted local SMBIOS baseline; `v1.0.69` logs `7475` DPB2 stop reasons + heartbeat counters.

## 2. Profile & Config Invariants
- **CPU Cap Quirk:** MultiABF applies **Resources → CPU, %** (`cpuRatePercent: 50`) even when *Limit CPU* is unchecked. Always verify **`cpuRatePercent: 100`**.
- **Copied Profiles:** Copying a profile carries over `Settings\<Profile>\`, **not** custom plugin DLLs (e.g., `SquirechairRoutine`) or `BuildProfiles\*.json`. Always sync plugins via `scripts/Sync-TradeMulePlugins.ps1` (or matching profile path).
- **Dual PoE2 INI Paths:** Every Direct slot maintains **two** `poe2_production_Config.ini` files — update **both** (`profiles\ABF_Direct_*\` AND `direct-profiles\<slotIdNoDashes>\`):
  - Recommended baseline: `renderer_type=Vulkan`, `1280×720` Windowed (`16:9`), `framerate_limit=30`, `foreground_fps=30`, `background_framerate_limit=15`, `background_fps=15`, `master_volume2=false`, `mute_in_background=true`, `channel_count=low`.
- **Unique Ports Per Slot (Non-Overlapping Map):** Assign unique `McpEval.json` ports and `ForbiddenRitesBot.json` `MarketBridgePort` values (`0` disables HTTP listener) and never squat on companion-app ports:
  - Companion / Host apps (reserved): `:5150` (`Dpb2Supervisor`), `:7315` (`PoB Redux MCP`), `:17841` (`MultiABF Local API`), `:17890` (`ForbiddenRitesMarketApp` `LocalTradeProxyServer`).
  - Slot 1 (`MainMapper`, `2228ebbe-6801-4abb-9421-885d0176642f`): `McpEvalPort: 5100`, `MarketBridgePort: 17889`. *(Original slot `88cf1147-...` was deleted after MultiABF `direct_identity_cpu_game_mismatch`.)*
  - Slot 2 (`TradeMule`, `65502026-2357-41e6-9162-d413aa8b5f81`): `McpEvalPort: 5101`, `MarketBridgePort: 17892`.
  - Additional slots: `McpEvalPort: 5102+`, `MarketBridgePort: 17893+`.
- **Client Resolution Watchdog (`1280×720`):** Run `scripts/Watch-ClientResolution.ps1 -IntervalSeconds 30` to enforce `1280×720` on MultiABF-managed `PathOfExile` PIDs via `SetWindowPos` (`SWP_NOZORDER | SWP_NOACTIVATE`).
- **`McpEval` Roslyn `execute` Contract:** `execute` expects `public class Script { public static string Execute() { ... } }` (not top-level statements).
- **Direct-Profile Item Filters (`Sync-ItemFilters.ps1`):** MultiABF Direct slots redirect PoE2's Documents folder to `%LOCALAPPDATA%\MultiABF\data\direct-profiles\<slotIdNoDashes>\Documents\My Games\Path of Exile 2\`. `scripts/Sync-ItemFilters.ps1` automatically syncs `ItemFilters/*.filter` to both `%USERPROFILE%\Documents\My Games\Path of Exile 2` and all existing MultiABF `direct-profiles` (pass `-SkipMultiAbf` to skip).
- **JsonSettings Flush-on-Exit Trap:** When changing `Settings\<Profile>\ForbiddenRitesBot.json` (e.g., `MarketBridgePort`) or `McpEval.json`, **fully exit `DreamPoeBot.exe`** (not just clicking Stop/Restart inside DPB2); otherwise DPB2 keeps its cached in-memory `JsonSettings` and overwrites the file on stop/exit.
- **Verify Live Slot → Character Mapping:** Never assume `slots\slot-1` = Main or `slots\trademule` = Mule; always check live `:5100`/`:5106` `/health` and `LiveCharacterSnapshot.json` before switching `ActiveBuildProfileName` or scanning Stash tabs.
- **`RequiresCharges` Combat Routine Guard (`Eviscerate` / `KillZone`):** In `IRoutine` combat logic, read `LokiPoe.Me.FrenzyCharges` and check `!sk.IsOnCooldown` before casting charge-consuming skills (e.g., build Frenzy/Parry with `Engage` when `FrenzyCharges < 2` before unleashing `Eviscerate`).

## 3. Autonomous DPB2 Hot-Reload (No PoE2 Restart)
Because MultiABF lacks `dpb/stop`, reload DPB2 cleanly inside an open PoE2 client via:
1. Sync compiled `.dll` + modified `.cs` into `profiles\<slotId>\dpb\application\Plugins\<ExtensionName>\`.
2. Call `McpEval` `execute` on that slot's port: `BotManager.Stop(true); await Task.Delay(450); Environment.Exit(0);`
3. Wait ~3s, then call `scripts/Invoke-MultiAbfApi.ps1 -Action start-dpb -SlotId "<slotId>"`.
4. Call `McpEval` `execute`: `if (!BotManager.IsRunning) BotManager.Start();`.
*(Note: after restarting DPB2 in town, expect in-memory `SkipNextReturnPortal` to reset.)*

## 4. `PartyFollowLeader` Guardrails
- Omit `TownVendorAndStashTask` and `TownQuestTask` in `PartyFollowLeader` (`TownTasks=Off`) so the follower never tug-of-wars against the leader in town.
- Keep `PartyFollowTask.IsWaitingForLeaderOrInvite = true` when parked within `FollowDistance` of an idle leader (prevents false `LoopWatchdog` checkpoint respawns).
- Use a relaxed **`55f`** follow radius inside towns/hideouts (`IsTown || IsHideoutArea`) for natural human-like idling.
- Track `_lastKnownLeaderPos` + `_missingLeaderSw` when `PartyHud.IsInSameZone` is `true` while `leaderObj == null`, and retry `FastGoToZone` after `5s`.
- `SocialUi.HandlePendingPartyInviteNew(leaderName, true)` already accepts only `leaderName` and declines others.
- **Boss `Arena` Gate Transitions:** Keep `"arena"` in `PartyFollowTask.IsPreferredSubFloorTransitionName(...)` so followers automatically click `AreaTransition:Arena` gates when trailing a leader into boss arenas.
- **Dead-Leader Leash Guard:** In `PartyFollowTask.ComputeEffectiveFollowDistance(...)`, if `leaderHealthPct <= 0f`, return `normalMax` (never shrink to `22f` for `rareOrUniqueNearLeader`), so `CombatTask` clears packs/bosses instead of dragging the follower onto the corpse.
- **Aggressive Carry Tuning:** `FollowDistance` clamps to `80` max; for power-leveling carry sessions, `CombatRange=95`, `FollowDistance=80`, `FollowMinDistance=18` minimizes leash interruptions.
- **Co-op Hold-LMB Revive (`Task.Resurrection.cs`):** `MouseManager.PressLMB(...)` alone drops the `RevivePlayer` channel before completion. Always hold `LokiPoe.ProcessHookManager.SetKeyState(Keys.LButton, unchecked((short)0x8000))` alongside `MouseManager.PressLMB(...)` and release both in `finally`.
- **Disabled `respawn_button` Guard:** While `ResurrectPanel.IsWaitForPartyRezVisible == true`, PoE2 disables `respawn_button` (`IsEnable = false`, `IsItemTransparent = true`) even though its child text reports `IsEnable = true`. Always verify `element.IsVisible && element.IsEnable && parent.IsEnable`, and yield cleanly in Tier 1c instead of clicking disabled coordinates.
- **Active Unique Boss Revive Deferral:** Never attempt a co-op revive while any alive targetable `Rarity.Unique` boss is within `150f` of self or downed ally (`IsActiveBossBlockingRevive`) — stay high DPS until the boss fight ends.
- **`LoopWatchdog` Safe-Hub & Waiting Suppression:** Suppress `STATIONARY_STALL` when `AtlasProgressionService.IsEndgameLeagueSubArea(area) || AtlasProgressionService.IsEndgameExemptSpecialArea(area)` (`The Well of Souls`) OR `(PartyFollowLeader && (IsWaitingForLeaderOrInvite || IsTaxiActive))`.
- **Power-Leveling `FarmFallbackCoordinator` Guard:** Repeated boss wipes auto-activate `FarmFallbackCoordinator` (portaling back to earlier acts like `G2_9_2`). Clear via `FarmFallbackCoordinator.ClearFarmMode(...)` when power-leveling with a high-level carry.
- **Dead-End Side Cave Exit (`Abyss_Intro`):** In `ZoneExplorerTask`, when `returnLocal == null` inside `Abyss_Intro` (`Lightless Passage`), take the targetable `Normal` exit back to `G2_5_1` (`Mastodon Badlands`), excluding `Abyss_Hub`.
- **Follower `MechanicTracker` Isolation (`ShouldAllowFollowerMechanicReturn`):** In `PartyFollowLeader` mode, `MechanicTracker` must ONLY allow `"GroundLoot"` (never chase `RitualAltar`, `Delirium`, `Breach`, `Brequel`, `Runeshape`, `ExpeditionDetonator`, `SpecialChest`, or `AbyssalDepths` away from the leader). Otherwise the follower ping-pongs between the POI and `PartyFollowTask` even when the leader is standing still.

## 5. Silent Bot-to-Bot Team IPC & Autonomous Waypoint Taxi (`/api/team/*`)
- **Transport:** Loopback-only HTTP on `MarketBridgeService` (`GET /api/team/state`, `POST /api/team/command`, `POST /api/team/heartbeat`) with optional `X-Team-Token` (`EnableTeamIpc`, `TeamPeerBridgeUrl`, `TeamAuthToken`, `WaypointTaxiReplyInPartyChat: false`).
- **No External `await` Inside DPB2 `Coroutine`:** Never `await HttpClient.SendAsync(...)` inside `MainCoroutine` or `ITask` (throws `CoroutineBehaviorException: "No continuation was queued"`). Pump all outbound HTTP via a background `System.Threading.Timer` + `ConcurrentQueue` inside `MarketBridgeService`, and keep `ITask.Run()` limited to enqueueing requests and reading cached snapshots.
- **Field-Zone Portal-to-Town & Fast Backoff:** When `!isInTown && !isInHideout && ObjectManager.Waypoint == null`, open a Town Portal, wait `FinishCurrentAction(false)` + settle delay, and filter specifically for `"Town Portal"` (never click a portal whose `Name` matches `currentAreaName`). Always populate `LastTaxiError` on `UnavailableOrFailed` so `TeamTaxiClientTask` backs off in `< 1s` instead of waiting `60s`.
- **Known Follow-Up:** After a failed taxi warp from town, consider a short cooldown before `PartyFollowTask` swirls back to the field zone to avoid `LoopWatchdog` `ZONE_PINGPONG`.

## 6. Hardware Ceiling & OpSec (`i9-13900K`, `31.69 GiB` RAM, `RTX 3070 8 GiB VRAM`)
- Monitor MultiABF `/metrics/current` alongside `:5100`/`:5101` (`VRAM > 7.4 GiB` or `Commit > 45 GiB` → flag warning; drop `Texture Quality` to `Low` or `1024×576` before crashes).
- 2 clients run comfortably; do not scale past 3–4 without raising NVMe pagefile (and 6+1 requires `64–128 GiB` RAM + `16–24 GiB` VRAM GPU).
- Keep continuous account sessions `<= 12h`.


## Supervisor Slot Log, Filter & Restart Gotchas (`2026-12-25`)
- **Active Slot Logs & Plugins:** Read logs from `Dpb2Supervisor\Dpb2Supervisor.App\bin\Release\net10.0-windows\slots\<slot>\dpb\Logs\` (verify via `Logger.FileName`), NOT `DPB2_Live\Logs\`. Always sync compiled `.dll`/`.cs`/`.json` to **both** `DPB2_Live\Plugins\<Ext>\` and `slots\<slot>\dpb\Plugins\<Ext>\`.
- **Local `.filter` Visibility:** PoE2's Item Filter dropdown reads from `%USERPROFILE%\Documents\My Games\Path of Exile 2\` — copy `.filter` updates there **in addition to** `slots\<slot>\Documents\My Games\Path of Exile 2\`.
- **Sequential Multi-Slot Restart:** `POST http://localhost:5150/api/control/restart-dpb2` restarts **both** slots sequentially. Verify both PIDs via `Get-CimInstance Win32_Process -Filter "Name='DreamPoeBot.exe'"`.
- **Renamed Supervisor Slots & DPB2 Profile Pills (`2026-12-26`):**
  - `slot-1` → **`mule`** (`DisplayName: "Mule"`, `:5100`, `slots\mule\dpb\Settings\Mule`, `Global\mule.json`, `credentials\mule.bin`, `<MuleChar>` / `<mule-account>@example.com`, `SquirechairRoutine`).
  - `trademule` → **`main`** (`DisplayName: "Main"`, `:5106`, `slots\main\dpb\Settings\Main`, `Global\main.json`, `credentials\main.bin`, `<MainChar>` / `<main-account>@example.com`, `ForbiddenRitesRoutine`).
  - `scripts\Restore-WindowLayout.ps1` and `config\window-layout.json` both target `@("mule", "main")`.
- **DPAPI Credential Entropy on Slot Rename (`SlotCredentialStore.cs`):** `ProtectedData.Protect`/`Unprotect` uses `Dpb2Supervisor.SlotCred:<slotId.ToLowerInvariant()>` as `optionalEntropy`. Always re-encrypt `credentials\<old>.bin` → `<new>.bin` in memory from old entropy to new entropy whenever renaming a `SlotId` (otherwise `/bot/login` throws `CryptographicException` / HTTP 500).
- **Hardened Login & Exact Character Select (`HttpMcpEvalClient.BuildMenuRecoveryScript`):** Never fall back to `Characters.FirstOrDefault()` when `characterName` is specified (prevents logging into `<AltChar1>`/`<AltChar2>` on `<main-account>@example.com`), and always guard `LoginState.Login(...)` with `LokiPoe.IsInLoginScreen && !LokiPoe.LoginState.IsConnecting`.
- **`Invoke-McpEval.ps1` Flag Trap:** Uses **`-Url "http://127.0.0.1:5106/mcp"`**, NOT `-Port 5106` (passing `-Port` silently hits the default `:5100/mcp` and makes both slots report the same PID).
- **Legacy Single-Slot Auto-Healer vs API v2:** On cold start, `SupervisorHostedService` can launch an unmanaged `PathOfExile.exe` without `--nopatch`. Pause it via `POST /api/control/pause` before driving `mule`/`main` via `/api/v2/slots/*`.

## Dual-Bot Role-Swap, Co-op Revive & Safe-Follow Lessons (`2026-12-27`)
- **Separate `"Revive"` Entity Hover:** PoE2's downed-teammate prompt is a separate `NetworkObject` (`Name == "Revive"`, distinct `Id` from `downedAlly.Id`). Always look up the `"Revive"` object near `downedAlly.Position`, verify `CurrentTarget?.Name == "Revive"`, and abort LMB if `!reviveHovered`.
- **Clear-Before-Revive & Downed-Ally Anchor (`Task.Resurrection.cs` / `Task.Combat.cs`):**
  - Clear hostiles within **`48f` of self / `45f` of downed ally** before holding LMB (narrower `32f/28f` causes repeated interrupt loops).
  - Reset `_coopReviveProgressSw` whenever `closeHostiles > 0` so combat time never triggers `ShouldSkipUnreachableAllyRevive` (`UnreachableAllyCooldownMs = 5000`).
  - Anchor `CombatTask` to a dead teammate (`<= 180f`): refuse to chase stragglers `> 70f` from the body and boost pull priority `+2` within `55f`.
- **Leader-Strong / Follower-Weak Leash & Reverse Bodyguard:**
  - When `leaderHpPct >= 75f` (and `!nearCoopLift`), do **not** let `Bodyguard snap` drag a squishy follower inside `FollowDistance` (`24f`); hold `followMax = settings.FollowDistance` (`38f` preserves ~40 dm Banner/Sceptre auras).
  - In `CombatTask` (Leader), check `ObjectManager.GetObjectsByType<Player>()` for any alive teammate `<= 120f` with `HealthPercent < 70f` — sprint back if `> 36f`, bypass straggler skip, and boost target priority `+2` within `45f` of the ally.
- **Avoid Back-to-Back Single-Slot Restarts:** Do not call `POST /api/control/restart-dpb2?slot=mule` followed immediately by `?slot=main` while both PoE2 clients run — without exact PID pinning it can swap window attachments. Restart cleanly together in Hideout.
- **Co-op Map Death Modal Guard:** When `IsMap == true` and a teammate is still in the same zone (`PartyHud.IsInSameZone`), click `CANCEL` on `"Respawn in New Area"` instead of returning to Hideout.
- **`Invoke-McpEval.ps1` Script Path & SDK Signature Notes:** Live script path is `scripts/Invoke-McpEval.ps1` (not inside `.agents/skills/...`). `Skill.Time`, `LokiPoe.Me.PassiveSkillIds`, and `LokiPoe.InGameState.ActiveQuests` do not exist in `DreamPoeBot.dll`.

## Host Parity, `Resume Heal` & Filter Tightening (`2026-12-30`)
- **DPB2 Host Upgrade & `CATALOG_START_FAILED` Triage:** Keep `DPB2_Live`, `slots\main\dpb`, and `slots\mule\dpb` on the same `DreamPoeBot.dll` version (with stack fully closed, copy root host files from `DPB2_Live`, preserve `Settings\`, `Plugins\`, `Logs\`, `JitProfiles\`, `CompiledAssemblies\`, and `MapSessionStateCache.json`, and remove stale `.dreamupdate\` folders causing `apply_helper_not_ready`). On `CATALOG_START_FAILED`, check live `PathOfExile.exe` PIDs and Windows Application Error events (`0xc0000005`) before assuming a hook bug.
- **Leave Legacy `Resume Heal` Paused in Orchestrator Mode:** The orange **`Resume Heal`** button (`POST /api/control/resume`) enables the legacy single-slot auto-healer (`_manualPause = false`). Leave it **paused** (showing `Resume Heal`) when managing `Main` & `Mule` via the Orchestrator cards so it doesn't launch unmanaged `PathOfExile.exe` or collide with manual logins/hot-reloads.
- **Native `.filter` Tier Rules & Slot Sync:** `DreamPoeBot.dll` does not expose `Item.Tier` on `Item`; use native PoE2 `.filter` rules (`UnidentifiedItemTier >= 4` for bulky `2x3`/`2x4` Rares, `WaystoneTier < 14` hidden in `AreaLevel >= 75`) in `ItemFilters\Shared_Lich_Squire_Meta_1_0.filter`. Sync `.filter` updates into `slots\{main,mule}\Documents\My Games\Path of Exile 2\` in addition to `Sync-ItemFilters.ps1`, and click **Reload** in PoE2 Options → Game → Item Filter.
