![DPB2Project — Path of Exile 2 & DreamPoeBot2 Tooling](docs/images/banner.jpg)

# DPB2Project — DreamPoeBot2 Community PoE2 Automation Studio

[![CI (Supervisor & MarketApp)](https://github.com/DPB2-Community/DPB2Project/actions/workflows/ci.yml/badge.svg)](https://github.com/DPB2-Community/DPB2Project/actions/workflows/ci.yml)
[![.NET 10](https://img.shields.io/badge/.NET-10.0--windows-512BD4)](#prerequisites)
[![DPB2](https://img.shields.io/badge/DPB2-0.4.5.104%2B-C89B3C)](#prerequisites)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

Community release of our **Path of Exile 2 (PoE2)** extension suite, autonomous supervisor, Trade2 market companion, stage-aware build profiles, developer starter kit, and AI-agent knowledgebase for **DreamPoeBot2 (DPB2)**.

> **Important Legal & Proprietary Notice:**
> Proprietary DreamPoeBot2 binaries (`DreamPoeBot.exe`, `DreamPoeBot.dll`, `SoftMagic.dll`, `log4net.dll`, `Newtonsoft.Json.dll`) and Path of Exile 2 game files are **not** included in this repository. You must supply your own licensed DPB2 installation (`0.4.5.104+`).

> [!CAUTION]
> **Disclaimer & Risk Notice — Use at Your Own Risk:**
> Automated gameplay and third-party automation tools are against Path of Exile 2's Terms of Service and carry a **real risk of temporary suspension or permanent account ban**. Features such as [`Humanizer.cs`](DPB2BotSuite/DPB2CoreBot/Humanizer.cs) and [`PlayScheduler.cs`](Dpb2Supervisor/Dpb2Supervisor.Core/State/PlayScheduler.cs) do **not** guarantee immunity from detection.
> By downloading, building, or running any part of `DPB2Project`, you acknowledge that you fully understand these risks and accept **sole responsibility** for your accounts. The authors and contributors assume **no liability or responsibility** for any account bans, losses, or damages resulting from the use of this software. Provided for educational and research purposes.

---

## Start Here by Role

| I want to... | Go to |
| :--- | :--- |
| **Run the PoE2 bot & supervisor** | [What You Need to Update](#what-you-need-to-update--supply) → [Quick Start](#quick-start-build-configure--first-launch) |
| **See what works, needs testing, or has known issues** | [`STATUS.md`](STATUS.md), [`docs/FEATURE_PARITY_MATRIX.md`](docs/FEATURE_PARITY_MATRIX.md) & [GitHub Issues](https://github.com/DPB2-Community/DPB2Project/issues) |
| **Verify the full build, boundary & smoke suite** | [Verification & Smoke Check](#verification--smoke-check) |
| **Explore the Supervisor Web Portal (`:5150`)** | [`docs/SUPERVISOR_PORTAL_GUIDE.md`](docs/SUPERVISOR_PORTAL_GUIDE.md) |
| **Understand the Bot, Routine & Mover** | [`DPB2BotSuite/README.md`](DPB2BotSuite/README.md) |
| **Set up or customize with my own AI** | [`AI_ONBOARDING.md`](AI_ONBOARDING.md) & [`llms.txt`](llms.txt) |
| **Learn DPB2 Plugins (`IPlugin`) & C# extensions** | [`DPBMcpEval/README.md`](DPBMcpEval/README.md), [`dpb2-academy-starter/README.md`](dpb2-academy-starter/README.md) & [`knowledgebase/README.md`](knowledgebase/README.md) |
| **Browse PoE2 1.0 meta & twink builds (50 builds + AI-01)** | **[`AI-01: The Ironclad Automaton`](docs/builds/ai-01-ironclad-automaton.md)** · [`50 Meta & Twink Builds`](docs/builds/poe2-1-0-meta-50-builds.md) · [`Twink Leveling Matrix`](docs/builds/twink-leveling-matrix-1-0.md) |
| **Contribute code, profiles, or fixes** | [`CONTRIBUTING.md`](CONTRIBUTING.md) & [`AGENTS.md`](AGENTS.md) |

---

## What Everything Does & How It Works

```mermaid
flowchart LR
    Sup["Dpb2Supervisor<br/>(WPF + HTTP :5150)"] -->|"Launches & monitors"| DPB2["DreamPoeBot2 Host"]
    Sup -->|"Launches & monitors"| PoE2["PathOfExile.exe (PoE2)"]
    Sup -->|"Launches"| Market["DPB2MarketApp<br/>(Trade2 + Proxy)"]
    DPB2 -->|"Hosts"| Suite["DPB2BotSuite<br/>Bot · Routine · Mover"]
    Suite <-->|"Local HTTP bridge"| Market
    Market <-->|"MCP :7315"| PoB["pob-redux<br/>(Optional PoB2)"]
    Suite -->|"Reads profiles"| Profiles["BuildProfiles/*.json"]
```

| Component | What It Does | Docs |
| :--- | :--- | :--- |
| **`DPB2BotSuite/`** | Core DPB2 C# extensions: **`DPB2CoreBot`** (`IBot` + task pipeline for campaign, endgame mapping, loot triage, auto-crafting, gem engraving, passives, Sekhemas/Chaos/Expedition, Ange `MerchantUI`, whisper trade & `PartyFollow`), **`LichChaosRoutine`** (`IRoutine` for Witch ED/Contagion/Minion), **`SquirechairRoutine`** (`IRoutine` for Duelist Squirechair Autobomber), and **`DPB2PathMover`** (`IPlayerMover`). | [`DPB2BotSuite/README.md`](DPB2BotSuite/README.md) |
| **`DPBMcpEval/`** | Live DPB2 **`IPlugin`** (`McpEvalPlugin`) exposing HTTP/MCP endpoints (`:5100/mcp`) for `@poe` structured stash/inventory control, live health telemetry, and `Dpb2Supervisor` integration. | [`DPBMcpEval/README.md`](DPBMcpEval/README.md) |
| **`Dpb2Supervisor/`** | `.NET 10` WPF + Tray supervisor (`App`, `Core`, `Web`, `Tests`). Launches PoE2 & DPB2, tails logs, detects stalls/deaths/crashes, and exposes the React Web Portal + HTTP control API (`:5150`). | [`Dpb2Supervisor/README.md`](Dpb2Supervisor/README.md) |
| **`DPB2MarketApp/`** | WPF companion app for PoE2 Trade2 Instant Buyout searching, flip scanning, Faustus currency exchange syncing, and PoB Redux upgrade evaluation. | [`DPB2MarketApp/README.md`](DPB2MarketApp/README.md) |
| **`BuildProfiles/`** | **19 stage-aware PoE2 1.0 build JSONs** across all 10 classes (Duelist, Shadow, Monk, Mercenary, Ranger, Huntress, Warrior, Witch, Sorceress, Druid) driving stat weights, passive notables, `WeaponGoal`/`Rewards`/`TrialBefore`, skill priorities, and upgrade gates. Featured: **[AI-01: Ironclad Automaton](docs/builds/ai-01-ironclad-automaton.md)** · **[50 Meta & Twink Builds](docs/builds/poe2-1-0-meta-50-builds.md)** · **[Twink Leveling Matrix](docs/builds/twink-leveling-matrix-1-0.md)**. | [`BuildProfiles/`](BuildProfiles/) |
| **`dpb2-academy-starter/`** | 8 minimal starter C# projects (`AcademyBot`, `AcademyRoutine`, `AcademyMover`, `AcademyObserver`, `AcademyNearbyAlert`, `AcademySettings`, `AcademyTasksBot`, `AcademyWorkshop`). | [`dpb2-academy-starter/README.md`](dpb2-academy-starter/README.md) |
| **`scripts/`** | PowerShell & Python utilities for building/reloading extensions, exporting PoB2 profiles, tailing logs, and zero-token monitoring ([`Watch-Dpb2Session.ps1`](scripts/Watch-Dpb2Session.ps1)). | [`scripts/`](scripts/) |
| **`.agents/` & `knowledgebase/`** | 15 modular AI skills, engineering rules ([`AGENTS.md`](AGENTS.md)), and deep-dive PoE2/DPB2 SDK documentation. | [`knowledgebase/README.md`](knowledgebase/README.md) |

### `DPB2CoreBot` Task Pipeline

```mermaid
flowchart TD
    Tick["IBot.Tick / Coroutine Loop"] --> Guard{"InGame & ProcessHook Enabled?"}
    Guard -->|No| Wait["Yield / Wait"]
    Guard -->|Yes| Survival["Resurrection · Flask & Defense"]
    Survival --> Combat["Combat · ThreatSense Dodge"]
    Combat --> Loot["Loot Triage (RenderArt & Weights)"]
    Loot --> Town["Town: Identify/Equip · Vendor/Stash · Gems · Passives"]
    Town --> Content["Campaign Router / Endgame MapDevice / Sekhemas / TradeSeller"]
```

---

## What You Need to Update / Supply

Before building or running, review these items:

1. **Your DPB2 Installation (Required to build `DPB2BotSuite`)**:
   - Place your DPB2 folder at `.\DPB2_Live\` (gitignored), **or** pass `-p:DpbDirectory="C:\Path\To\Your\DPB2"` when running `dotnet build`.
   - [`DPB2BotSuite/Directory.Build.props`](DPB2BotSuite/Directory.Build.props) references `DreamPoeBot.dll`, `log4net.dll`, and `Newtonsoft.Json.dll` with `<Private>false</Private>` and deploys compiled `.dll` + `.cs` files into `DPB2_Live\Plugins\<ExtensionName>\`.
2. **Supervisor Configuration (`Dpb2Supervisor`)**:
   - Copy [`Dpb2Supervisor/Dpb2Supervisor.App/appsettings.example.json`](Dpb2Supervisor/Dpb2Supervisor.App/appsettings.example.json) → `appsettings.json`.
   - Update **`Poe2ExePath`**, **`Dpb2Dir`**, **`ReportsDir`**, and **`PlaySchedule.TimeZoneId`** (defaults to `"GMT Standard Time"`).
3. **Optional Workspace Data Path (`DPB2_WORKSPACE`)**:
   - [`WorkspacePathResolver.cs`](DPB2BotSuite/DPB2CoreBot/WorkspacePathResolver.cs) automatically discovers `BuildProfiles/` and optional data files by walking up from `DPB2_Live\` or checking `DPB2_WORKSPACE`.
   - If your `DPB2_Live\` folder lives outside the cloned repo, set `DPB2_WORKSPACE=C:\Path\To\DPB2Project` (or copy `BuildProfiles/` and `CustomLandmarks.json` into `DPB2_Live\Plugins\DPB2CoreBot\`).
4. **League, Build Profile & Trade2 Settings**:
   - Set your PoE2 league (`ActiveTrade2League`) and merchant tab (`MerchantTabIndex`) in `DPB2CoreBot` settings inside DPB2 (see [`DPB2BotSuite/README.md`](DPB2BotSuite/README.md) for the full settings table).
   - If using live Trade2 features in `DPB2MarketApp`, enter your own `POESESSID` at runtime in the app UI (never commit it to git).
   - Pick a profile in [`BuildProfiles/`](BuildProfiles/), or launch the interactive **Build Creator** (4-question recommender or PoB2 / `pobb.in` / Mobalytics / `poe.ninja` importer → generates profile + `docs/builds/*.md` guide):
     ```powershell
     .\scripts\New-Poe2Build.ps1
     ```
   - *(Optional)* Refresh live economy rates into a local snapshot using `.agents\skills\dpb2-crafting-and-economy\scripts\Fetch-Poe2EconomySnapshot.ps1`.

---

## Humanization & Play/Sleep Scheduling

`DPB2Project` includes human-like timing and scheduling at two layers:

1. **In-Game Input Humanization ([`Humanizer.cs`](DPB2BotSuite/DPB2CoreBot/Humanizer.cs))**:
   - **Gaussian & Jittered Delays**: `GaussianSleepAsync` and `SleepRangeAsync` replace fixed bot ticks with natural reaction variance.
   - **Curved Bezier Mouse Paths**: `HumanClickLmbAsync` moves the cursor along a 4–8 step quadratic Bezier arc with `±1px` micro-noise and randomized pre/post-click pauses (`12–28ms` / `45–105ms`).
   - **Hideout Micro-Breaks**: `HideoutMicroBreakTracker` inserts 5–20s pauses every 15–30 minutes.
2. **Daily Play / Break / Sleep Scheduler ([`PlayScheduler.cs`](Dpb2Supervisor/Dpb2Supervisor.Core/State/PlayScheduler.cs))**:
   - `Dpb2Supervisor` runs a randomized daily schedule (morning wake, midday & evening breaks, overnight sleep, extended Fri/Sat hours) with `±20–45 min` boundary jitter + random seconds (never `:00` exact).
   - **To change your timezone or disable scheduling**, edit `PlaySchedule` in `Dpb2Supervisor/Dpb2Supervisor.App/appsettings.json`:
     - **`TimeZoneId`**: Defaults to `"GMT Standard Time"` (UK). Change to any Windows/IANA timezone (e.g. `"Eastern Standard Time"`, `"Pacific Standard Time"`, `"W. Europe Standard Time"`, `"AUS Eastern Standard Time"`, `"America/New_York"`).
     - **`Mode`**: `"Auto"` (scheduled), `"ForcePlay"` (24/7 override), or `"ForceSleep"`.
     - **`Enabled`**: `false` to disable the scheduler completely.

---

## `@poe` Live In-Game Operator (`DPBMcpEval`)

When DPB2's autonomous bot loop is stopped (`BotRunning == false`), you can control or inspect your running Path of Exile 2 client directly from AI chat using **`@poe`** (backed by [`DPBMcpEval`](DPBMcpEval/README.md) on `http://localhost:5100/mcp` and [`scripts/Invoke-McpTool.ps1`](scripts/Invoke-McpTool.ps1)):

- **Read-Only Queries**: `get_health`, `list_open_uis`, `get_inventory`, `get_nearby_entities`, and `get_stash_info`.
- **Safe Direct Actions**: `switch_stash_tab`, `stash_withdraw` (exact split-stack count), and `stash_deposit`.
- **Safety Guarantees**: Enforces `InGame == true`, `IsDead == false`, and `BotRunning == false` before any mutating action, serializes inputs with `SemaphoreSlim`, rolls back stranded cursor items on failure, and always clears `ProcessHookManager` key states in `finally`.
- **Routing & Skill**: [`.agents/rules/poe-operator.md`](.agents/rules/poe-operator.md) + [`.agents/skills/poe-in-game-operator/SKILL.md`](.agents/skills/poe-in-game-operator/SKILL.md).

---

## Prerequisites

### Required vs. Optional
- **Required**: **Windows 10/11 (64-bit)**, **.NET 10 SDK** (`net10.0-windows`), **Path of Exile 2**, and **DreamPoeBot2** (minimum `0.4.5.104+`, actively tested on `0.4.6.16+`).
- **Recommended**: **`Dpb2Supervisor`** (manages launches, health monitoring, play/sleep schedules, and incident reports).
- **Optional**: **`DPB2MarketApp`** (Trade2 buyouts/flipping), **`PoB Redux`** (`pob-redux` MCP for DPS/EHP upgrade math), and **`MultiABF`** (2nd trade-mule client).

---

## Quick Start: Build, Configure & First Launch

### Fastest Option: 1-Command Setup Wizard
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\Setup-Dpb2Project.ps1"
```
This checks `.NET 10 SDK`, locates `PathOfExile.exe` & `.\DPB2_Live\`, sets your local `TimeZoneId` + starting `IRoutine`, writes `appsettings.json`, builds the stack, and syncs item filters.

---

### Manual Step-by-Step

```mermaid
flowchart TD
    A["1. Clone Repo & Supply DPB2<br/>(.\DPB2_Live\ + .NET 10 SDK)"] --> B{"2. Pick or Create a Build"}
    B -->|"AI Assistant"| C["AI_ONBOARDING.md<br/>Setup + Build Creator prompt"]
    B -->|"PowerShell Wizard"| D["scripts\New-Poe2Build.ps1<br/>4 questions or PoB2 / pobb.in / Mobalytics / poe.ninja"]
    C --> E["3. Configure & Build<br/>appsettings.json + dotnet build + Sync-ItemFilters.ps1"]
    D --> E
    E --> F["4. First Launch<br/>.\scripts\Start-Supervisor.ps1"]
    F --> G["5. Open Web Portal<br/>http://localhost:5150/ (12 Live Tabs)"]
```

### Step 1: Build & Test `Dpb2Supervisor` (No DPB2 binaries required)
```powershell
dotnet test Dpb2Supervisor\Dpb2Supervisor.Tests\Dpb2Supervisor.Tests.csproj -c Release
dotnet build Dpb2Supervisor\Dpb2Supervisor.App\Dpb2Supervisor.App.csproj -c Release
```

### Step 2: Configure `Dpb2Supervisor`
1. Copy [`Dpb2Supervisor/Dpb2Supervisor.App/appsettings.example.json`](Dpb2Supervisor/Dpb2Supervisor.App/appsettings.example.json) → `Dpb2Supervisor/Dpb2Supervisor.App/appsettings.json`.
2. Fill in **`Poe2ExePath`**, **`Dpb2Dir`**, **`ReportsDir`**, and **`PlaySchedule.TimeZoneId`**.
3. For **Witch**, keep `--routine:LichChaosRoutine` in `Dpb2CliArguments`; for **Duelist (Squirechair)**, set `--routine:SquirechairRoutine`.

### Step 3: Build `DPB2BotSuite` (& Optional Filter Sync)
If DPB2 is at `.\DPB2_Live\`:
```powershell
dotnet build DPB2BotSuite\DPB2BotSuite.sln -c Release
```
If DPB2 is elsewhere on your PC:
```powershell
dotnet build DPB2BotSuite\DPB2BotSuite.sln -c Release -p:DpbDirectory="C:\Path\To\Your\DPB2"
```
*(Optional)* Sync the staged PoE2 loot filters to `Documents\My Games\Path of Exile 2\`:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\Sync-ItemFilters.ps1"
```

### Step 4: First Launch (Interactive Desktop Session)
Launch **`Dpb2Supervisor.App`** from Windows Explorer or an interactive PowerShell window (never from a headless background shell, because `SoftMagic.dll` requires the active desktop session):
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\Start-Supervisor.ps1"
```
Then open **`http://localhost:5150`** in your browser for the live Supervisor dashboard (see [`docs/SUPERVISOR_PORTAL_GUIDE.md`](docs/SUPERVISOR_PORTAL_GUIDE.md) for a visual guide to all 12 portal sections), or launch `DreamPoeBot.exe` directly and select **`DPB2CoreBot`**, **`LichChaosRoutine`** or **`SquirechairRoutine`**, and **`DPB2PathMover`**.

### Optional: Build `DPB2MarketApp`
```powershell
dotnet build DPB2MarketApp\DPB2MarketApp.csproj -c Release
```

---

## Verification & Smoke Check

Run the canonical end-to-end verification suite (R1 SDK/boundary scan, Release builds + dual-SDK compile check, `Dpb2Supervisor.Tests`, `DPB2BotSuite.Tests`, `EmpiricalTests`, `Test-WatchDpb2Session.ps1`, and deployment/reflection/HTTP smoke checks):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\Verify-Dpb2Stack.ps1"
```

- Pass `-NoDeploy` if `DreamPoeBot.exe` is currently running and holding locks on `DPB2_Live\Plugins\`:
  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\Verify-Dpb2Stack.ps1" -NoDeploy
  ```
- Pass `-DpbDirectory "<path>"` to target an alternate official DPB2 `0.4.5.104+` folder.
- Standalone checks:
  - **R1 SDK & boundary scan**: `powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\Test-R1Boundary.ps1"`
  - **Deployment, `.NET 10` reflection, JSON/filter & ephemeral Supervisor smoke check**: `powershell -NoProfile -ExecutionPolicy Bypass -File "scripts\Test-DeploymentSmoke.ps1"`
- Full capability, knowledgebase, evidence, and test traceability: [`docs/FEATURE_PARITY_MATRIX.md`](docs/FEATURE_PARITY_MATRIX.md).

---

## Tweaking, Creating & Sharing

| Goal | Where to Go |
| :--- | :--- |
| **Tweak bot/routine settings** | In DPB2 (`DPB2CoreBot` settings: `LifeFlaskPercent`, `MinKeepRareScore`, `ActiveTrade2League`) or **`http://localhost:5150/#config`** (Watchdog/thresholds) & **`#schedule`** (play/sleep timezone). |
| **Create or import a build** | Run **`.\scripts\New-Poe2Build.ps1`** (4-question recommender or PoB2 / `pobb.in` / Mobalytics / `poe.ninja` import) → outputs `BuildProfiles/<Name>.json` + `docs/builds/<Name>.md`. |
| **Create a new C# plugin or task** | Start from [`dpb2-academy-starter/`](dpb2-academy-starter/README.md) (`AcademyObserver`, `AcademyNearbyAlert`) + [`.agents/skills/dpb2-extension-dev/`](.agents/skills/dpb2-extension-dev/SKILL.md). |
| **Report a bug directly from the stack** | Open **`http://localhost:5150/#incidents`** and click **`Report on GitHub`** — auto-sanitizes paths/secrets and opens a pre-filled [Bug Report](https://github.com/DPB2-Community/DPB2Project/issues/new/choose). |
| **Share a BuildProfile, fix, or PR** | Open a Pull Request using [`.github/pull_request_template.md`](.github/pull_request_template.md) or post in [Issue #1 (Testing)](https://github.com/DPB2-Community/DPB2Project/issues/1). |

---

## Troubleshooting

| Issue | Cause & Fix |
| :--- | :--- |
| **`DreamPoeBot.dll` not found during build** | Pass `-p:DpbDirectory="C:\Path\To\Your\DPB2"` or place your DPB2 files in `.\DPB2_Live\`. |
| **`InjectionFailed (10)` on launch** | `SoftMagic.dll` requires an interactive Windows desktop session. Launch `DreamPoeBot.exe` or `Dpb2Supervisor.App.exe` from your desktop/Explorer, not a headless background shell. |
| **Plugin fails to load in DPB2** | Each plugin must live in `Plugins\<Name>\<Name>.dll` alongside its `.cs` files, and must **not** copy `DreamPoeBot.dll`, `log4net.dll`, or `Newtonsoft.Json.dll` into the plugin folder (`<Private>false</Private>`). |
| **World labels (Stash/Checkpoints) misclick** | Ultrawide resolutions with black sidebars shift viewport coordinates relative to the window origin. Use a standard `16:9` or `4:3` PoE2 window. |

---

## Using Your Own AI Assistant with This Repo

Want to use **Antigravity, Cursor, Claude, ChatGPT, or Copilot** to configure, customize, or extend `DPB2Project`?
See **[`AI_ONBOARDING.md`](AI_ONBOARDING.md)** for a copy-pasteable setup prompt and **[`llms.txt`](llms.txt)** for the machine-readable repo index.

---

## Acknowledgments & Data Sources

- **[DreamPoeBot2 (`dreampoebot.com`)](https://dreampoebot.com/)**: Huge thanks to the creator and developers of DreamPoeBot2 for building and maintaining the DPB2 host, SDK, and developer portal that this suite is built upon, and to **`Alcor75`** for the core DPB2 DevTools (`plg_DevTab`, `plg_UIScrapper`, `plg_ObjectExplorer`, `plg_PatherExplorer`).
- **The DPB2 & PoE2 Open-Source Community**:
  - **[PathOfBuildingCommunity / PathOfBuilding-PoE2](https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2)** — PoB2 share-code format, passive tree data, and stat-weight concepts used by `Export-Pob2BuildProfile.ps1` and `DPB2MarketApp`.
  - **[RePoE](https://github.com/brather1ng/RePoE)** — `stat_value_handlers` normalization rules used in `Poe2LootTriageEngine`.
  - **[PoE2DB (`poe2db.tw`)](https://poe2db.tw/)**, **[poe.ninja](https://poe.ninja/poe2/)**, **[poe2scout.com](https://poe2scout.com/)**, **[data.aurecueil.uk](https://data.aurecueil.uk/)**, and **[Craft of Exile 2](https://www.craftofexile.com/)** — Public PoE2 item/mod databases, currency ratios, and economy endpoints.
  - **[`ElRatto/DPBMcpEval`](https://github.com/ElRatto/DPBMcpEval)** & **[`MMMJR/MP2-Bot-DPB-POE2-`](https://github.com/MMMJR/MP2-Bot-DPB-POE2-)** — Open-source DPB2 MCP evaluation bridge and community PoE2 bot references.
  - **[`IgorBabayan/exile-lens`](https://github.com/IgorBabayan/exile-lens)** (`MIT`), **[`poe2scout/poe2scout`](https://github.com/poe2scout/poe2scout)** (`MIT`), **[`meloman766/poe2-campaign-helper-regex`](https://github.com/meloman766/poe2-campaign-helper-regex)**, and **[`juddisjudd/ggpk-explorer`](https://github.com/juddisjudd/ggpk-explorer)** — Threshold-based Waystone danger analysis, `poe2scout` API schemas, Acts 1–4 permanent bonus references, and Rust GGPK/Bundle extraction.

*(Note: `DPB2Project` is an independent community project and is not officially affiliated with or endorsed by `dreampoebot.com`, Grinding Gear Games, or any of the data providers listed above. Please open issues for `DPB2Project` in this repository rather than requesting third-party plugin support from `dreampoebot.com`.)*

---

## Contributing & License

- Contributions are welcome — please read [`CONTRIBUTING.md`](CONTRIBUTING.md) and [`AGENTS.md`](AGENTS.md) first.
- Licensed under the **[MIT License](LICENSE)**.
