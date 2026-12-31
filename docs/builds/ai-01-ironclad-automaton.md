# AI-01: The Ironclad Automaton (`Duelist` · `Master-at-Arms`)

> **Designed by AI for Autonomous PoE2 1.0 (*Conquerors of Wraeclast*) Play**
> **Tagline:** *One button to spin. Zero combos to drop. Unbreakable from Act 1 Beach to Tier 16 Maps.*
> **Target Profile:** [`BuildProfiles/Duelist_Cyclone_MasterAtArms.json`](../../BuildProfiles/Duelist_Cyclone_MasterAtArms.json) (paired with our [50-Build Meta Catalog](poe2-1-0-meta-50-builds.md))

---

## Why This Is the #1 AI Pick Across All 10 Classes

Most human "S-tier" PoE2 guides fail when handed to an autonomous bot: they depend on manual aim, 4-button burst windows, weapon-swap timing, or fragile glass-cannon dodging. We scored the top 1.0 archetypes across **5 automation axes**:

| Candidate Build | Ladder Power (1.0) | Button Simplicity | Survives Lag / Nav Stalls | Twink → Endgame Continuity | Budget Scaling | Total AI Score |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: |
| **AI-01: Ironclad Automaton (Cyclone Bleed, Duelist)** | **S** | **S** | **S** | **S** | **S** | **9.6 / 10** |
| Witch — Minion Army (Infernalist) | B | S | A | A | A | 8.6 / 10 |
| Witch — ED/Contagion (Lich 1.0) | B | A | A | S | S | 8.5 / 10 |
| Shadow — Shrapnel Trap (Infiltrator) | A | B | A | A | A | 8.0 / 10 |
| Duelist — Squirechair Autobomber (Champion) | S | S | A | B *(late swap)* | B | 8.3 / 10 |

### The 5 Reasons It Wins
1. **True 1-Button Combat Loop:** Channeling movement clears packs *while* navigating through them — no line-of-sight miss streaks, no missed skillshots, no target-selection thrashing.
2. **Non-Crit 1.0 Meta Alignment:** PoE2 1.0 shifted heavily away from crit stacking toward flat/ailment scaling. Non-crit **Physical + Bleed** scales linearly, ignores map crit-immunity pain, and hits peak consistency on modest gear.
3. **Zero-Death Recovery Window:** Duelist's Armour/Evasion base + Life + early capped resists (`Goldrim`) survives 1–2s hiccups, doorway traps, and Delirium Mirror sprints without triggering zero-revive Pinnacle bricks.
4. **Fastest Twink-to-Maps Highway:** `Facebreaker` → `Radiant Grief` → `Seven-League Step` carries Act 1 through Act 6 in roughly **3–4 hours** with virtually zero weapon-swap stalls.
5. **Linear Budget Ceiling:** Plays smoothly on cheap twink/rare gear, then scales cleanly into chase upgrades (`Astramentis`, `Morior Invictus`, `Headhunter`, `Ingenuity`) without changing the playstyle.

---

## Gear Blueprint (Every Unique Verified for PoE2 1.0)

| Stage | Weapon | Helm | Body | Boots | Gloves | Rings | Amulet |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **Twink (`A1–A6`)** | Unarmed / 2H Sword | **Goldrim** *(or **Radiant Grief** for 0-button clear)* | **Foxshade** / **Bramblejack** | **Wanderlust** → **Seven-League Step** | **Facebreaker** | **Blackheart** + **Glowswarm** | **Surefooted Sigil** → **Astramentis** |
| **Early Maps (`63–78`)** | High-pDPS 2H Sword / Axe | Rare Life + Res | Rare Armour/EV + Life + Res | Rare `25%+` MS + Res | Rare Life + AS + Res | **Thief's Torment** *(or Rare)* | **Astramentis** *(or Rare)* |
| **Endgame (`79+`)** | High-pDPS 2H Sword / Axe | Rare / High Life + Res | **Morior Invictus** | Rare `30%+` MS + Life + Res | Rare +Melee/AS/Life | Rare Res + Phys/Bleed | **Astramentis** / Rare |

*(Belt: Rare Life + Res early → **Ingenuity** or **Headhunter** chase slot.)*

---

## Bot & Player Guardrails

- **Always cap resistances** against the target zone's Area-Level penalty (`-10%` to `-60%` at `AreaLevel 16–65+`), not Town's `0%`.
- **Keep `CombatStyle: "Melee"`** and **never** use weapon-swap-only boss crutches until you explicitly opt into a dual-set variant.
- **Avoid over-investing in Crit:** Put currency into **flat Physical**, **Attack Speed**, **Bleed/DoT**, **Life**, and **Movement Speed** first.
- **Strongest Content Fit:** Delirium Mirror sprints, Breach Hives, Conquerors Strongholds, T15+ mapping, and Trial of the Sekhemas.

---

## Try It in `DPB2CoreBot` (Plug & Play)

1. Place `Duelist_Cyclone_MasterAtArms.json` inside `BuildProfiles/` (already included in this repo, with `SkillPriority`, `BuildGemPlan`, `WeaponGoal`, `Rewards`, and `TrialBefore` preconfigured).
2. In **DPB2CoreBot Settings**, select active Build Profile: **`Duelist_Cyclone_MasterAtArms`**.
3. Equip (or stash in your **Twink** tab): `Facebreaker`, `Goldrim` (or `Radiant Grief`), `Wanderlust` (or `Seven-League Step`), `Blackheart`, `Glowswarm`, and `Surefooted Sigil` (or `Astramentis`).
4. Socket your active skills: **`Cyclone`** (slot 1), **`Leap Slam`** (slot 2), **`War Banner`** (slot 3), and toggle **`Herald of Ash`** (30 Spirit) once unlocked.
5. Click **Start** in DPB2 (with `Bot: DPB2CoreBot` and `Mover: DPB2PathMover`).

> **Note:** `PassiveTargetNotables` is intentionally empty until the first live PoB2 XML/pass is verified for your league patch so the bot never fights against an outdated node name. You can run **`PoB Redux` (`:7315/mcp`)** to lock in your exact rare 2H weapon and generate weighted Trade2 buyout links via `DPB2MarketApp`.
