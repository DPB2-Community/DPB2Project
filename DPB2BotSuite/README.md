<p>
  <img src="../docs/images/logo.png" alt="DPB2Project" width="44" align="left" />
  <strong>DPB2Project — DPB2BotSuite</strong><br/>
  <sub>
    <a href="../README.md">🏠 Home</a> ·
    <b>🤖 Suite</b> ·
    <a href="../Dpb2Supervisor/README.md">🖥️ Supervisor</a> ·
    <a href="../DPB2MarketApp/README.md">💰 MarketApp</a> ·
    <a href="../DPBMcpEval/README.md">🔌 Plugins (McpEval)</a> ·
    <a href="../BuildProfiles/README.md">🧬 Build Profiles</a> ·
    <a href="../scripts/README.md">🛠️ Scripts</a> ·
    <a href="../knowledgebase/README.md">📚 Knowledgebase</a>
  </sub>
</p>
<br clear="left"/>

# DPB2BotSuite *(DPB2 Core Bot, Routines & Path Mover)*

The core **DreamPoeBot2 (DPB2)** C# extension suite for **Path of Exile 2 (PoE2)**, targeting `net10.0-windows` (`x64`).
*(Named historically after the PoE2 Forbidden Rites league when development began — `DPB2CoreBot` is the full Campaign & Atlas bot, `LichChaosRoutine` is the Witch/Lich caster routine, and `DPB2PathMover` is the A* & dodge-roll mover.)*

> **Looking for DPB2 `IPlugin` plugins?** `DPB2BotSuite` contains the `IBot`, `IRoutine`, and `IPlayerMover` extensions; standalone **`IPlugin`** implementations live in [`../DPBMcpEval/`](../DPBMcpEval/README.md) (`McpEvalPlugin`) and [`../dpb2-academy-starter/`](../dpb2-academy-starter/README.md) (`AcademyObserver`, `AcademyNearbyAlert`).

```mermaid
flowchart LR
    DPB2["DreamPoeBot2 Host"] --> Bot["DPB2CoreBot (IBot)<br/>Tasks · Loot · Stash · Trade"]
    Bot --> Witch["LichChaosRoutine (IRoutine)<br/>Witch ED / Contagion / Minion"]
    Bot --> Duelist["SquirechairRoutine (IRoutine)<br/>Duelist Squirechair Autobomber"]
    Bot --> Mover["DPB2PathMover (IPlayerMover)<br/>ExilePather · Dodge · Unstuck"]
    DPB2 -.->|"Optional IPlugin"| Mcp["../DPBMcpEval (McpEvalPlugin)<br/>@poe · :5100/mcp"]
```

## Projects

| Project | Interface | Purpose |
| :--- | :--- | :--- |
| **`DPB2CoreBot/`** | `IBot` + `ITask` pipeline | Master bot orchestrator: campaign progression, endgame mapping, loot triage, auto-crafting, skill/gem engraving, passive allocation, Trial of the Sekhemas, Trial of Chaos, Expedition, `PartyFollow`, and Ange `MerchantUI` / whisper trade. |
| **`LichChaosRoutine/`** | `IRoutine` | Witch combat rotation (ED/Contagion/Minion), PoE2 invincible daemon filtering, ThreatSense explosion dodge-roll evasion, and spirit/curse guards. |
| **`SquirechairRoutine/`** | `IRoutine` | Dedicated Duelist Squirechair Autobomber routine (1–40 Bloodied Blade/Charged Slash → 41–55 Eviscerate → 56+ Summon Squire + Holyflame Link + Banners). |
| **`DPB2PathMover/`** | `IPlayerMover` | `ExilePather` navigation, dodge-roll traversal, and stuck recovery. |

---

## Inside `DPB2CoreBot/`

### Core & Settings
- [`DPB2CoreBot.cs`](DPB2CoreBot/DPB2CoreBot.cs) — Main `IBot` lifecycle, task manager registration, and `ProcessHookManager` session owner.
- [`DPB2CoreSettings.cs`](DPB2CoreBot/DPB2CoreSettings.cs) — User-configurable bot settings (league, merchant tab, stock caps, build profile, crafting toggles).
- [`WorkspacePathResolver.cs`](DPB2CoreBot/WorkspacePathResolver.cs) — Resolves `BuildProfiles/` and optional data files via `DPB2_WORKSPACE` or parent directory discovery.
- [`Humanizer.cs`](DPB2CoreBot/Humanizer.cs) & [`LoopWatchdog.cs`](DPB2CoreBot/LoopWatchdog.cs) — Humanized input & timing (`GaussianSleepAsync`, uniform jitter, 4–8 step quadratic Bezier mouse paths in `HumanClickLmbAsync`, `HideoutMicroBreakTracker` 5–20s breaks every 15–30 min) and stuck-loop protection.

