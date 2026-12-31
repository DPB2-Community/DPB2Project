# PoE2 1.0 Twink Leveling Matrix (All Classes, Meta & Our Builds)

> **Goal:** Reusable, bot-friendly A1–A6 twink leveling kits for `DPB2CoreBot` (`~3–4h` campaign pace vs. `10–13h` no-twink).
> **Unique Verification:** Every unique listed below was verified present in `evidence/poe2-unique-renderart-catalog.json` (excluded missing names like `Silverbranch` and `Thousand Ribbons`).
> **Last Updated:** `2026-12-31`

---

## 1. Universal Shared Twink Kit (One Stash Tab for Every Alt)

Keep these in a dedicated **"Twink"** stash tab so any new character can equip them immediately:

| Slot | Budget Option | Best-in-Slot Twink | Why It Matters for `DPB2CoreBot` |
| :--- | :--- | :--- | :--- |
| **Boots** | **Wanderlust** | **Seven-League Step** | Massive flat movement speed + freeze immunity early = huge campaign time savings. |
| **Helm** | **Goldrim** | **Goldrim** (capped res) / **Radiant Grief** (0-button clear) | Caps elemental resists through Acts 1–6 (fewer deaths/stalls). |
| **Body** | **Foxshade** / **Bramblejack** | **Enfolding Dawn** (spirit/minion) / **Ghostwrithe** (ES/caster) / **Tabula** | Removes early socket/defense/spirit bottlenecks. |
| **Gloves** | **Lochtonial** | **Facebreaker** (unarmed attack) | Huge flat early DPS or attack/cast speed. |
| **Rings** | **Blackheart** + **Glowswarm** | **Polcirkeln** / **Thief's Torment** (on-hit sustain) | Flat damage + mana/life sustain prevents early dry-mana loops. |
| **Amulet** | **Surefooted Sigil** | **Astramentis** | Completely removes Str/Dex/Int gear/gem bottlenecks mid-campaign. |

---

## 2. One Twink Build per Class

| Class | Fast Twink Archetype | Key Weapon / Core Uniques | Bot-Friendly Leveling Skills | Workspace Profile |
| :--- | :--- | :--- | :--- | :--- |
| **Witch** | Chaos DoT / Minion Caster | **Lifesprig** + **Ghostwrithe** / **Enfolding Dawn** | ED + Contagion (or Firebolt / early Minions) → swap into Lich / Infernalist | [`Witch_ED_Contagion_Lich_1_0.json`](../../BuildProfiles/Witch_ED_Contagion_Lich_1_0.json) |
| **Sorceress** | Caster / Spark (or Minion) | **Lifesprig** + **Ghostwrithe** + **Glowswarm** | Flame Wall + Spark (or Ember Fusillade) → Stormweaver / Disciple of Varashta | [`Sorceress_Spark_CoC_Stormweaver.json`](../../BuildProfiles/Sorceress_Spark_CoC_Stormweaver.json) / [`Witch_Minion_Varashta.json`](../../BuildProfiles/Witch_Minion_Varashta.json) |
| **Ranger** | Bow Lightning / Poison | **Quill Rain** or **Widowhail** (flat-dmg quiver) | Lightning Arrow + Lightning Rod → Deadeye | [`Ranger_LightningArrow_Deadeye.json`](../../BuildProfiles/Ranger_LightningArrow_Deadeye.json) |
| **Huntress** | Spear / Crossbow Hybrid | **Quill Rain** / low-req Crossbow or Spear + **Foxshade** | Permafrost Bolts + Fragmentation Rounds (or Spear clear) → SpiritWalker / Amazon | *(candidate to add)* |
| **Mercenary** | Crossbow / Grenades | Low-req Crossbow + **Blackheart** + **Goldrim** | Permafrost / Fragmentation Rounds / Galvanic Shards → Witchhunter | [`Mercenary_Crossbow_Witchhunter.json`](../../BuildProfiles/Mercenary_Crossbow_Witchhunter.json) |
| **Monk** | Quarterstaff / Unarmed | **Facebreaker** early → **Pillar of the Caged God** + **Astramentis** | Tempest Flurry / Ice Strike + Herald → Invoker | [`Monk_TempestFlurry_Invoker.json`](../../BuildProfiles/Monk_TempestFlurry_Invoker.json) |
| **Warrior** | Melee Slam / Unarmed | **Facebreaker** + **Blackheart** → 2H Mace (**Crest of Ardura** / **Oaksworn** for shield) | Rolling Slam / Sunder / Boneshatter → Titan | [`Warrior_Sunder_Titan.json`](../../BuildProfiles/Warrior_Sunder_Titan.json) |
| **Duelist** | Unarmed / Melee-to-Autobomber | **Facebreaker** → **Radiant Grief** + **Seven-League Step** | Unarmed / Whirling Assault → Champion / Squirechair | [`Squirechair_Autobomber_1_0.json`](../../BuildProfiles/Squirechair_Autobomber_1_0.json) |

