# PoE2 1.0 (*Conquerors of Wraeclast*) — 50 Meta & Twink Leveling Builds

> **Last Updated:** `2026-12-31`
> **Distribution:** Meta-weighted across all 10 PoE2 1.0 classes (`7+6+6+6+5+5+5+4+3+3 = 50`) using live *Conquerors of Wraeclast* trends (`poe.ninja`, Maxroll, Mobalytics).
> **Unique Validation:** Core leveling/endgame uniques referenced below were verified against `evidence/poe2-unique-renderart-catalog.json`.
> **Schema:** New top-tier `BuildProfiles/*.json` files use full 3-stage progression (`Twink_Leveling_A1_A6` → `Early_Maps` → `Endgame`) plus optional declarative fields `WeaponGoal`, `Rewards`, and `TrialBefore`. All 9 pre-existing `BuildProfiles/*.json` remain untouched.

---

## Class Distribution Summary

| Class | Count | Meta Tier | Primary Ascendancies | Full `BuildProfiles/*.json` Coverage |
| :--- | :---: | :---: | :--- | :--- |
| **Duelist** | 7 | S | Master-at-Arms, Champion, Knight | Existing: `Squirechair_Autobomber_1_0` · New: `Duelist_PerforateBleed_MasterAtArms`, `Duelist_Cyclone_MasterAtArms` |
| **Shadow** | 6 | A | Infiltrator, Assassin | New: `Shadow_ShrapnelTrap_Infiltrator`, `Shadow_ViperStrike_Infiltrator` |
| **Monk** | 6 | S | Acolyte of Chayula, Invoker, Martial Artist | Existing: `Monk_TempestFlurry_Invoker` · New: `Monk_HybridBow_Chayula` |
| **Mercenary** | 6 | S | Gemling Legionnaire, Tactician, Witchhunter | Existing: `Mercenary_Crossbow_Witchhunter` · New: `Mercenary_OilGrenade_Gemling` |
| **Ranger** | 5 | A | Deadeye, Pathfinder | Existing: `Ranger_LightningArrow_Deadeye` · New: `Ranger_Poison_Pathfinder` |
| **Huntress** | 5 | A | Ritualist, Spirit Walker, Amazon | New: `Huntress_Gloomswarm_Ritualist` |
| **Warrior** | 5 | A | Titan, Warbringer | Existing: `Warrior_Sunder_Titan` |
| **Witch** | 4 | B | Infernalist, Lich, Blood Mage | Existing: `Witch_ED_Contagion_Lich_1_0`, `Witch_ED_Contagion_Lich` · New: `Witch_MinionArmy_Infernalist` |
| **Sorceress** | 3 | B/C | Stormweaver, Chronomancer, Disciple of Varashta | Existing: `Sorceress_Spark_CoC_Stormweaver`, `Witch_Minion_Varashta` |
| **Druid** | 3 | B | Shaman, Oracle | New: `Druid_PlantOracle_Oracle` |

---

## Universal Twink Stash Baseline (Shared Across All 50 Builds)

- **Boots:** `Wanderlust` → `Seven-League Step`
- **Helm:** `Goldrim` (capped res) / `Radiant Grief` (0-button clear)
- **Body:** `Foxshade` / `Bramblejack` / `Ghostwrithe` / `Enfolding Dawn` / `Tabula`
- **Gloves:** `Lochtonial Caress` / `Facebreaker` (unarmed)
- **Rings:** `Blackheart` + `Glowswarm` → `Polcirkeln` / `Thief's Torment`
- **Amulet:** `Surefooted Sigil` → `Astramentis`

---

## 1. Duelist (7 Builds — S-Tier Meta King)

