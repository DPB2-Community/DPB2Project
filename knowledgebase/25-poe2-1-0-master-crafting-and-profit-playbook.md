# 25. PoE2 1.0 Master Crafting & Profit-Crafting Playbook

> **Compiled:** `2026-12-28` | **Patch Scope:** Path of Exile 2 `1.0` (*Conquerors of Wraeclast*) + `0.5.x` Core Systems  
> **Related Docs:** [`18-poe2-complete-crafting-encyclopedia-and-bot-engine.md`](18-poe2-complete-crafting-encyclopedia-and-bot-engine.md) · [`06-poe2-data-portals-crafting-and-economy-tools.md`](06-poe2-data-portals-crafting-and-economy-tools.md) · [`21-eoddb-economy-arbitrage-and-crafting.md`](21-eoddb-economy-arbitrage-and-crafting.md) · [`poe2-crafting-0.5-mdp-notes.md`](poe2-crafting-0.5-mdp-notes.md)

---

## 1. Top 10 PoE2 Crafting Sources

| # | Source | Type | Primary Edge | Key Caveat / Trap |
|---|---|---|---|---|
| **1** | **PoE2DB** (`poe2db.tw/us/`) | Datamined DB | Ground-truth `.datc64` mod pools, tags, `iLvl`, Forgemarks, Bloodvials, Desecration, Runes, Currency Exchange fees | Raw tables — no interactive EV solver or step planner |
| **2** | **Craft of Exile 2** (`beta.craftofexile.com/?game=poe2`) | Simulator / Calc | Gold-standard emulator + binomial/EV calculator (`coe2_calc_worker.js`) with `L_min` & Omen modeling | **Bug on `www`:** `coe_poe2.js` swaps `dextral`/`sinistral` in Calculator mode — always use `beta` |
| **3** | **PoE2HTC** (`poe2htc.com` / `Dboire9/POE2_HTC`) | MDP Solver | Bellman-equation **true expected cost** modeling *in-place recovery* (Annul/Light/Whittle/Essence) vs. restart + mid-craft reverse planning | Relies on estimated weights; verify high-value hits against PoE2DB |
| **4** | **PoE2Craft** (`poe2craft.com`) | Planner + Codex | Step-by-step recipes with live currency pricing, build imports, and 1.0 Forgemark/Bloodmark codex | Treat recipe suggestions as baselines; always cross-check recovery costs |
| **5** | **POE2WAY** (`poe2way.com`) | Simulator + Utility | Interactive currency-click simulator with **live Exalt-converted spend tracking**, Uniform Practice Mode, Undo/Export, and regex generators | Weights are explicitly labeled as community estimates |
| **6** | **RePoE PoE2** (`repoe-fork.github.io/poe2/`) | Static JSON API | Machine-readable `mods.min.json`, `base_items.min.json`, `stat_value_handlers.min.json` for scripts & bots | HTML index links `.data/*.min.json` (404) — fetch from root `/*.min.json` |
| **7** | **The Farm Discord** (`#🔪︱poe2-crafting-help`) | Live Forum Meta | Real-time Dec 2026 PoE2 1.0 troubleshooting, bricking bugs, and live Omen-of-Light vs. whittle cost checks | Crowdsourced anecdotes — verify odds & prices before committing >50d |
| **8** | **Maxroll** (`maxroll.gg/poe2`) | Written Guides | Structured fundamentals (`ZiggyD`, `CrouchingTuna`, `Tenkiei`, `Zizaran`) covering bases, prefixes/suffixes, and endgame progression | Slower to reflect fast-moving mid-league pricing / tech |
| **9** | **Mobalytics** (`mobalytics.gg/poe-2`) | Build + Craft Guides | Perra's crafting guide & build-specific gearing progressions (ACT 1–4 → Endgame) | Build-focused rather than exhaustive mod-pool math |
| **10** | **Path of Crafting / Path of Craft 2** (`pathofcrafting.net` / `pathofcraft.net`) | Calc + Automation | OR-of-AND **`Group Craft` Profit-Stop blocks** & batch Waystone chain pipelines (`Alch → Omen+Exalt → 3× Emotions → Vertebrae`) | Desktop clicker relies on `Ctrl+C`/OCR — never co-run with DPB2 |

---

## 2. Top 10 PoE2 Profit-Crafting Sources