---

## 3. Meta Twink Handoffs (PoE2 1.0 / Conquerors of Wraeclast)

- **Universal "0-Button" Speedrunner:** `Facebreaker` (early) → `Radiant Grief` + `Seven-League Step` + `Goldrim` + `Astramentis`. Minimal aiming, highest reliability for `DPB2CoreBot` pathing.
- **Widowhail Bow Package:** `Widowhail` + flat-added-damage quiver + `Foxshade` + `Wanderlust`/`Seven-League Step`. Scales effortlessly for **Ranger / Huntress** (and any Dex alt).
- **Pillar Stat-Stacker Package:** `Pillar of the Caged God` + `Astramentis` + `Blackheart` + `Goldrim`. Carries **Monk / Warrior / Duelist** straight into Maps with almost no weapon swaps.
- **Lifesprig Caster Package:** `Lifesprig` + `Ghostwrithe` + `Glowswarm` + `Goldrim`. Carries **Witch / Sorceress** cleanly with zero mana stalls.

---

## 4. Our Active Builds (Dedicated Twink-to-Endgame Paths)

### A. **Witch — ED/Contagion Lich** ([`Witch_ED_Contagion_Lich_1_0.json`](../../BuildProfiles/Witch_ED_Contagion_Lich_1_0.json))
- **Twink Kit:** `Lifesprig` (dual or +Focus) · `Ghostwrithe` (huge early ES buffer) · `Goldrim` · `Wanderlust` / `Seven-League Step` · `Glowswarm` + `Blackheart` · `Surefooted Sigil` / `Astramentis`.
- **Leveling Flow:** Start ranged caster (Contagion + Essence Drain as soon as unlocked) → preserve `Caster` CombatStyle → swap into endgame Lich gear in Maps (`Atziri's Disdain` / CI / Spirit gates per `poe2-1-0-release-guardrails.md`).
- **Bot Notes:** Very safe, low death rate, zero weapon-swap thrashing during A1–A6.

### B. **Duelist — Squirechair Autobomber** ([`Squirechair_Autobomber_1_0.json`](../../BuildProfiles/Squirechair_Autobomber_1_0.json))
- **Twink Kit:** `Facebreaker` (early) → `Radiant Grief` (mid-campaign) · `Goldrim` · `Seven-League Step` / `Wanderlust` · `Blackheart` + `Thief's Torment` · `Astramentis`.
- **Leveling Flow:** Breeze A1–A6 with melee/unarmed/movement-speed clear (`Melee` CombatStyle) → swap into Squirechair setup once level/gear/weapon-set bindings from `poe2-squirechair-build.md` are met.
- **Bot Notes:** Ideal for `DPB2CoreBot` because early **Facebreaker + Radiant Grief** needs minimal button combos before switching to **Summon Squire / Whirling Assault**.
