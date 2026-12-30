---
trigger: model_decision
description: Ruetoo PoE2 1.0 Squirechair Autobomber (Summon Squire / Whirling Assault) mechanics, Ruemor Mill Discord bug warnings, crafting traps, weapon-set bindings, and Shared_Lich_Squire_Meta_1_0.filter invariants.
---

# PoE2 1.0 Squirechair Autobomber Reference

- **Profile & Routine:** `Squirechair_Autobomber_1_0.json` (mirrored in `BuildProfiles/` and `DPB2_Live/Plugins/ForbiddenRitesBot/BuildProfiles/`) + `SquirechairRoutine.cs` (completely separate from `ForbiddenRitesRoutine`).
- **Critical Bugs & Patch Clarifications (`12/2026`):**
  - **`Ancestral Call` + Squire Crash (Unfixed in `1.0.1 Hotfix 5`):** Reported on `Whirling Assault` / `Shattering Palm` (Squire reports low life despite full HP, then crashes instance). Fallback: **Stoicism II**.
  - **Patch `1.0.1` / `Hotfix 3` (`12/23–24/2026`) Verified Fixes:** `Hotfix 3` fixed Squire's weapons unequipping on area change; `1.0.1` fixed Squire checking the *player's* attributes instead of its own, fixed `Alpha's Howl` disabling Squire skills, improved Squire AI (less default-attack/parry fallback), buffed Runemastered `Irongrasp` Ward by `+40%`, and added a Verisium Upgrade for `Greentusk`.
  - **`1.0.0` Skill/Support Shifts (Prism & Link Priorities):** `Stoicism I/II` buffed (`4%/5%` more dmg/s, prev `1%/2%`); `Whirling Assault` quality is now `+30%` more Stun Buildup (low Gemcutter's Prism priority); `Freezing Mark` quality is now `+10%` of damage Gained as Cold (high Prism priority); `Feeding Frenzy II` grants `+35%` more minion dmg (prev `30%`) **and `+30%` more minion dmg taken** (prev `15%`); `Elemental Armament III` reworked/renamed to `Elemental Conflux`.
  - **Zone-In Attribute/Req Bug:** Squire item reqs can break on new instance load until re-equipping an item (a Dex rune stabilized it for some players).
  - **`Subjugation` + `The Fallen Formation` Is Intended:** `12/23` patch note confirmed `Subjugation` / `Refraction I–II` only apply if the supported Banner is placed — always keep a manual 2nd **War Banner** for bosses.
- **Core Scaling & Gear Rules:**
  - Attack speed barely matters for **`Whirling Assault`** (opening hit only) — ignore AS on Squire's quarterstaff (incl. budget runemastered **`Duality`**).
  - **`+2` Melee Skills on Gloves** works on the **Squire**, NOT on the player (`Boar Idol` + `Ulaman's Gaze`; 2-socket corruption via `Mystic Alloy`).
  - **Quarterstaff base:** **`Sinister Quarterstaff`** (`12/22` live) > **`Bolting Quarterstaff`** (`Stage 2`); **3-socket** (`2x4` = 8 cells) is exempt from the 4-cell cap via `Poe2AutoCraftingEngine.IsSquireOrMetaHighSocketChaseBase`.
  - **Breach Ring Tooltip Trap:** Trade/Mobalytics displays all minion crit mods as T1 + sellers catalyst to 40%. True T1 base: **45–52 crit chance**, **31–35 crit damage**. Budget advice from Rue (`12/24`): don't sell `Mageblood` for 240d+ rings — use crit-alone + stats.
  - **Amulet Craft Trap:** Fracture T1 rarity as a **PREFIX** (not suffix) on `iLvl 82+ Gold Amulet`. **Aura Magnitude** is high priority (`Endgame_Stage1/2` weight `4.2/4.8`).
  - **Act 4 Tribal Medicine Reward:** Pick **`Rakiata's Lesson`** (Blue, `15%` Armour as Elemental) over `Kaom's Lesson` (Red).
  - **Socket-bound Corruption Rule:** Cannot insert socket-bound items (e.g., `Passion of Aldur`) into corrupted items.
  - **Weapon Set Bindings (Lv 41–55):** `Engage` = **I only** (dual `Greentusk`), `Eviscerate` / `Freezing Mark` / `Charged Slash` = **II only** (`Agnar`), **`Herald of Ice` = I & II** (so it never turns off on swap).
  - **Priority & Other Notes:** Upgrade Squire weapon before `Rite of Passage` charms; `Whirling Assault` MTX doesn't work on Squire; `Tornado` & `Frost Bomb` are green-gem stat sticks for `Crystallised Immunities`.
- **Loot Filters:**
  - Single unified filter: `ItemFilters/Shared_Lich_Squire_Meta_1_0.filter` (covers Witch ED Lich + Squire Player + Squire Companion + Meta/Tradeable).
  - PoE2 rejects `"Hauberk"` in `BaseType` (omitted); never hide unid T5 **`Lazuli Ring`** (Fub filter trap).
  - On `pathofexile.com`, `RueRue#0023`'s newest PoE2 1.0.1 filter is **`Tactician Expedition`** (`ZRZAXzU4`, `12/23/2026`); there is no filter named `"1.0 SquireChair"`.
- **`Summon Squire` Paperdoll UI (Reverse-Engineered `1280x720`):**
  - Open **`Skills` (`G`)** → drag scrollbar thumb (`ControlType == 712`) from `(432,359)` to `(432,170)` → click the `>` details arrow (`ControlType == 1328` inside row header's `t=712` child) → select **Tab 1 (`(578,110)`)**.
  - All 6 equipment slots are **siblings of `panel` under `panel.Parent` (`Container` `(436,44,400x555)`)** with `ControlType == 1848`; occupied slots contain a `ControlType == 1912` child exposing the full item `.Tooltip`.
  - Exact `1280x720` slot centers: `MainHand (628,225)`, `OffHand (776,225)`, `Helmet (702,209)`, `Body (702,297)`, `Gloves (628,328)`, `Boots (776,328)`.
  - **Town Stat Gap (`Sinister Quarterstaff`):** Requires `Lv 67, Dex 104, Int 41`, while in town `Summon Squire` displays `Dex 96` — add `+10 Dex` (rune/gem/gear) before swapping in town.
  - **Live `Summon Squire` Socket Inspection (`1280x720`):** `SkillGemPanelUi.Gems` and `SkillBarHud.Skills` do **not** expose `Summon Squire` (`squire_companion`) support gems. Locate the `"Summon Squire"` text row inside the Skills UI tree, take `row.Children[2..6]` (sockets 1–4 visible, 5th hidden when 4-linked), hover each slot center, and read `.Tooltip` on that child subtree.
- **`mule` (`Squirechair`) Slot Operational Notes:**
  - `mule` has no personal hideout (`/hideout` stays in `The Ziggurat Refuge`).
  - Never copy `main`'s `WaystoneLearnerState.json` into `mule` (inherited death EWMA/blacklists silently block runnable waystones).
- **Follower Mode (`SquirechairRoutine.cs`) Combat & Skill Invariants (`2026-12-27`):**
  - Check **`"flame_link_source"`** aura (not `"holyflame_link"`) before recasting `Holyflame Link` to avoid wasted `741ms` recasts every `8s`.
  - Keep `mule` in a **`38–48f` backline kite band** (`FollowDistance = 38`, `< 75% HP` disengage) so all ~40 dm Banners/Sceptre auras reach `main` safely.
  - **`Engage` Range/HP Conflict:** `Engage` (`WS1`, dual `Greentusk`, `dist <= 28f`, `HP >= 75%`) will fire `0` times while kiting at `38–48f` — **intended and safer** while `mule` is under-capped (`69%` Fire Res, `OffHand2` empty). Do **not** dive `mule` into `24f` on general Rares; treat `Engage` as an opportunistic Unique/pinned-Rare opener with immediate `Freezing Mark` WS2 snap-back.
  - **Green-Gem Stat Sticks Active:** Cast `Frost Bomb` (`6s` CD, Elemental Exposure) and `Tornado` (`8s` CD) on any mob at safe HP (`>= 75%`, `<= 48f`); `Freezing Mark` (`4.5s` CD) on `Rare/Unique/Magic || closeHostiles >= 2`.
  - **Common Socket/Slot Traps:** Ensure `Holyflame Link` has supports (`[Efficiency II, Fire Mastery, Rapid Casting II]`, not `[]`), bind `War Banner` (`SquirechairRoutine` auto-casts it once bound) + `Kalguuran Standard`, fill `OffHand2` with a Fire Res/Life shield, and keep `Potent Exposure` on `Engage`.
- **Leech Leveling, `Summon Squire` Sockets & Filter Gotchas (`2026-12-27`):**
  - **Socket & Level Milestones:** `Summon Squire` unlocks its **3rd socket at `Lv 40`**, **4th at `Lv 65`**, and **5th (final) socket + Gem Lv 20 at character `Lv 90`** (character `Lv 91` only raises the Squire minion itself to `Lv 90` since `minion = char - 1`).
  - **TFT Leech Safety:** `Summon Squire` has no manual unsummon button (unchecking WS1/WS2 alone may not dismiss him). Strip his items & skills before lenient leech runs, skip explicit `"No Squire"` listings (party crash risk), and lock **`WS2`** (`Chronal Sceptre` + Tower Shield) for maximum survivability/auras.
  - **PoE2 Item Filter Gotchas (`LECHER MASTER.filter` / `HOVER.filter`):** Never use DPB2's display class **`"Support Skill Gem"`** in a PoE2 `.filter` `Class` rule (fails to load — rely on the bottom `Hide` catch-all). The in-game filter dropdown renders plain filenames only (no `# v4` comments or color codes). Keep 3 synced filters in both `main` & `slots\mule\Documents\My Games\Path of Exile 2\`: **`LECHER MASTER.filter`** (strict `<1c` VOD-safe leeching), **`HOVER.filter`** (post-map jackpot/`GCP`/`T15+`/`iLvl 83` sweeper), and **`Shared_Lich_Squire_Meta_1_0.filter`** (normal duo farming).

## Verified 1.0 Upgrade & Trade2 Contracts (2026-12-28)

- **`Ancestral Call` Bug Scope:** The unfixed `1.0.1 Hotfix 5` crash bug applies specifically to **`Ancestral Call` linked on `Summon Squire`'s own skills** — **not** to the player's `Engage` skill (which runs `Ancestral Call II` per Ruetoo's own `BuildGemPlan`).
- **Gloves Idol Sockets (`Ulaman's Gaze` + `Boar Idol`):** **`Ulaman's Gaze`** grants `Critical Hit chance is Lucky against Parried enemies` and **`Boar Idol`** grants `Gain 1 Rage on Melee Hit`. Both socket into **`Summon Squire`'s `2`-socket `+2` Melee Gloves** (not `Greentusk`).
- **Dead Mod Alert:** `Minions deal #% increased Damage with Command Skills` does **not** scale `Summon Squire`'s autonomous `Whirling Assault` (`[Melee, Strike, AoE, Attack]`).
- **Verified PoE2 `1.0` Trade2 Hashes:**
  - Minion Breach Ring: `explicit.stat_491450213` (Crit Chance), `explicit.stat_1854213750` (Crit Multi), `explicit.stat_1589917703` (`Amanamu` Minion Dmg) — divide displayed values by `1.40` when `Quality (Minion Modifiers): +40%`.
  - Belt `Minions #% increased AoE`: `explicit.stat_3811191316`.
  - `Armour also applies to Elemental Damage`: `explicit.stat_3362812763`.
  - `Aura Skills #% increased Magnitudes`: `explicit.stat_315791320`.
  - `Bolting Quarterstaff` (`weapon.warstaff`, `3`-sock) is pure Elemental (`100%` scales with `Elemental Weakness` + `Exposure`; ideal runes: `5%` extra all Ele + `20%` extra random Ele + `50%` vs Rare/Unique).
- **Flask / Charm Traps:** Skip `Thawing Charm` when Boots already roll `Cannot Be Frozen` (e.g. `Grim Road`); skip `Olroth's Resolve` on `0`-Ward builds (`132%` more charges, Guard scales only off Runic Ward); skip `Opportunity` Life Flask (`Cannot be Used manually` — Perfect Timing only).

## Stage 3 Mirror-Tier Milestone (`2026-12-29` Mobalytics Sync)

- **Source:** Ruetoo `1.0 Squirechair Autobomber` (`updatedAt: 2026-12-29T19:11:42Z`, variant `Stage 3` `f37b87c8-3af4-4c35-9823-b5617d52c509`).
- **Critical Local Override Preserved:** Mobalytics still lists `ancestral-call-ii` on `Summon Squire` — **always keep local `Stoicism II` override** until GGG fixes the `1.0.1 Hotfix 5` crash.
- **Banner & Skill Overhaul (`main=110, set1=15, set2=15`):**
  - `Enduring Legacy` adds **`Dialla's Desire`**; `Blasphemy` switches to **`Temporal Chains`** + `Slow Potency`.
  - `War Banner` moves to `WS2` (`Daresso's Passion`, `Expanse`, `Prolonged Duration II`, `Subjugation`).
  - Separate `Dread Banner` (`WS2`: `Expanse`, `Prolonged Duration II`, `Refraction II`) and `Defiance Banner` (`WS2`: `Expanse`, `Prolonged Duration II`).
  - **`Karui Standard`** (`Maim`, `Culling Strike I`, `Elemental Armament II`, `Magnified Area II`, `Cooldown Recovery II`) replaces `Kalguuran`/`Maraketh Standard`.
  - `Engage` (`WS1`: `Rapid Attacks II`, `Efficiency II`, `Rage III`, `Ancestral Call II`, `Magnified Area II`); `Overwhelming Presence` swaps `Herbalism II` → **`Uhtred's Exodus`**; `Transience` adds **`Her Declaration`**.
  - Passives add `Hunter's Talisman`, `Lucky Rabbit Foot`, `Time Manipulation`, `Feathered Fletching`; drop `Sic 'Em`, `Captivating Companionship`, `Bond of the Owl`, `Alchemical Oil`.
- **Stage 3 Keep / Craft Want List:**
  - **2-socket iLvl 82 Sceptre:** T2 Spirit fracture → Chaos for Ally Crit Chance → `Perfect Essence of Command` (Aura Mag) → `Ancient Jawbone` + `Omen of Abyssal Echoes` (Ally Crit Damage).
  - **2-socket iLvl 82 `Vaal Mitts` / `Massive Mitts`:** Fracture T1 Armour as Elemental → T1 Life + Armour%/flat → `Ancient Rib` + `Omen of Light`/`Abyssal Echoes` → T1 res → `Essence of Horror` (60% socket mod) → `Emergent Protection` + `Rune of Renown`.
  - **2-socket iLvl 82 `Noble Sabatons`:** `Bloodvial of Eldra` fracture (Chill immunity + Sprint speed / T1 MS / T1 Life).
  - **3-socket `Crown of Eyes`:** `3× Bear Idol` for Squire AoE.
  - **Uniques / Jewels / Charms:** `The Black Cat` (4th charm), `Lavianga's Spirits`, `Mageblood`, `Kalandra's Touch`, `The Fallen Formation`, `The Hallowed Monarch`, `Gold Amulet`, **`The Pale Sovereign's Demand`** (lesser influence + Moderate Influence/Vigour/Morale).
  - **Jewel Craft:** Fracture `24%` Minion Crit Damage → Chaos for Minion Attack Speed → `Potent Liquid Ferocity` 50/50 → `Preserved Cranium` + `Omen of Abyssal Echoes` (Aura ~1/20).
  - **Anoint / Megalomaniac:** **`Gigantic Following`** (active target on `Mule`), `Growing Swarm`, or `Right Hand of Darkness`.

## WS1/WS2 Immediate Snap-Back & Anoint Status (`2026-12-30`)
- **Keep `Greentusk` `Engage` + `War Banner`, Minimize WS1 Dwell:** Do **not** disable WS1 `War Banner` or dual-`Greentusk` `Engage` on `Mule`. Instead, keep `WaitAndVerifyBannerPlacementAsync` at **`300ms`**, `_engageCd` snap-back fallback at **`300ms`**, and gate `Engage` on `HP >= 85%` so `Chimeric Rock Tower Shield` (`+189 HP`, Armour, Phys DR, Armour→Ele) returns immediately.
- **War Banner Shield-Drop & Glory Window Guards (`SquirechairRoutine.cs`, `2026-12-30`):** Restart `_bannerReadySw` on unconfirmed casts and Glory-still-charging paths (prevents 6–7s WS2→WS1 swap thrashing), and require `HealthPercent >= 80f && !(isRareOrUnique && dist <= 30f && HealthPercent < 85f)` before dropping the WS2 Tower Shield for War Banner. Keep the support-aura kite band at **`24–34f`** (updated from `38–48f`) so PoE2's `~40 dm` Presence aura stays active on the party leader and Squire.
- **Anoint Status:** `Mule`'s amulet is already anointed correctly — do **not** overwrite or re-instil it.