| # | Build Name | Ascendancy | CombatStyle | Twink Leveling Kit | Core Endgame Uniques / Focus | Bot Fit | Profile |
| :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- |
| 1 | **Squirechair Autobomber** | Champion | `Melee` | `Facebreaker` → `Radiant Grief` | `The Hallowed Monarch`, `Summon Squire` | ⭐⭐⭐⭐⭐ | [`Squirechair_Autobomber_1_0.json`](../../BuildProfiles/Squirechair_Autobomber_1_0.json) *(existing)* |
| 2 | **Perforate Bleed** | Master-at-Arms | `Melee` | `Facebreaker` + `Blackheart` | Non-crit Bleed scaling, high phys 2H/dual | ⭐⭐⭐⭐ | [`Duelist_PerforateBleed_MasterAtArms.json`](../../BuildProfiles/Duelist_PerforateBleed_MasterAtArms.json) *(new)* |
| 3 | **Cyclone Physical** | Master-at-Arms | `Melee` | `Facebreaker` → `Radiant Grief` | Smooth channel clear, `Astramentis` / `Headhunter` | ⭐⭐⭐⭐⭐ | [`Duelist_Cyclone_MasterAtArms.json`](../../BuildProfiles/Duelist_Cyclone_MasterAtArms.json) *(new)* |
| 4 | **Eviscerate Counter-Bleed** | Master-at-Arms | `Melee` | `Facebreaker` + `Goldrim` | `Svalinn` / `Oaksworn`, bleed duration | ⭐⭐⭐⭐ | Catalog only |
| 5 | **Trinity Dual-Wield** | Master-at-Arms | `Melee` | `Pillar of the Caged God` + `Astramentis` | Dual 2H / elemental balance | ⭐⭐⭐ | Catalog only |
| 6 | **Charged Slash Hybrid** | Knight | `Melee` | `Facebreaker` + `Wanderlust` | Charm-slot res cap, `Cloak of Flame` | ⭐⭐⭐⭐ | Catalog only |
| 7 | **Sandblast Tank** | Knight | `Melee` | `Oaksworn` + `Goldrim` | Armour/Block, `Mahuxotl`'s / `Morior Invictus` | ⭐⭐⭐⭐ | Catalog only |

## 2. Shadow (6 Builds — A-Tier New 1.0 Class)

| # | Build Name | Ascendancy | CombatStyle | Twink Leveling Kit | Core Endgame Uniques / Focus | Bot Fit | Profile |
| :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- |
| 8 | **Shrapnel & Dart Trap** | Infiltrator | `Ranged` | `Goldrim` + `Wanderlust` + `Blackheart` | Poison/Impale traps, safe off-screen clear | ⭐⭐⭐⭐ | [`Shadow_ShrapnelTrap_Infiltrator.json`](../../BuildProfiles/Shadow_ShrapnelTrap_Infiltrator.json) *(new)* |
| 9 | **Viper Strike Impale** | Infiltrator | `Melee` | `Facebreaker` + `Thief's Torment` | Dagger poison/impale, SSF-friendly | ⭐⭐⭐⭐ | [`Shadow_ViperStrike_Infiltrator.json`](../../BuildProfiles/Shadow_ViperStrike_Infiltrator.json) *(new)* |
| 10 | **Freezing Trap** | Infiltrator | `Ranged` | `Goldrim` + `Polcirkeln` | Perma-freeze & shatter, safe HC mapping | ⭐⭐⭐⭐ | Catalog only |
| 11 | **Blade of Night Burst** | Infiltrator | `Melee` | `Facebreaker` + `Seven-League Step` | High burst windows, boss-killer | ⭐⭐⭐ | Catalog only |
| 12 | **Shadow Eclipse** | Assassin | `Melee` | `Foxshade` + `Blackheart` | Shadow-step burst, dagger scaling | ⭐⭐⭐ | Catalog only |
| 13 | **Crit Dagger Spell-Hybrid** | Assassin | `Caster` | `Lifesprig` + `Ghostwrithe` | Late-game crit recovery, `Seed of Cataclysm` | ⭐⭐⭐ | Catalog only |

## 3. Monk (6 Builds — S-Tier Hybrid & Speed)

