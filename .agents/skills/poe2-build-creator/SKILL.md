---
name: poe2-build-creator
description: >-
  Interactive PoE2 Build Creator & Recommender skill. Helps users choose a build via a 4-question
  guided interview or import any PoB2 share code, XML, pobb.in link, Mobalytics PoE2 URL, or
  poe.ninja/poe2/builds URL to generate a full Build Bundle (BuildProfiles/*.json, docs/builds/*.md
  build guide, recommended IRoutine, ItemFilter, and Dpb2CliArguments).
---

# PoE2 Build Creator & Recommender (`poe2-build-creator`)

Use this skill whenever a user asks to **create a build**, **choose/recommend a build to try**, or **import a PoB2 / `pobb.in` / Mobalytics / `poe.ninja` link** into `DPB2Project`.

## 1. Two Entrypoints

1. **Interactive / Scriptable PowerShell Wizard (`scripts/New-Poe2Build.ps1`)**:
   - Run `.\scripts\New-Poe2Build.ps1` with no arguments for the interactive menu, or pass `-Mode Recommend|PobCode|Xml|Pobbin|Mobalytics|PoeNinja` + `-Source`.
2. **AI-Guided Build Wizard (In Chat)**:
   - Follow the exact workflow below, combining existing skills ([`poe2-mobalytics-builds`](../poe2-mobalytics-builds/SKILL.md), [`poe2-ninja-builds`](../poe2-ninja-builds/SKILL.md), and [`poe2-pob-redux`](../poe2-pob-redux/SKILL.md) when `:7315` is online).

## 2. Guided Recommendation Flow (When User Has No Link Yet)

Ask up to **4 quick questions** (one at a time or in a compact prompt):
1. **Playstyle / Class**: Caster, Minion, Melee / Autobomber, or Bow / Crossbow
2. **Primary Goal**: League Start (Campaign → Maps), Bossing, Juiced Mapping, or Party / Support
3. **Budget**: Starter / SSF, Mid, or High / CI
4. **Bot-Readiness**: Proven dedicated routine (`ForbiddenRitesRoutine` / `SquirechairRoutine`) vs. experimental class profile

Match against [`BuildProfiles/`](../../../BuildProfiles/README.md):
- **Caster (Starter → Endgame)**: `Witch_ED_Contagion_Lich_1_0.json` (`ForbiddenRitesRoutine`)
- **Minion (Starter → CI)**: `Witch_Minion_Varashta.json` (`ForbiddenRitesRoutine`)
- **Melee / Autobomber / Party**: `Squirechair_Autobomber_1_0.json` (`SquirechairRoutine`)
- **Caster (High Budget CI)**: `Sorceress_Spark_CoC_Stormweaver.json` (`ForbiddenRitesRoutine`)
- **Experimental Profiles**: `Ranger_LightningArrow_Deadeye.json`, `Mercenary_Crossbow_Witchhunter.json`, `Monk_TempestFlurry_Invoker.json`, `Warrior_Sunder_Titan.json`

## 3. Link / Code Import Flow

- **PoB2 Share Code / XML / `pobb.in`**: Run `.\scripts\New-Poe2Build.ps1 -Mode Pobbin|PobCode|Xml -Source "<input>" -ProfileName "<Name>"`.
- **Mobalytics URL (`mobalytics.gg/poe-2/builds/...`)**: Use [`poe2-mobalytics-builds`](../poe2-mobalytics-builds/SKILL.md) (`window.__PRELOADED_STATE__`) + `New-Poe2Build.ps1` to extract all variant tabs (Act 1–4, Early Endgame, Endgame), gem links, uniques, and passive priorities.
- **`poe.ninja/poe2/builds` URL**: Use [`poe2-ninja-builds`](../poe2-ninja-builds/SKILL.md) to extract meta consensus (support gems, spirit skills, anoints, keystones, PoB2 code).
- **PoB Redux (`http://127.0.0.1:7315/mcp`)**: Optional — if online, enrich `StatWeights` and verify Spirit/Attribute/Resistance caps automatically; if offline, emit clean standalone `BuildProfiles/<Name>.json` + `docs/builds/<Name>.md`.

## 4. Required Output Bundle

Every run should leave the user with:
1. **`BuildProfiles/<Name>.json`** — Stage-aware profile for `ForbiddenRitesBot` + `ForbiddenRitesMarketApp`.
2. **`docs/builds/<Name>.md`** — Human-readable Build Guide (gems, keystones, target uniques, weapon classes, and tuning notes).
3. **Stack Setup Snippet** — Recommended `IRoutine` (`ForbiddenRitesRoutine` or `SquirechairRoutine`), `ItemFilters/*.filter`, and `Dpb2CliArguments`.