| # | Source | Category | Core Profit Signal / Edge | Primary Risk / Limit |
|---|---|---|---|---|
| **1** | **PoEconomics + EconTrade** (`poeconomics.com`, `v0.2.2`) | Trade + Bulk Scanner | `Sellers` bulk floor (`-40% vs cheapest 10%`), `Crafts` isolated combo prober, 23-category tradability, `crafter-trade.craft-plan` JSON exports | `/Charts` enforces `SITE_ONLY`; **never** co-run `EconCrafter.exe` with DPB2 |
| **2** | **EODdb & EODGamerz** (`eoddb.com/poe2/`) | Macro Econ + Arbitrage | 5-league **Exalted decay invariant**, Reforge 3-to-1 family arbitrage, Quality-Ring salvage, Rune Extraction, Fracture Attempt Ladder | Full weighted models are member-gated (BYO Discord link) |
| **3** | **Craft2Profit** (`craft2profit.com`) | Profit Board | "Find Board" of active profitable crafts, **Budget Guard**, max-risk cap, live `poe.ninja` rates, historical snapshot preservation | Verify liquidity & listing velocity on Trade2 before buying bases |
| **4** | **poe2scout** (`poe2scout.com`) | Market Tracker | Live item/currency/unique pricing + `RenderArt` icon/price catalog for ground discrimination | Price snapshots lag ultra-fast intraday spikes |
| **5** | **poe.ninja** (`poe.ninja/poe2`) | Demand + Exchange API | Hourly snapshots across **13 Currency Exchange categories** + `/builds` ladder consensus (% skills, uniques, anoints) | No rare-item affix pricing; pair with Trade2 for finished rares |
| **6** | **XTheFarmerX ("The Farmer")** | Creator / Hideout | Zero-to-Mirror methodology, **sub-meta market gaps**, Abyss/Irradiated/Deli **tablet crafting**, Auric Gold + Collarbone glove tech | High-profile videos saturate the exact recipe within 24–72h |
| **7** | **Belton** | Creator / EV Math | Spreadsheet-backed **Expected Value & variance math**, low-risk jewel crafting, brick-recovery accounting | Requires larger bankrolls to absorb cold streaks cleanly |
| **8** | **SaVeQ** | Creator / High-Ticket | 800+ DPS weapons, 3000+ def body armours, minion belts, multi-socket skill/spirit gem techs, trade flipping | Capital-intensive; longer sell times on 100d+ pieces |
| **9** | **Fubgun** | Creator / Meta Volume | Printing exact BiS pieces for dominant meta builds (phys/ele bows, secured wraps/gloves, `Potent Liquid Melancholy` jewels) | Heavy competition compresses margins — speed & early timing win |
| **10** | **SnooBAE85** *(+ Mattjestic / SpudTheKing2)* | Creator / Niche & Logs | **Off-meta/sub-meta gaps**, Bloodvial amulet crafting, mapping+loot-filter alignment, trade-tab sales logs | Smaller buyer pool requires patient pricing/decay ladders |

---

## 3. Verified Core Formulas & `L_min` Floors

- **Effective Weight & Bankroll Floor ($C = 90\%$):**
  $$W_{\text{eff}}(m) = W_{\text{base}}(m) \prod_{t \in \text{tags}(m)} M_t, \quad P(\mathcal{T}) = \frac{\sum_{m \in \mathcal{T}} W_{\text{eff}}(m)}{\sum_{k \in \mathcal{E}} W_{\text{eff}}(k)}, \quad N_{90\%} = \left\lceil \frac{\ln(0.10)}{\ln(1 - P)} \right\rceil$$
- **`Omen of Catalysing Exaltation`:** `M(Q) = 1 + 0.20*Q` for `0 <= Q <= 20%` (`5.0x` at `20%`), and `5.0 + 0.12*(Q - 20)` for `20 < Q <= 30%` (`6.2x` at `30%`). Boosts only the **1st** mod when paired with `Omen of Greater Exaltation`.
- **Verified Tiered-Orb `L_min` Floors:**
  - `Transmutation` / `Augmentation`: Normal `0`, **Greater `44`** *(previously `55`; lowered for Act 4+ drops)*, **Perfect `70`**.
  - `Regal` / `Exalted` / `Chaos`: Normal `0`, **Greater `35`**, **Perfect `50`**.