| # | Build Name | Ascendancy | CombatStyle | Twink Leveling Kit | Core Endgame Uniques / Focus | Bot Fit | Profile |
| :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- |
| 14 | **Tempest Flurry** | Invoker | `Quarterstaff` | `Facebreaker` → `Pillar of the Caged God` | `Hand of Wisdom and Action` / `Astramentis` | ⭐⭐⭐⭐ | [`Monk_TempestFlurry_Invoker.json`](../../BuildProfiles/Monk_TempestFlurry_Invoker.json) *(existing)* |
| 15 | **Low-Life Hybrid Bow** | Acolyte of Chayula | `Bow` | `Quill Rain` / `Widowhail` + `Ghostwrithe` | Chaos/ES buffer, `Original Sin` chase | ⭐⭐⭐⭐ | [`Monk_HybridBow_Chayula.json`](../../BuildProfiles/Monk_HybridBow_Chayula.json) *(new)* |
| 16 | **Chaos Ice Strike** | Acolyte of Chayula | `Quarterstaff` | `Pillar of the Caged God` + `Polcirkeln` | Freeze/chaos leech, ES/EV hybrid | ⭐⭐⭐⭐ | Catalog only |
| 17 | **Elemental Flurry Combo** | Martial Artist | `Quarterstaff` | `Facebreaker` + `Lochtonial Caress` | High-APM combo, shock/chill stacking | ⭐⭐⭐ | Catalog only |
| 18 | **Pillar Stat-Stacker** | Invoker | `Quarterstaff` | `Pillar of the Caged God` + `Astramentis` | `Morior Invictus`, `Ingenuity` | ⭐⭐⭐⭐ | Catalog only |
| 19 | **Kitoko Shock Monk** | Invoker | `Quarterstaff` | `Pillar of the Caged God` + `Kitoko's Current` | Electrocute CC for safe map clear | ⭐⭐⭐⭐ | Catalog only |

## 4. Mercenary (6 Builds — S-Tier Crossbow & Ignite)

| # | Build Name | Ascendancy | CombatStyle | Twink Leveling Kit | Core Endgame Uniques / Focus | Bot Fit | Profile |
| :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- |
| 20 | **Crossbow Witchhunter** | Witchhunter | `Crossbow` | Low-req Crossbow + `Goldrim` | Galvanic / Permafrost / Frag rounds | ⭐⭐⭐⭐ | [`Mercenary_Crossbow_Witchhunter.json`](../../BuildProfiles/Mercenary_Crossbow_Witchhunter.json) *(existing)* |
| 21 | **Oil Grenade Ignite** | Gemling Legionnaire | `Crossbow` | Low-req Crossbow + `Radiant Grief` | Gem-level ignite prolif, boss burst | ⭐⭐⭐⭐ | [`Mercenary_OilGrenade_Gemling.json`](../../BuildProfiles/Mercenary_OilGrenade_Gemling.json) *(new)* |
| 22 | **Rage-Stack Fire Cyclone** | Gemling Legionnaire | `Melee` | `Facebreaker` + `Blackheart` | Phys-to-fire spin-to-win, high rage | ⭐⭐⭐⭐⭐ | Catalog only |
| 23 | **Insta-Snipe Stat-Stacker** | Gemling Legionnaire | `Crossbow` | `Astramentis` + `Blackheart` | Attack-speed burst, `Ingenuity` | ⭐⭐⭐ | Catalog only |
| 24 | **Explosive Shot** | Tactician | `Crossbow` | Low-req Crossbow + `Foxshade` | Fast projectile clear, utility banners | ⭐⭐⭐⭐ | Catalog only |
| 25 | **Ballista Totem** | Tactician | `Crossbow` | `Goldrim` + `Wanderlust` | Hands-off turret clear & bossing | ⭐⭐⭐⭐⭐ | Catalog only |

## 5. Ranger (5 Builds — A-Tier Speed & Poison)