### Engines, Services & Helpers
- [`Poe2BuildProfileEngine.cs`](DPB2CoreBot/Poe2BuildProfileEngine.cs) — Loads stage-aware JSON profiles from [`../BuildProfiles/`](../BuildProfiles/).
- [`Poe2LootTriageEngine.cs`](DPB2CoreBot/Poe2LootTriageEngine.cs) — `RenderArt` unique identification, RePoE stat normalization, and swap-constraint upgrade checks.
- [`Poe2AutoCraftingEngine.cs`](DPB2CoreBot/Poe2AutoCraftingEngine.cs) & [`Poe2CraftingAndTownLogistics.cs`](DPB2CoreBot/Poe2CraftingAndTownLogistics.cs) — Automated PoE2 currency/reforging/instilling crafting and town logistics.
- [`Poe2MarketAndMerchantEngine.cs`](DPB2CoreBot/Poe2MarketAndMerchantEngine.cs), [`Poe2BulkLiquidationService.cs`](DPB2CoreBot/Poe2BulkLiquidationService.cs), [`Poe2RuneExtractionService.cs`](DPB2CoreBot/Poe2RuneExtractionService.cs), [`CurrencyExchangeMarketApiAdapter.cs`](DPB2CoreBot/CurrencyExchangeMarketApiAdapter.cs), [`MarketBridgeService.cs`](DPB2CoreBot/MarketBridgeService.cs), & [`WhisperTradeListener.cs`](DPB2CoreBot/WhisperTradeListener.cs) — Ange `MerchantUI` repricing ladder, bulk liquidation, 4-socket rune extraction, `CurrencyExchangeUi`, market bridge, and whisper trade listener.
- [`Poe2CampaignSpeedrunRouter.cs`](DPB2CoreBot/Poe2CampaignSpeedrunRouter.cs), [`Service.Poe2RadarLandmarkScanner.cs`](DPB2CoreBot/Service.Poe2RadarLandmarkScanner.cs), & [`Layer0ExplorationGrid.cs`](DPB2CoreBot/Layer0ExplorationGrid.cs) — Act 1–6 campaign routing, landmark discovery, and Layer0 exploration grid.
- [`AtlasProgressionService.cs`](DPB2CoreBot/AtlasProgressionService.cs), [`BotLearnerService.cs`](DPB2CoreBot/BotLearnerService.cs), [`WaystoneManager.cs`](DPB2CoreBot/WaystoneManager.cs), [`WaystoneDangerThresholds.cs`](DPB2CoreBot/WaystoneDangerThresholds.cs), [`TabletManager.cs`](DPB2CoreBot/TabletManager.cs), [`MapSessionStateStore.cs`](DPB2CoreBot/MapSessionStateStore.cs), & [`MapPortalSafetyGuard.cs`](DPB2CoreBot/MapPortalSafetyGuard.cs) — Endgame Atlas, online EV learning, Waystone/Tablet management, and portal safety.
- [`PartyChatCommandListener.cs`](DPB2CoreBot/PartyChatCommandListener.cs), [`SquireGearSnapshotHelper.cs`](DPB2CoreBot/SquireGearSnapshotHelper.cs), [`DpsTracker.cs`](DPB2CoreBot/DpsTracker.cs), [`Service.LocalUiAndEntityInspector.cs`](DPB2CoreBot/Service.LocalUiAndEntityInspector.cs), [`Service.ZoneMapSnapshot.cs`](DPB2CoreBot/Service.ZoneMapSnapshot.cs), & [`SharedTaskHelpers.cs`](DPB2CoreBot/SharedTaskHelpers.cs) — Party chat commands, Squire gear snapshots, DPS tracking, and UI/map inspection helpers.

