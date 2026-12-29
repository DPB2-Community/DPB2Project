---
trigger: model_decision
description: Path of Exile 2 Runes of Aldur / Expedition 2 Runeshape Combinations mechanics, explosive placement coverage, recipe pricing reality, and ExpeditionRuneshapeTask Phase 2 UI/No-UI safety guards.
---

# PoE2 Expedition & Runeshape (`Runes of Aldur`) Contracts

Authoritative references: `mobalytics.gg/poe-2/guides/runes-of-aldur`, `mobalytics.gg/poe-2/guides/grand-expeditions-and-logbooks`, `poe2db.tw/us/Runeshape_Combinations` (324 recipes), and `rankedboost.com/path-of-exile-2/runeshape-combinations/` (323 priced recipes).

1. **Explosive Coverage (1 Charge per Runeshape):**
   - A single explosive circle touching a Verisium/Ezomyte Remnant (`Expedition2Encounter`) is enough to unlock it. Do **not** stack 2+ explosives on the same Runeshape to "charge" extra sockets.
   - Socket count is rolled at map generation (e.g., `5–6`; Grand Expedition *Fallen Stars* guarantees `5+`).
   - Guarantee every reachable `RuneshapeOrBoss` gets 1 charge before packing extra charges onto plain `MonsterMarker`-only clusters (keep `>=10f` center offset so placement clicks don't pop open `RuneshapeConbinationsUi`).
2. **Recipe Value Reality:**
   - **Longer recipes do not always pay best** (e.g., top 2-rune 1-wave recipes can pay `~35 Ex` vs `<1 Ex` worst; top 3-rune can beat many longer recipes). Always score enabled recipes rather than blindly maximizing rune length.
3. **`ExpeditionRuneshapeTask` Phase 2 Guards:**
   - **Open Recipe List Before Combining (`ShouldOpenRecipeListBeforeCombine`):** For `stage 0..5 && !hasSelectedRecipe` (tries `1–2`), always open `RuneshapeConbinationsUi` to select the highest-scored enabled recipe before clicking Hammer / `CombineRunes()` / `ShatterorCollect()`.
   - **No Early Completion / Blacklist on Targetable Remnants:** Only treat `stage >= 6 && !uiVisible` as completed when `shatterClicked || !isTargetable` (`ShouldTreatNoUiStage6AsCompleted`), and never permanently blacklist a still-`Targetable` Runeshape during an active detonation wave or after early `!uiVisible` fallback retries (`ShouldBlacklistNoUiRemnant`).
   - **Log Selected Recipe:** Always log `SelectedRecipe` when clicking Hammer / `ShatterorCollect()`.