| # | Build Name | Ascendancy | CombatStyle | Twink Leveling Kit | Core Endgame Uniques / Focus | Bot Fit | Profile |
| :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- |
| 26 | **Lightning Arrow** | Deadeye | `Bow` | `Quill Rain` / `Widowhail` + `Foxshade` | `Headhunter`, chaining clear | ⭐⭐⭐⭐ | [`Ranger_LightningArrow_Deadeye.json`](../../BuildProfiles/Ranger_LightningArrow_Deadeye.json) *(existing)* |
| 27 | **Toxic Poison Bow** | Pathfinder | `Bow` | `Quill Rain` + `Thief's Torment` | Double-duration poison DoT, flask sustain | ⭐⭐⭐⭐⭐ | [`Ranger_Poison_Pathfinder.json`](../../BuildProfiles/Ranger_Poison_Pathfinder.json) *(new)* |
| 28 | **Ice Shot / Snipe** | Deadeye | `Bow` | `Widowhail` + `Polcirkeln` | Off-screen freeze + boss snipe | ⭐⭐⭐⭐ | Catalog only |
| 29 | **Gas Arrow Prolif** | Pathfinder | `Bow` | `Quill Rain` + `Radiant Grief` | Low-button DoT explosions | ⭐⭐⭐⭐⭐ | Catalog only |
| 30 | **Widowhail MF Speeder** | Deadeye | `Bow` | `Widowhail` + `Seven-League Step` | `Ventor's Gamble` / `Andvarius` rarity | ⭐⭐⭐⭐ | Catalog only |

## 6. Huntress (5 Builds — A-Tier Spear & Swarm)

| # | Build Name | Ascendancy | CombatStyle | Twink Leveling Kit | Core Endgame Uniques / Focus | Bot Fit | Profile |
| :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- |
| 31 | **Gloomswarm DoT** | Ritualist | `Ranged` | `Glowswarm` + `Goldrim` + `Wanderlust` | Chaos swarm DoT, top ladder share | ⭐⭐⭐⭐⭐ | [`Huntress_Gloomswarm_Ritualist.json`](../../BuildProfiles/Huntress_Gloomswarm_Ritualist.json) *(new)* |
| 32 | **Spear Field** | Ritualist | `Melee` | `Tangletongue` / low-req Spear + `Foxshade` | Fast spear AoE, high mobility | ⭐⭐⭐⭐ | Catalog only |
| 33 | **Crossbow => Monkey** | Spirit Walker | `Crossbow` | Low-req Crossbow + `Blackheart` | Companion swap at Jungle Ruins | ⭐⭐⭐⭐ | Catalog only |
| 34 | **Lightning Spear** | Amazon | `Ranged` | `Quill Rain` / `Tangletongue` + `Foxshade` | High projectile coverage, smooth maps | ⭐⭐⭐⭐ | Catalog only |
| 35 | **Companion Bleed** | Spirit Walker | `Minion` | `Enfolding Dawn` + `Astramentis` | Minion + bleed scaling, safe AFK clear | ⭐⭐⭐⭐⭐ | Catalog only |

## 7. Warrior (5 Builds — A-Tier Tank & Slam)

