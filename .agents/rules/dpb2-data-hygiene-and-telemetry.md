---
trigger: model_decision
description: Data hygiene invariants for BotLearnerService EWMA metrics, DeathEvents.jsonl effect forensics, Supervisor incident triage, and local evidence/exiledata usage.
---

# DPB2 Data Hygiene & Telemetry Forensics

1. **Waystone / Hazard Learner Filtering (`BotLearnerService`)**:
   - Never rely solely on an exact-match denylist for `PerModDeathEwma` or fatal-mod blacklists. Exclude non-hazard metadata via prefix/substring/suffix rules (`*Seed`, `*ArtVariation`, `*Biome`, `MapAtlasNodeHas*`, `*ItemDropQuantity*`, `*ItemDropRarity*`, `*DroppedItemRarity*`, `*TowerAugment*`, `*SlainExperience*`, and league/biome/spawn toggles) while preserving real combat modifiers (`MapMonsters*`, `MapEnfeeble*`, `MapGroundIce*`, `MapBaseGroundFireDamage*`, `MapPlayerChargesGained*`).
   - Always normalize persisted `Learner/*.json` files on load and keep unit tests covering both filtered meta-stats and preserved combat hazards (`DataHygieneLearnerTests`).

2. **Death Forensics (`DeathEvents.jsonl`)**:
   - Never log effects with `ef.Name ?? ef.Metadata` (PoE2 returns non-null generic `"Effect"`). Resolve `ef.Components?.AnimatedComponent?.BaseAnimatedObjectEntity?.Metadata` first, then non-generic `ef.Metadata` (not `"Metadata/Effects/Effect"`), then `$"{ef.Name}({ef.Metadata})"`.

3. **Incident & Telemetry Triage**:
   - Before tuning blind, group `reports/supervisor/incident_*.json` by incident type and message to catch dominant failure classes (e.g., `[TabControl.Row] Selection aborted` before `SwitchToTabKeyboard` fallback).
   - Check local `evidence/exiledata/poe2/<patch>/` tables before hardcoding daemon, buff, area, essence, augment, liquid-emotion, or unique lists.