- **Dual Guaranteed-Mod Caps:** `Crafted` (Essence, max `1`) and `Desecrated` (Bone, max `1`) are separate caps.
- **Well of Souls 3-Choice Split:** `[80%, 15%, 5%]` (`1/2/3` Desecrated). Body Armour, Helmets, Gloves, Boots have **zero Desecrated Prefixes**. Sceptres have **zero exclusive Desecrated mods**.
- **EODdb Arbitrage Invariants:**
  - *Exalted Decay:* Park surplus above working liquidity in **Divine / Chaos / Mirrors** (Exalts decay `0.013x–0.322x` by day 45).
  - *Quality-Ring Salvage:* `CatalystsReturned = round(QualityPct / 5)` (`3–7% → 1`, `8–12% → 2`, `13–17% → 3`, `18–20% → 4`).
  - *Rune Extraction:* `N`-socket base + `N×Greater Iron Rune` + `N×Masterwork Rune` + `1×Orb of Extraction` → `N×Perfect Iron Rune`.
  - *Fracture Cold-Streak Odds (`1/4`):* `31.6%` miss after 4 orbs; `5.6%` miss after 10 orbs.

---

## 4. PoE2 1.0 Conquerors: Forgemarks & Bloodvials (`Varric's Reforging Bench`)

- **Stations:** *Forgemaster's Bench* (Act 3 Mektul) = 3-to-1 recycling. **Varric's Reforging Bench** (Act 1 *Forged in Blood*) = resolves **Forgemarks** & **Bloodvials**.
- **Core Rules:**
  1. You choose **which mod(s) are removed**, never what rolls.
  2. **One-shot per item:** Can only reforge once; **cannot** mark an already-Fractured item.
  3. Reforging converts marked lines into **Fractured** (permanently locked) mods.
  4. **NEVER Fracturing-Orb an unrevealed Forgemark** (confirmed brick in `#poe2-crafting-help`, 12/25/26).
- **Forgemark Families:**
  - Weapons & Quivers: `Crimson Iron` (max 64) / `Sanguine Iron` (`L_min 35`) / `Sovereign Iron` (`L_min 50`)
  - Armour & Belts: `Scarlet Hide` / `Incurable Hide` / `Undying Hide`
  - Amulets & Rings: `Vermilion Gold` / `Auric Gold` / `Eternal Gold`
  - Jewels: `Raw Bloodstone`
- **Bloodvials (Suffix-only, max 1 Bloodmark/item, `L_min 65` Bloodforged pool):**
  - `Bloodvial of Komaki` (Weapons/Quivers — Morukoa): Poison/Bleed triggers, Nature's Archon, Splash, Impaling Blade, Ice Fragments.
  - `Bloodvial of Eldra` (Armour/Belts — Rathmire): Defense/resistance/immunity utility (e.g., Freeze immunity on boots).
  - `Bloodvial of Rithva` (Rings/Amulets — Lazarin): `+1 Wind Skills`, Storm res shred/speed, Reservation Efficiency, Armour Break, granted skills.
  - `Bloodvial of Sevira` (Amulets/Belts — Pinnacle): Blood Ground interactions, Opening Blows 30% Leech, `+1 Charm Slot` on belts, cross-pool meta skills.

---

## 5. Live Meta Traps & Rules from `#🔪︱poe2-crafting-help` (Dec 15–28, 2026)

- **Desecrated mods do NOT count as fracturable** — need 4 non-desecrated mods before Fracturing Orb.
- **Greater Essences require Magic items** (not Rares).
- **Rings:** Use **Reaver Catalyst** (not Cold/Ele Catalyst) for attack-flat slams with `Catalysing Exaltation`.
- **Self-fracturing base `ilvl`:** Use exact **`ilvl 81`** where higher-ilvl tiers dilute the mod pool.
- **"Light Jail" vs. Whittle-Over-Desecration:** Only use `Omen of Light` if hitting the mod adds **150–200d+** value (`<100d` → sell as-is). On unbrickable sides, repeat **whittle (Greater Chaos, not Perfect) + desecrate** for ~½ the cost.
- **Shared reference sheet:** [Mnemonic / Mana Ring Cheat Sheet (Google Sheets)](https://docs.google.com/spreadsheets/d/1lb7TkXSU9407FjXmrBWp5jqlOWZuWURuNdRTfQO0R28/edit?gid=0#gid=0).

---

## 6. Local Tooling & Integration

- **Offline EV Solver:** `python ".agents/skills/poe2-crafting-agent/scripts/Poe2CraftAdvisor.py" odds --corpus <Class> --side <prefix|suffix> --ilvl <N> --orb <tier> --match "<mod>"`
- **EconTrade Import:** `python ".agents/skills/poe2-crafting-agent/scripts/Poe2CraftAdvisor.py" import-plan --file "<plan.json>"`
- **Multi-Slot Audit:** `.agents/skills/poe2-crafting-agent/workflows/stash_craft_audit_workflow.py`
- **Engine Guardrails:** [`.agents/rules/poe2-crafting-agent.md`](../.agents/rules/poe2-crafting-agent.md)