| # | Build Name | Ascendancy | CombatStyle | Twink Leveling Kit | Core Endgame Uniques / Focus | Bot Fit | Profile |
| :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- |
| 36 | **Sunder Slam** | Titan | `Melee` | `Facebreaker` + `Blackheart` | Giant's Blood 2H mace, heavy stuns | ⭐⭐⭐⭐ | [`Warrior_Sunder_Titan.json`](../../BuildProfiles/Warrior_Sunder_Titan.json) *(existing)* |
| 37 | **Earthshatter Totem** | Titan | `Melee` | `Chober Chaber` / `Trenchtimbre` + `Goldrim` | Safe totem slams, HC-friendly | ⭐⭐⭐⭐ | Catalog only |
| 38 | **Seismic Cry** | Warbringer | `Melee` | `Facebreaker` + `Bramblejack` | League-start phys burst, warcry loops | ⭐⭐⭐⭐ | Catalog only |
| 39 | **Armour-Break Shield** | Warbringer | `Melee` | `Oaksworn` + `Crest of Ardura` | High block tank, boss-proof | ⭐⭐⭐⭐ | Catalog only |
| 40 | **Molten Strike Giant's Blood** | Titan | `Melee` | `Facebreaker` + `Cloak of Flame` | Fire slam conversion, `Atziri's Splendour` | ⭐⭐⭐ | Catalog only |

## 8. Witch (4 Builds — B-Tier Bots, Minions & DoT)

| # | Build Name | Ascendancy | CombatStyle | Twink Leveling Kit | Core Endgame Uniques / Focus | Bot Fit | Profile |
| :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- |
| 41 | **ED/Contagion Lich (1.0)** | Lich | `Caster` | `Lifesprig` + `Ghostwrithe` + `Enfolding Dawn` | `Atziri's Disdain`, Soulless Form, NO CI | ⭐⭐⭐⭐⭐ | [`Witch_ED_Contagion_Lich_1_0.json`](../../BuildProfiles/Witch_ED_Contagion_Lich_1_0.json) *(existing)* |
| 42 | **Minion Army (Demon Magus)** | Infernalist | `Minion` | `Enfolding Dawn` + `Glowswarm` + `Goldrim` | Safe hands-off summoner for red maps | ⭐⭐⭐⭐⭐ | [`Witch_MinionArmy_Infernalist.json`](../../BuildProfiles/Witch_MinionArmy_Infernalist.json) *(new)* |
| 43 | **Imminent Doom** | Infernalist | `Caster` | `Lifesprig` + `Ghostwrithe` | Doom scaling burst, moderate budget | ⭐⭐⭐⭐ | Catalog only |
| 44 | **Blood Mage Hexblast** | Blood Mage | `Caster` | `Lifesprig` + `Glowswarm` + `Wanderlust` | Life-cost caster, `Rondel de Ezo` | ⭐⭐⭐ | Catalog only |

## 9. Sorceress (3 Builds — B/C-Tier Casters)

| # | Build Name | Ascendancy | CombatStyle | Twink Leveling Kit | Core Endgame Uniques / Focus | Bot Fit | Profile |
| :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- |
| 45 | **Spark CoC** | Stormweaver | `Caster` | `Lifesprig` + `Ghostwrithe` + `Glowswarm` | `Call of the Brotherhood`, `Dream Fragments` | ⭐⭐⭐⭐ | [`Sorceress_Spark_CoC_Stormweaver.json`](../../BuildProfiles/Sorceress_Spark_CoC_Stormweaver.json) *(existing)* |
| 46 | **Varashta Minion Caster** | Disciple of Varashta | `Caster` | `Enfolding Dawn` + `Lifesprig` | Ring-of-firebolt / minion hybrid | ⭐⭐⭐⭐ | [`Witch_Minion_Varashta.json`](../../BuildProfiles/Witch_Minion_Varashta.json) *(existing)* |
| 47 | **Comet Chronomancer** | Chronomancer | `Caster` | `Lifesprig` + `Ghostwrithe` | Frost Bomb + Comet repeats, `Temporalis` | ⭐⭐⭐ | Catalog only |

## 10. Druid (3 Builds — B-Tier Nature & Totems)

| # | Build Name | Ascendancy | CombatStyle | Twink Leveling Kit | Core Endgame Uniques / Focus | Bot Fit | Profile |
| :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- |
| 48 | **Plant Oracle** | Oracle | `Caster` | `Lifesprig` + `Enfolding Dawn` + `Goldrim` | Safe plant summons + nature DoTs | ⭐⭐⭐⭐⭐ | [`Druid_PlantOracle_Oracle.json`](../../BuildProfiles/Druid_PlantOracle_Oracle.json) *(new)* |
| 49 | **Ancestral Spell Totem** | Shaman | `Caster` | `Lifesprig` + `Glowswarm` | Hands-off safe bossing totems | ⭐⭐⭐⭐⭐ | Catalog only |
| 50 | **Shapeshift Maul** | Shaman | `Melee` | `Facebreaker` + `Blackheart` | Tanky melee bruiser, stun chains | ⭐⭐⭐⭐ | Catalog only |