### Task Pipeline (`Task.*.cs` & `*Task.cs`)
- **Combat & Survival**: [`Task.Combat.cs`](DPB2CoreBot/Task.Combat.cs), [`Task.FlaskAndDefense.cs`](DPB2CoreBot/Task.FlaskAndDefense.cs), [`Task.Resurrection.cs`](DPB2CoreBot/Task.Resurrection.cs)
- **Exploration & Looting**: [`Task.ZoneExplorer.cs`](DPB2CoreBot/Task.ZoneExplorer.cs) *(+ `CheckpointsAndLandmarks`, `GridAndFrontier`, `TransitionsAndCampaign`)*, [`Task.LootAndInteract.cs`](DPB2CoreBot/Task.LootAndInteract.cs)
- **Town, Quest & Character**: [`Task.TownQuest.cs`](DPB2CoreBot/Task.TownQuest.cs) *(+ `Helpers`)*, [`Task.NpcDialog.cs`](DPB2CoreBot/Task.NpcDialog.cs), [`Task.TownVendorAndStash.cs`](DPB2CoreBot/Task.TownVendorAndStash.cs) *(+ `EndgameSupplies`, `GemTab`, `TriageAndUiGuards`)*, [`Task.AutoIdentifyAndEquip.cs`](DPB2CoreBot/Task.AutoIdentifyAndEquip.cs), [`Task.AutoAllocatePassives.cs`](DPB2CoreBot/Task.AutoAllocatePassives.cs), [`Task.EngraveUncutGem.cs`](DPB2CoreBot/Task.EngraveUncutGem.cs), [`Task.AutoBindSkillBar.cs`](DPB2CoreBot/Task.AutoBindSkillBar.cs)
- **Endgame, League & Party**: [`EndgameMapTask.cs`](DPB2CoreBot/EndgameMapTask.cs), [`MapDeviceTask.cs`](DPB2CoreBot/MapDeviceTask.cs), [`Task.EndgameHubUnlock.cs`](DPB2CoreBot/Task.EndgameHubUnlock.cs), [`Task.ConquerorsStronghold.cs`](DPB2CoreBot/Task.ConquerorsStronghold.cs), [`Task.SekhemasTrial.cs`](DPB2CoreBot/Task.SekhemasTrial.cs), [`TrialOfChaosTask.cs`](DPB2CoreBot/TrialOfChaosTask.cs), [`Task.ExpeditionRuneshape.cs`](DPB2CoreBot/Task.ExpeditionRuneshape.cs), [`Task.VaalTemple.cs`](DPB2CoreBot/Task.VaalTemple.cs), [`Task.TradeSeller.cs`](DPB2CoreBot/Task.TradeSeller.cs), [`Task.PartyFollow.cs`](DPB2CoreBot/Task.PartyFollow.cs), [`Task.WaypointTaxi.cs`](DPB2CoreBot/Task.WaypointTaxi.cs), [`Task.TeamTaxiClient.cs`](DPB2CoreBot/Task.TeamTaxiClient.cs)

### Data & Routine Files
- **Bot Data (`DPB2CoreBot/`)**: [`CustomLandmarks.json`](DPB2CoreBot/CustomLandmarks.json), [`PassiveTreeGraph.json`](DPB2CoreBot/PassiveTreeGraph.json), [`poe2_1_0_campaign_hooks.json`](DPB2CoreBot/poe2_1_0_campaign_hooks.json)
- **`LichChaosRoutine/`**: [`LichChaosRoutine.cs`](LichChaosRoutine/LichChaosRoutine.cs) *(+ `BossAndMechanics`, `GenericRotation`, `HazardsAndPositioning`, `SkillsAndUi`)*, [`FrameCombatSnapshot.cs`](LichChaosRoutine/FrameCombatSnapshot.cs), [`LichDecayRoutineConfig.cs`](LichChaosRoutine/LichDecayRoutineConfig.cs) & [`LichDecayRoutineConfig.json`](LichChaosRoutine/LichDecayRoutineConfig.json)
- **`SquirechairRoutine/`**: [`SquirechairRoutine.cs`](SquirechairRoutine/SquirechairRoutine.cs)

---

## Key User Settings (`DPB2CoreSettings.cs`)

Configure these inside DPB2's Settings UI for `DPB2CoreBot`:

| Setting | Purpose |
| :--- | :--- |
| `AutoExploreZone` / `TakeAreaTransitionsWhenExplored` | Zone exploration & automatic area transitions |
| `LifeFlaskPercent` / `ManaFlaskPercent` / `EnergyShieldSkillPercent` | Survival flask & ES skill thresholds |
| `AutoAllocatePassives` / `AutoStashAndVendorInTown` | Automatic passive tree allocation & town vendor/stash |
| `EnablePhilter2UniqueFilter` / `MinUniqueExaltValue` / `MinKeepRareScore` | Ground unique `RenderArt` discrimination & rare item keep threshold |
| `EnableMarketAndMerchantAutomation` / `ActiveTrade2League` / `MerchantTabIndex` | Ange `MerchantUI` & Trade2 automation for your league |
| `EnableShopRepricingLadder` / `RepriceIntervalMinutes` / `RepriceMarkdownPercent` | Automatic merchant tab decay-ladder repricing |
| `MaxWaystoneStockPerTier` / `MaxTabletStockPerType` | Endgame Waystone & Tablet stash caps |
| `EnableAutonomousTrade2HttpBuyer` / `Trade2PoeSessId` | Optional Trade2 HTTP buyer (stored locally in your DPB2 `Settings/`, never committed) |

---

## Building

```powershell
# Default (expects DreamPoeBot.dll in ..\DPB2_Live\)
dotnet build DPB2BotSuite.sln -c Release

# Custom DPB2 path
dotnet build DPB2BotSuite.sln -c Release -p:DpbDirectory="C:\Path\To\Your\DPB2"
```

See [`Directory.Build.props`](Directory.Build.props) for assembly reference and post-build plugin deployment settings.
