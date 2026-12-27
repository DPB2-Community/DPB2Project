using System;
using System.Collections.Generic;
using System.IO;
using DreamPoeBot.Loki.Game;
using DreamPoeBot.Loki.Game.GameData;
using ForbiddenRitesSuite.Bot;
using Xunit;

namespace ForbiddenRitesSuite.Tests
{
    [Collection("WaystoneManagerState")]
    public class EndgameSafeguardsTests
    {
        // =====================================================================
        // 1. TrialOfChaosTask Campaign / Act / Map-Safe Gating
        // =====================================================================

        [Fact]
        public void TrialOfChaos_BlocksCampaignActs1To2AndActs4To6_EvenWithQualifyingUltimatum()
        {
            // Act 1 & Act 2 towns/fields must never be hijacked
            Assert.False(TrialOfChaosTask.ShouldActivelySeekTempleOfChaos(
                isInGame: true, hasMe: true, enableTrialOfChaos: true, autoRunEndgameUltimatums: true,
                hasQualifyingUltimatum: true, inChaosArea: false, isMap: false,
                currentAct: 1, currentAreaId: "G1_town", isTownOrHideout: true,
                isEndgameUnlocked: false, hasOpenUnfinishedMapPortal: false,
                hasAct4PlusWaypoint: false, hasChaosOrChimeralWaypoint: true, hasActiveNonChaosCampaignQuest: false));

            Assert.False(TrialOfChaosTask.ShouldActivelySeekTempleOfChaos(
                isInGame: true, hasMe: true, enableTrialOfChaos: true, autoRunEndgameUltimatums: true,
                hasQualifyingUltimatum: true, inChaosArea: false, isMap: false,
                currentAct: 2, currentAreaId: "G2_town", isTownOrHideout: true,
                isEndgameUnlocked: false, hasOpenUnfinishedMapPortal: false,
                hasAct4PlusWaypoint: false, hasChaosOrChimeralWaypoint: true, hasActiveNonChaosCampaignQuest: false));

            // Acts 4-6 campaign must never be hijacked (matching Task.SekhemasTrial curAct >= 4 guard)
            foreach (int act in new[] { 4, 5, 6 })
            {
                Assert.False(TrialOfChaosTask.ShouldActivelySeekTempleOfChaos(
                    isInGame: true, hasMe: true, enableTrialOfChaos: true, autoRunEndgameUltimatums: true,
                    hasQualifyingUltimatum: true, inChaosArea: false, isMap: false,
                    currentAct: act, currentAreaId: $"G{act}_town", isTownOrHideout: true,
                    isEndgameUnlocked: false, hasOpenUnfinishedMapPortal: false,
                    hasAct4PlusWaypoint: true, hasChaosOrChimeralWaypoint: true, hasActiveNonChaosCampaignQuest: false));
            }
        }

        [Fact]
        public void TrialOfChaos_BlocksAct3FieldZonesAndActiveNonChaosQuests_AllowsChimeralWetlandsAndChaosArea()
        {
            // Holding an Ultimatum in Act 3 field zones outside Chimeral Wetlands (e.g. G3_3, G3_6_1, G3_11, G3_17) must not hijack
            foreach (string zoneId in new[] { "G3_1", "G3_3", "G3_6_1", "G3_6_2", "G3_7", "G3_11", "G3_14", "G3_17" })
            {
                Assert.False(TrialOfChaosTask.ShouldActivelySeekTempleOfChaos(
                    isInGame: true, hasMe: true, enableTrialOfChaos: true, autoRunEndgameUltimatums: false,
                    hasQualifyingUltimatum: true, inChaosArea: false, isMap: false,
                    currentAct: 3, currentAreaId: zoneId, isTownOrHideout: false,
                    isEndgameUnlocked: false, hasOpenUnfinishedMapPortal: false,
                    hasAct4PlusWaypoint: false, hasChaosOrChimeralWaypoint: true, hasActiveNonChaosCampaignQuest: false));
            }

            // G3_town with active non-Chaos quest or without Chaos/Chimeral waypoint must not hijack
            Assert.False(TrialOfChaosTask.ShouldActivelySeekTempleOfChaos(
                isInGame: true, hasMe: true, enableTrialOfChaos: true, autoRunEndgameUltimatums: false,
                hasQualifyingUltimatum: true, inChaosArea: false, isMap: false,
                currentAct: 3, currentAreaId: "G3_town", isTownOrHideout: true,
                isEndgameUnlocked: false, hasOpenUnfinishedMapPortal: false,
                hasAct4PlusWaypoint: false, hasChaosOrChimeralWaypoint: true, hasActiveNonChaosCampaignQuest: true));

            Assert.False(TrialOfChaosTask.ShouldActivelySeekTempleOfChaos(
                isInGame: true, hasMe: true, enableTrialOfChaos: true, autoRunEndgameUltimatums: false,
                hasQualifyingUltimatum: true, inChaosArea: false, isMap: false,
                currentAct: 3, currentAreaId: "G3_town", isTownOrHideout: true,
                isEndgameUnlocked: false, hasOpenUnfinishedMapPortal: false,
                hasAct4PlusWaypoint: false, hasChaosOrChimeralWaypoint: false, hasActiveNonChaosCampaignQuest: false));

            // G3_5 (Chimeral Wetlands) and G3_town (with WP + no overriding quest) allow seeking Temple of Chaos
            Assert.True(TrialOfChaosTask.ShouldActivelySeekTempleOfChaos(
                isInGame: true, hasMe: true, enableTrialOfChaos: true, autoRunEndgameUltimatums: false,
                hasQualifyingUltimatum: true, inChaosArea: false, isMap: false,
                currentAct: 3, currentAreaId: "G3_5", isTownOrHideout: false,
                isEndgameUnlocked: false, hasOpenUnfinishedMapPortal: false,
                hasAct4PlusWaypoint: false, hasChaosOrChimeralWaypoint: true, hasActiveNonChaosCampaignQuest: false));

            Assert.True(TrialOfChaosTask.ShouldActivelySeekTempleOfChaos(
                isInGame: true, hasMe: true, enableTrialOfChaos: true, autoRunEndgameUltimatums: false,
                hasQualifyingUltimatum: true, inChaosArea: false, isMap: false,
                currentAct: 3, currentAreaId: "G3_town", isTownOrHideout: true,
                isEndgameUnlocked: false, hasOpenUnfinishedMapPortal: false,
                hasAct4PlusWaypoint: false, hasChaosOrChimeralWaypoint: true, hasActiveNonChaosCampaignQuest: false));

            // Once already inside Temple of Chaos Airlock/Trial arena, always allowed
            Assert.True(TrialOfChaosTask.ShouldActivelySeekTempleOfChaos(
                isInGame: true, hasMe: true, enableTrialOfChaos: true, autoRunEndgameUltimatums: false,
                hasQualifyingUltimatum: true, inChaosArea: true, isMap: false,
                currentAct: 3, currentAreaId: "G3_10_Airlock", isTownOrHideout: false,
                isEndgameUnlocked: false, hasOpenUnfinishedMapPortal: false,
                hasAct4PlusWaypoint: true, hasChaosOrChimeralWaypoint: true, hasActiveNonChaosCampaignQuest: true));
        }

        [Fact]
        public void TrialOfChaos_BlocksActiveMapsAndUnfinishedPortals_AllowsEndgameHideoutOnlyWhenOptedIn()
        {
            // Active map must NEVER return true (even with AutoRunEndgameUltimatums=true)
            Assert.False(TrialOfChaosTask.ShouldActivelySeekTempleOfChaos(
                isInGame: true, hasMe: true, enableTrialOfChaos: true, autoRunEndgameUltimatums: true,
                hasQualifyingUltimatum: true, inChaosArea: false, isMap: true,
                currentAct: 10, currentAreaId: "MapRustbowl", isTownOrHideout: false,
                isEndgameUnlocked: true, hasOpenUnfinishedMapPortal: false,
                hasAct4PlusWaypoint: true, hasChaosOrChimeralWaypoint: true, hasActiveNonChaosCampaignQuest: false));

            // Endgame Hideout with AutoRunEndgameUltimatums=false must not hijack
            Assert.False(TrialOfChaosTask.ShouldActivelySeekTempleOfChaos(
                isInGame: true, hasMe: true, enableTrialOfChaos: true, autoRunEndgameUltimatums: false,
                hasQualifyingUltimatum: true, inChaosArea: false, isMap: false,
                currentAct: 10, currentAreaId: "HideoutShoreline", isTownOrHideout: true,
                isEndgameUnlocked: true, hasOpenUnfinishedMapPortal: false,
                hasAct4PlusWaypoint: true, hasChaosOrChimeralWaypoint: true, hasActiveNonChaosCampaignQuest: false));

            // Open unfinished map portal in Hideout must not be hijacked
            Assert.False(TrialOfChaosTask.ShouldActivelySeekTempleOfChaos(
                isInGame: true, hasMe: true, enableTrialOfChaos: true, autoRunEndgameUltimatums: true,
                hasQualifyingUltimatum: true, inChaosArea: false, isMap: false,
                currentAct: 10, currentAreaId: "HideoutShoreline", isTownOrHideout: true,
                isEndgameUnlocked: true, hasOpenUnfinishedMapPortal: true,
                hasAct4PlusWaypoint: true, hasChaosOrChimeralWaypoint: true, hasActiveNonChaosCampaignQuest: false));

            // Endgame Hideout with AutoRunEndgameUltimatums=true and no open map portal -> allowed
            Assert.True(TrialOfChaosTask.ShouldActivelySeekTempleOfChaos(
                isInGame: true, hasMe: true, enableTrialOfChaos: true, autoRunEndgameUltimatums: true,
                hasQualifyingUltimatum: true, inChaosArea: false, isMap: false,
                currentAct: 10, currentAreaId: "HideoutShoreline", isTownOrHideout: true,
                isEndgameUnlocked: true, hasOpenUnfinishedMapPortal: false,
                hasAct4PlusWaypoint: true, hasChaosOrChimeralWaypoint: true, hasActiveNonChaosCampaignQuest: false));
        }

        [Fact]
        public void TrialOfChaos_HasActiveNonChaosCampaignQuest_DistinguishesAct3ProgressFromChaosTracker()
        {
            // Generic Act 3 tracker ("Legacy of the Vaal") or Chaos quest text alone should not falsely block G3_5
            Assert.False(TrialOfChaosTask.HasActiveNonChaosCampaignQuest(
                new[] { "G3_town", "G3_5", "G3_10_Airlock" },
                new[] { "Legacy of the Vaal: Explore Chimeral Wetlands", "Trial of Chaos: Enter the Temple of Chaos" }));

            // Post-G3_5 or Act 4+ waypoints indicate campaign progressed past Chimeral Wetlands
            Assert.True(TrialOfChaosTask.HasActiveNonChaosCampaignQuest(
                new[] { "G3_town", "G3_5", "G3_11" },
                Array.Empty<string>()));

            Assert.True(TrialOfChaosTask.HasActiveNonChaosCampaignQuest(
                new[] { "G3_town", "G3_5", "G4_town" },
                Array.Empty<string>()));

            // Explicit non-Chaos campaign quest text blocks hijacking from G3_town
            Assert.True(TrialOfChaosTask.HasActiveNonChaosCampaignQuest(
                new[] { "G3_town", "G3_5" },
                new[] { "Secrets of the Vaal: Defeat Queen of Filth in Apex of Filth" }));
        }

        // =====================================================================
        // 2. EndgameHubUnlockTask Origin Tower & Reliquary Vault Support
        // =====================================================================

        [Fact]
        public void EndgameHubUnlockTask_RecognizesOriginTowerAndReliquaryVault_AndMapsPendingHubQuests()
        {
            // Area name & ID matching
            Assert.True(EndgameHubUnlockTask.IsTargetEndgameHubArea("The Origin Tower"));
            Assert.True(EndgameHubUnlockTask.IsTargetEndgameHubArea("Origin Tower"));
            Assert.True(EndgameHubUnlockTask.IsTargetEndgameHubArea("The Reliquary Vault"));
            Assert.True(EndgameHubUnlockTask.IsTargetEndgameHubArea("Reliquary Vault"));
            Assert.True(EndgameHubUnlockTask.IsTargetEndgameHubArea(string.Empty, "MapUberBoss_Divinity"));
            Assert.True(EndgameHubUnlockTask.IsTargetEndgameHubArea(string.Empty, "MapVoidReliquary"));
            Assert.False(EndgameHubUnlockTask.IsTargetEndgameHubArea("Rustbowl", "MapRustbowl"));

            // Pending hub quest matching: Origin Tower / Arbiter of Divinity -> TheOriginTower
            Assert.True(EndgameHubUnlockTask.TryMatchPendingHubQuest(
                "EndgameQuestOriginTower",
                "Travel to The Origin Tower and confront the Arbiter of Divinity",
                out var originHub));
            Assert.Equal(LokiPoe.InGameState.WorldUi.EndGameRightWaypointType.TheOriginTower, originHub);

            Assert.True(EndgameHubUnlockTask.TryMatchPendingHubQuest(
                "EndgameQuestInvestigateTower",
                "Reach The Origin Tower",
                out var towerHub));
            Assert.Equal(LokiPoe.InGameState.WorldUi.EndGameRightWaypointType.TheOriginTower, towerHub);

            // Precursor Tower quest text without Origin Tower must NOT falsely route to TheOriginTower
            Assert.False(EndgameHubUnlockTask.TryMatchPendingHubQuest(
                "EndgameQuestInvestigateTower",
                "Speak to Doryani about the Precursor Tower",
                out _));

            // Ritual must still map exclusively to CaerTarth (never Origin Tower)
            Assert.True(EndgameHubUnlockTask.TryMatchPendingHubQuest(
                "EndgameLeagueRitual",
                "Travel to Caer Tarth",
                out var ritualHub));
            Assert.Equal(LokiPoe.InGameState.WorldUi.EndGameRightWaypointType.CaerTarth, ritualHub);

            // Completed quests must not match
            Assert.False(EndgameHubUnlockTask.TryMatchPendingHubQuest(
                "EndgameQuestOriginTower",
                "Quest Complete",
                out _));
        }

        // =====================================================================
        // 3. WaystoneDangerThresholds.DefaultRules & WaystoneManager Parity
        // =====================================================================

        [Theory]
        [InlineData("Monsters Penetrate 15% Elemental Resistances", WaystoneDangerLevel.Dangerous, true)]
        [InlineData("Monsters Penetrate 10% Elemental Resistances", WaystoneDangerLevel.Dangerous, true)]
        [InlineData("Monsters Penetrate 6% Elemental Resistances", WaystoneDangerLevel.Warning, false)]
        [InlineData("Monsters Penetrate 3% Elemental Resistances", WaystoneDangerLevel.Safe, false)]
        [InlineData("Rare Monsters have Mana Siphon", WaystoneDangerLevel.Dangerous, true)]
        [InlineData("Rare Monsters have Mana Siphoning", WaystoneDangerLevel.Dangerous, true)]
        [InlineData("Players deal no Damage for 3 out of every 10 seconds", WaystoneDangerLevel.Dangerous, true)]
        [InlineData("Players are Marked for Death", WaystoneDangerLevel.Dangerous, true)]
        [InlineData("Monsters inflict Grasping Vines on Hit", WaystoneDangerLevel.Dangerous, true)]
        [InlineData("Monsters have 40% increased Maximum Life", WaystoneDangerLevel.Safe, false)]
        public void WaystoneDangerThresholds_And_WaystoneManager_StayInSyncForPoE2_1_0LethalMods(
            string modText,
            WaystoneDangerLevel expectedLevel,
            bool expectedLethal)
        {
            WaystoneManager.ClearRuntimeBlacklistedStats();
            try
            {
                WaystoneDangerLevel actualLevel = WaystoneDangerThresholds.EvaluateModText(modText);
                Assert.Equal(expectedLevel, actualLevel);

                bool actualTextLethal = WaystoneManager.IsLethalModifierText(modText);
                Assert.Equal(expectedLethal, actualTextLethal);

                bool actualSnapshotLethal = WaystoneManager.HasLethalModifierSnapshot(
                    isIdentified: true,
                    isCorrupted: false,
                    rarity: Rarity.Rare,
                    stats: null,
                    affixes: new[] { (modText, string.Empty) },
                    enableLethalGuard: true);
                Assert.Equal(expectedLethal, actualSnapshotLethal);
            }
            finally
            {
                WaystoneManager.ClearRuntimeBlacklistedStats();
            }
        }

        [Fact]
        public void WaystoneManager_StatAndAffixParity_HoldsForPoE2_1_0Stats()
        {
            WaystoneManager.ClearRuntimeBlacklistedStats();
            try
            {
                // Penetration < 10% is non-lethal; >= 10% is lethal
                Assert.False(WaystoneManager.HasLethalModifierSnapshot(
                    true, false, Rarity.Rare,
                    new Dictionary<StatTypeGGG, int> { [StatTypeGGG.MapMonstersPenetrateElementalResistancesPct] = 8 },
                    null));

                Assert.True(WaystoneManager.HasLethalModifierSnapshot(
                    true, false, Rarity.Rare,
                    new Dictionary<StatTypeGGG, int> { [StatTypeGGG.MapMonstersPenetrateElementalResistancesPct] = 10 },
                    null));

                // Mana Siphoning, Deal No Damage, Grasping Vines stats and PascalCase internal names match
                Assert.True(WaystoneManager.HasLethalModifierSnapshot(
                    true, false, Rarity.Rare,
                    new Dictionary<StatTypeGGG, int> { [StatTypeGGG.MapGroundManaSiphoning] = 1 },
                    null));
                Assert.True(WaystoneManager.HasLethalModifierSnapshot(
                    true, false, Rarity.Rare,
                    new Dictionary<StatTypeGGG, int> { [StatTypeGGG.MapDealNoDamageIfLessThanXPlayersNearby] = 1 },
                    null));
                Assert.True(WaystoneManager.HasLethalModifierSnapshot(
                    true, false, Rarity.Rare,
                    new Dictionary<StatTypeGGG, int> { [StatTypeGGG.MapMonsterAddXGraspingVinesOnHit] = 1 },
                    null));

                // PascalCase InternalName parity via DefaultRules
                foreach (string internalName in new[]
                {
                    "MapRareMonstersManaSiphoning",
                    "MapPlayerDealNoDamage",
                    "MapPlayerMarkedForDeath",
                    "MapMonstersGraspingVine"
                })
                {
                    Assert.Equal(WaystoneDangerLevel.Dangerous, WaystoneDangerThresholds.EvaluateModText(internalName));
                    Assert.True(WaystoneManager.IsLethalModifierText(internalName));
                }
            }
            finally
            {
                WaystoneManager.ClearRuntimeBlacklistedStats();
            }
        }

        [Fact]
        public void MapDeviceTask_IsNewPostTraversePortal_Enforces04615NewPortalOnlyContract()
        {
            var preExisting = new HashSet<int> { 101, 202 };
            Assert.False(MapDeviceTask.IsNewPostTraversePortal(0, preExisting));
            Assert.False(MapDeviceTask.IsNewPostTraversePortal(101, preExisting));
            Assert.False(MapDeviceTask.IsNewPostTraversePortal(202, preExisting));
            Assert.True(MapDeviceTask.IsNewPostTraversePortal(303, preExisting));
            Assert.True(MapDeviceTask.IsNewPostTraversePortal(101, null));

            string root = SuiteTestHelpers.ResolveRepoRoot();
            string src = File.ReadAllText(Path.Combine(root, "ForbiddenRitesSuite", "ForbiddenRitesBot", "MapDeviceTask.cs"));
            Assert.DoesNotContain("?? FindActiveUncompletedMapPortal(requiredMapName: mapDeviceTitle)", src);
            Assert.Contains("IsNewPostTraversePortal(spawnedPortal.Id, preTraversePortalIds)", src);
        }

        [Theory]
        [InlineData("metadata/terrain/maps/alpineridge/tiles/features/boss_room_01.tdt", true)]
        [InlineData("metadata/terrain/maps/backwash/tiles/backwashbosspool_01.tdt", true)]
        [InlineData("metadata/terrain/maps/bazaar/tiles/bazaar_boss_01.tdt", true)]
        [InlineData("metadata/terrain/maps/cenotes/tiles/cenotesarena01.tdt", true)]
        [InlineData("metadata/terrain/maps/precursortower/tiles/tower_boss_elevator_01.tdt", true)]
        [InlineData("metadata/terrain/maps/savanna/tiles/dune_platform_feature_01.tdt", true)]
        [InlineData("metadata/terrain/maps/marrow/tiles/ambush_centerholelarge_01.tdt", true)]
        [InlineData("metadata/terrain/maps/wetlands/tiles/wetlands_boss_01.tdt", true)]
        [InlineData("metadata/terrain/maps/precipice/tiles/twilightarena.tdt", true)]
        [InlineData("metadata/terrain/maps/seepage/tiles/seepagearenacenter.tdt", true)]
        [InlineData("metadata/terrain/maps/alpineridge/tiles/normal_corridor_01.tdt", false)]
        public void TryMatchEndgameMapTile_MatchesExpandedBossArenaSignatures(string tilePath, bool expectedMatch)
        {
            string actual = Poe2RadarLandmarkScanner.TryMatchEndgameMapTile(tilePath);
            if (expectedMatch)
                Assert.Equal("MapBossArena", actual);
            else
                Assert.Null(actual);
        }

        [Fact]
        public void LootAndInteract_RecordInteractSuccessAndCheckLoop_BlocksOnThirdAttempt()
        {
            const int testEntityId = 99887766;
            Assert.False(LootAndInteractTask.RecordInteractSuccessAndCheckLoop(0));
            Assert.False(LootAndInteractTask.RecordInteractSuccessAndCheckLoop(testEntityId));
            Assert.False(LootAndInteractTask.RecordInteractSuccessAndCheckLoop(testEntityId));
            Assert.True(LootAndInteractTask.RecordInteractSuccessAndCheckLoop(testEntityId));
        }

        [Fact]
        public void StrayLowTierWaystoneGuard_StashesLowTierAndRetriesPostCraftReplenish()
        {
            // Stray T3 (<=10) must be stashed when T14+ exists and RunHighestStashWaystonesAfterDrain is active
            Assert.True(TownVendorAndStashTask.ShouldStashStrayLowTierWaystone(3, 15, runHighestAfter: true, drainT1: false));
            Assert.True(TownVendorAndStashTask.ShouldStashStrayLowTierWaystone(10, 14, runHighestAfter: true, drainT1: false));
            Assert.False(TownVendorAndStashTask.ShouldStashStrayLowTierWaystone(11, 15, runHighestAfter: true, drainT1: false));
            Assert.False(TownVendorAndStashTask.ShouldStashStrayLowTierWaystone(3, 13, runHighestAfter: true, drainT1: false));
            Assert.False(TownVendorAndStashTask.ShouldStashStrayLowTierWaystone(1, 15, runHighestAfter: true, drainT1: true));
            Assert.False(TownVendorAndStashTask.ShouldStashStrayLowTierWaystone(3, 15, runHighestAfter: false, drainT1: false));
            Assert.False(TownVendorAndStashTask.ShouldStashStrayLowTierWaystone(3, 15, runHighestAfter: true, drainT1: false, isProtectedReforge: true));

            // Post-craft lethal-roll retry triggers when 0 T14+ remain or <2 highest-tier remain, bounded to MaxPostCraftWaystoneRetries
            Assert.True(TownVendorAndStashTask.ShouldRetryHighestWaystoneReplenish(
                runnableT14PlusCount: 0, runnableHighestTierCount: 0, highestStashTier: 15,
                runHighestAfter: true, drainT1: false, retryPass: 0));
            Assert.True(TownVendorAndStashTask.ShouldRetryHighestWaystoneReplenish(
                runnableT14PlusCount: 1, runnableHighestTierCount: 1, highestStashTier: 15,
                runHighestAfter: true, drainT1: false, retryPass: 1));
            Assert.False(TownVendorAndStashTask.ShouldRetryHighestWaystoneReplenish(
                runnableT14PlusCount: 0, runnableHighestTierCount: 0, highestStashTier: 15,
                runHighestAfter: true, drainT1: false, retryPass: 2));
            Assert.False(TownVendorAndStashTask.ShouldRetryHighestWaystoneReplenish(
                runnableT14PlusCount: 2, runnableHighestTierCount: 2, highestStashTier: 15,
                runHighestAfter: true, drainT1: false, retryPass: 0));
            Assert.False(TownVendorAndStashTask.ShouldRetryHighestWaystoneReplenish(
                runnableT14PlusCount: 0, runnableHighestTierCount: 0, highestStashTier: 12,
                runHighestAfter: true, drainT1: false, retryPass: 0));

            // MapDeviceTask refuses T3 fallback and requests sustain once per area hash when sustain passes are not exhausted
            Assert.True(MapDeviceTask.ShouldRequestHighTierSustainInsteadOfLowTierFallback(
                runHighestStashWaystonesAfterDrain: true,
                drainTier1WaystonesFirst: false,
                deathTierStepDownMapsRemaining: 0,
                bestRunnableBackpackTier: 3,
                hasExhaustedSustainPasses: false,
                alreadyRequestedThisAreaHash: false));
            Assert.False(MapDeviceTask.ShouldRequestHighTierSustainInsteadOfLowTierFallback(
                runHighestStashWaystonesAfterDrain: true,
                drainTier1WaystonesFirst: false,
                deathTierStepDownMapsRemaining: 0,
                bestRunnableBackpackTier: 14,
                hasExhaustedSustainPasses: false,
                alreadyRequestedThisAreaHash: false));
            Assert.False(MapDeviceTask.ShouldRequestHighTierSustainInsteadOfLowTierFallback(
                runHighestStashWaystonesAfterDrain: true,
                drainTier1WaystonesFirst: false,
                deathTierStepDownMapsRemaining: 1,
                bestRunnableBackpackTier: 3,
                hasExhaustedSustainPasses: false,
                alreadyRequestedThisAreaHash: false));
            Assert.False(MapDeviceTask.ShouldRequestHighTierSustainInsteadOfLowTierFallback(
                runHighestStashWaystonesAfterDrain: true,
                drainTier1WaystonesFirst: false,
                deathTierStepDownMapsRemaining: 0,
                bestRunnableBackpackTier: 3,
                hasExhaustedSustainPasses: true,
                alreadyRequestedThisAreaHash: false));
            Assert.False(MapDeviceTask.ShouldRequestHighTierSustainInsteadOfLowTierFallback(
                runHighestStashWaystonesAfterDrain: true,
                drainTier1WaystonesFirst: false,
                deathTierStepDownMapsRemaining: 0,
                bestRunnableBackpackTier: 3,
                hasExhaustedSustainPasses: false,
                alreadyRequestedThisAreaHash: true));
        }

        [Fact]
        public void ShouldHoldForBossDeathOrLootSettle_HoldsDuringDeathAnimationAndStaggeredLootSettle()
        {
            // Dying animation hold (!bossKilledLogged, hasDyingBossNearLastPos=true) holds up to 8500ms safety cap
            Assert.True(EndgameMapTask.ShouldHoldForBossDeathOrLootSettle(
                sawBossInMap: true, bossKilledLogged: false, hasDyingBossNearLastPos: true,
                bossDropsSettled: false, bossDropsMaterialized: false, sawBossDropsMaterialized: false, elapsedMs: 0));
            Assert.True(EndgameMapTask.ShouldHoldForBossDeathOrLootSettle(
                sawBossInMap: true, bossKilledLogged: false, hasDyingBossNearLastPos: true,
                bossDropsSettled: false, bossDropsMaterialized: false, sawBossDropsMaterialized: false, elapsedMs: 8499));
            Assert.False(EndgameMapTask.ShouldHoldForBossDeathOrLootSettle(
                sawBossInMap: true, bossKilledLogged: false, hasDyingBossNearLastPos: true,
                bossDropsSettled: false, bossDropsMaterialized: false, sawBossDropsMaterialized: false, elapsedMs: 8500));
            Assert.False(EndgameMapTask.ShouldHoldForBossDeathOrLootSettle(
                sawBossInMap: true, bossKilledLogged: false, hasDyingBossNearLastPos: false,
                bossDropsSettled: false, bossDropsMaterialized: false, sawBossDropsMaterialized: false, elapsedMs: 100));

            // Post-kill loot settle: yields immediately when drops are currently visible,
            // holds up to 8500ms if no drops seen yet, and holds up to 6000ms after first drop for staggered drops
            Assert.False(EndgameMapTask.ShouldHoldForBossDeathOrLootSettle(
                sawBossInMap: true, bossKilledLogged: true, hasDyingBossNearLastPos: false,
                bossDropsSettled: false, bossDropsMaterialized: true, sawBossDropsMaterialized: true, elapsedMs: 500));
            Assert.True(EndgameMapTask.ShouldHoldForBossDeathOrLootSettle(
                sawBossInMap: true, bossKilledLogged: true, hasDyingBossNearLastPos: false,
                bossDropsSettled: false, bossDropsMaterialized: false, sawBossDropsMaterialized: true, elapsedMs: 4500));
            Assert.True(EndgameMapTask.ShouldHoldForBossDeathOrLootSettle(
                sawBossInMap: true, bossKilledLogged: true, hasDyingBossNearLastPos: false,
                bossDropsSettled: false, bossDropsMaterialized: false, sawBossDropsMaterialized: true, elapsedMs: 5999));
            Assert.False(EndgameMapTask.ShouldHoldForBossDeathOrLootSettle(
                sawBossInMap: true, bossKilledLogged: true, hasDyingBossNearLastPos: false,
                bossDropsSettled: false, bossDropsMaterialized: false, sawBossDropsMaterialized: true, elapsedMs: 6000));
            Assert.True(EndgameMapTask.ShouldHoldForBossDeathOrLootSettle(
                sawBossInMap: true, bossKilledLogged: true, hasDyingBossNearLastPos: false,
                bossDropsSettled: false, bossDropsMaterialized: false, sawBossDropsMaterialized: false, elapsedMs: 8499));
            Assert.False(EndgameMapTask.ShouldHoldForBossDeathOrLootSettle(
                sawBossInMap: true, bossKilledLogged: true, hasDyingBossNearLastPos: false,
                bossDropsSettled: false, bossDropsMaterialized: false, sawBossDropsMaterialized: false, elapsedMs: 8500));
            Assert.False(EndgameMapTask.ShouldHoldForBossDeathOrLootSettle(
                sawBossInMap: true, bossKilledLogged: true, hasDyingBossNearLastPos: false,
                bossDropsSettled: true, bossDropsMaterialized: false, sawBossDropsMaterialized: true, elapsedMs: 500));

            string root = SuiteTestHelpers.ResolveRepoRoot();
            string squireSrc = File.ReadAllText(Path.Combine(root, "ForbiddenRitesSuite", "SquirechairRoutine", "SquirechairRoutine.cs"));
            Assert.Contains("Coroutines.FinishCurrentAction(false)", squireSrc);
            Assert.Contains("Coroutine.Sleep(320)", squireSrc);
        }

        [Fact]
        public void SpecialChestCompletionAndCloseRangeRetry_NeverMarksUnopenedChestCompletedAndRecoversWithin30f()
        {
            // 1. Live unopened chest (!IsOpened) is NEVER considered Completed (even if temporarily untargetable or StrongBox-locked)
            Assert.False(LootAndInteractTask.IsChestMechanicCompleted(
                isOpened: false, isStrongBox: false, isLocked: false, isTargetable: true, isConquerorsSupplies: false));
            Assert.False(LootAndInteractTask.IsChestMechanicCompleted(
                isOpened: false, isStrongBox: false, isLocked: false, isTargetable: false, isConquerorsSupplies: false));
            Assert.False(LootAndInteractTask.IsChestMechanicCompleted(
                isOpened: false, isStrongBox: true, isLocked: true, isTargetable: false, isConquerorsSupplies: false));
            Assert.True(LootAndInteractTask.IsChestMechanicCompleted(
                isOpened: true, isStrongBox: false, isLocked: false, isTargetable: false, isConquerorsSupplies: false));

            // 2. Unreachable chest blacklisted from afar (>30f) stays skipped while far,
            //    re-enables when player closes within <=30f and chest is valid/targetable/unopened/unlocked,
            //    and respects 30s close-range cooldown & 3-retry finite cap.
            Assert.False(LootAndInteractTask.ShouldAllowBlacklistedChestRetry(
                isValid: true, isTargetable: true, isOpened: false, isLocked: false,
                distToSelf: 45f, isBlacklistedOrUnreachable: true,
                closeRangeRetryCount: 0, closeRetryCooldownUntilMs: 0, nowMs: 1_000));

            Assert.True(LootAndInteractTask.ShouldAllowBlacklistedChestRetry(
                isValid: true, isTargetable: true, isOpened: false, isLocked: false,
                distToSelf: 13f, isBlacklistedOrUnreachable: true,
                closeRangeRetryCount: 0, closeRetryCooldownUntilMs: 0, nowMs: 1_000));

            // During 30s close-range cooldown -> suppressed
            Assert.False(LootAndInteractTask.ShouldAllowBlacklistedChestRetry(
                isValid: true, isTargetable: true, isOpened: false, isLocked: false,
                distToSelf: 13f, isBlacklistedOrUnreachable: true,
                closeRangeRetryCount: 1, closeRetryCooldownUntilMs: 31_000, nowMs: 20_000));

            // After 30s cooldown expires (< 3 retries) -> allowed again
            Assert.True(LootAndInteractTask.ShouldAllowBlacklistedChestRetry(
                isValid: true, isTargetable: true, isOpened: false, isLocked: false,
                distToSelf: 20f, isBlacklistedOrUnreachable: true,
                closeRangeRetryCount: 2, closeRetryCooldownUntilMs: 31_000, nowMs: 31_000));

            // At finite close-range retry cap (>= 3) -> permanently skipped
            Assert.False(LootAndInteractTask.ShouldAllowBlacklistedChestRetry(
                isValid: true, isTargetable: true, isOpened: false, isLocked: false,
                distToSelf: 13f, isBlacklistedOrUnreachable: true,
                closeRangeRetryCount: 3, closeRetryCooldownUntilMs: 31_000, nowMs: 90_000));

            // Opened chest -> never retried
            Assert.False(LootAndInteractTask.ShouldAllowBlacklistedChestRetry(
                isValid: true, isTargetable: true, isOpened: true, isLocked: false,
                distToSelf: 13f, isBlacklistedOrUnreachable: true,
                closeRangeRetryCount: 0, closeRetryCooldownUntilMs: 0, nowMs: 1_000));

            // Arrival at a live unopened SpecialChest that is temporarily !IsTargetable must NOT mark it Completed
            Assert.False(LootAndInteractTask.ShouldMarkMechanicArrivalCompleted(
                "SpecialChest", hasValidLiveObj: true, isDeliriumInteracted: false,
                isTargetable: false, isMechanicCompleted: false));
            Assert.True(LootAndInteractTask.ShouldMarkMechanicArrivalCompleted(
                "SpecialChest", hasValidLiveObj: true, isDeliriumInteracted: false,
                isTargetable: false, isMechanicCompleted: true));
        }

        [Fact]
        public void IncursionTempleCompleteRoomClearing_ClassifiesAllChestsAndHoldsRoomAdvanceAndExit()
        {
            // 1. Inside IncursionTemple / Atziri's Temple, ANY valid targetable !IsOpened && !IsLocked && !OpensOnDamage
            //    chest/stash/box is SpecialChest (even Normal/Magic without rare rarity), while OpensOnDamage breakables are excluded.
            Assert.True(LootAndInteractTask.ShouldTreatAsIncursionSpecialChest(
                "IncursionTemple", "Atziri's Temple",
                isValid: true, isTargetable: true, isOpened: false, isLocked: false, opensOnDamage: false));
            Assert.False(LootAndInteractTask.ShouldTreatAsIncursionSpecialChest(
                "IncursionTemple", "Atziri's Temple",
                isValid: true, isTargetable: true, isOpened: false, isLocked: false, opensOnDamage: true));
            Assert.False(LootAndInteractTask.ShouldTreatAsIncursionSpecialChest(
                "IncursionTemple", "Atziri's Temple",
                isValid: true, isTargetable: true, isOpened: true, isLocked: false, opensOnDamage: false));
            Assert.False(LootAndInteractTask.ShouldTreatAsIncursionSpecialChest(
                "MapRustbowl", "Rustbowl",
                isValid: true, isTargetable: true, isOpened: false, isLocked: false, opensOnDamage: false));

            // 2. Room rush holds while current room still has hostiles, unopened reachable chests, unactivated levers/interactables,
            //    or active RoomArenaBlocker/RoomMonsterBlocker locking the doors until room monsters are killed
            Assert.True(ZoneExplorerTask.ShouldHoldIncursionRoomBeforeNextRoom(true, false, false, false));
            Assert.True(ZoneExplorerTask.ShouldHoldIncursionRoomBeforeNextRoom(false, true, false, false));
            Assert.True(ZoneExplorerTask.ShouldHoldIncursionRoomBeforeNextRoom(false, false, true, false));
            Assert.True(ZoneExplorerTask.ShouldHoldIncursionRoomBeforeNextRoom(false, false, false, true));
            Assert.False(ZoneExplorerTask.ShouldHoldIncursionRoomBeforeNextRoom(false, false, false, false));

            // 3. Temple exit holds while any reachable active/boss room icon or unopened reachable chest remains
            Assert.True(ZoneExplorerTask.ShouldHoldIncursionTempleExit(true, false));
            Assert.True(ZoneExplorerTask.ShouldHoldIncursionTempleExit(false, true));
            Assert.False(ZoneExplorerTask.ShouldHoldIncursionTempleExit(false, false));

            // 4. PartyFollowLeader skips Temple levers / quest mechanisms in Atziri's Temple to prevent co-op lever desync
            Assert.True(LootAndInteractTask.ShouldSkipIncursionMechanismForFollower(
                BotOperatingMode.PartyFollowLeader, "IncursionTemple", "Atziri's Temple"));
            Assert.False(LootAndInteractTask.ShouldSkipIncursionMechanismForFollower(
                BotOperatingMode.SoloCampaignAndMaps, "IncursionTemple", "Atziri's Temple"));
        }

        [Fact]
        public void IncursionTempleLeaveGlobalWarningDialog_ConfirmsOnlyIntentionalTempleExitAndCancelsWhenHolding()
        {
            const string templeLeaveBody = "Temple is not yet complete. Are you sure you want to leave the area?";

            // Intentional exit inside IncursionTemple confirms YES / Confirm / empty ActionText
            Assert.True(ZoneExplorerTask.ShouldConfirmIncursionTempleLeaveDialog(
                isInIncursionTemple: true, dialogIsOpened: true,
                bodyText: templeLeaveBody, actionText: "YES", intentionalExit: true));
            Assert.True(ZoneExplorerTask.ShouldConfirmIncursionTempleLeaveDialog(
                isInIncursionTemple: true, dialogIsOpened: true,
                bodyText: templeLeaveBody, actionText: string.Empty, intentionalExit: true));

            // Negative guards: not intentional exit, not in temple, dialog closed, or unrelated warning text
            Assert.False(ZoneExplorerTask.ShouldConfirmIncursionTempleLeaveDialog(
                isInIncursionTemple: true, dialogIsOpened: true,
                bodyText: templeLeaveBody, actionText: "YES", intentionalExit: false));
            Assert.False(ZoneExplorerTask.ShouldConfirmIncursionTempleLeaveDialog(
                isInIncursionTemple: false, dialogIsOpened: true,
                bodyText: templeLeaveBody, actionText: "YES", intentionalExit: true));
            Assert.False(ZoneExplorerTask.ShouldConfirmIncursionTempleLeaveDialog(
                isInIncursionTemple: true, dialogIsOpened: false,
                bodyText: templeLeaveBody, actionText: "YES", intentionalExit: true));
            Assert.False(ZoneExplorerTask.ShouldConfirmIncursionTempleLeaveDialog(
                isInIncursionTemple: true, dialogIsOpened: true,
                bodyText: "Are you sure you want to destroy this item?", actionText: "YES", intentionalExit: true));
            Assert.False(ZoneExplorerTask.ShouldConfirmIncursionTempleLeaveDialog(
                isInIncursionTemple: true, dialogIsOpened: true,
                bodyText: "Reset all passive skill points?", actionText: "YES", intentionalExit: true));
            Assert.False(ZoneExplorerTask.ShouldConfirmIncursionTempleLeaveDialog(
                isInIncursionTemple: true, dialogIsOpened: true,
                bodyText: templeLeaveBody, actionText: "NO", intentionalExit: true));

            // Cancel when holdIncursionExit is active (!intentionalExit) and temple leave modal is open
            Assert.True(ZoneExplorerTask.ShouldCancelIncursionTempleLeaveDialog(
                isInIncursionTemple: true, dialogIsOpened: true,
                bodyText: templeLeaveBody, intentionalExit: false));
            Assert.False(ZoneExplorerTask.ShouldCancelIncursionTempleLeaveDialog(
                isInIncursionTemple: true, dialogIsOpened: true,
                bodyText: templeLeaveBody, intentionalExit: true));
            Assert.False(ZoneExplorerTask.ShouldCancelIncursionTempleLeaveDialog(
                isInIncursionTemple: true, dialogIsOpened: true,
                bodyText: "Are you sure you want to destroy this item?", intentionalExit: false));
        }

        [Fact]
        public void RitualShopResetAndBlacklistGuards_ClearsEarlyBlacklistWhenFinalRitualCompletes()
        {
            // When RitualsRemaining > 0 (e.g. early frontier exhausted before final Ritual #3 clears),
            // failing an altar walk/click must NOT permanently blacklist it.
            Assert.False(LootAndInteractTask.ShouldBlacklistRitualShopAltarOnFail(1));
            Assert.False(LootAndInteractTask.ShouldBlacklistRitualShopAltarOnFail(2));
            Assert.True(LootAndInteractTask.ShouldBlacklistRitualShopAltarOnFail(0));

            // Transitioning from active -> inactive or RitualsRemaining dropping (1 -> 0) resets earlier failed altar state
            Assert.True(LootAndInteractTask.ShouldResetFailedRitualShopAltars(
                previousRitualsRemaining: 1, currentRitualsRemaining: 0, wasRitualActive: false, isRitualActive: false));
            Assert.True(LootAndInteractTask.ShouldResetFailedRitualShopAltars(
                previousRitualsRemaining: 0, currentRitualsRemaining: 0, wasRitualActive: true, isRitualActive: false));
            Assert.False(LootAndInteractTask.ShouldResetFailedRitualShopAltars(
                previousRitualsRemaining: 0, currentRitualsRemaining: 0, wasRitualActive: false, isRitualActive: false));
        }

        [Fact]
        public void LoggedPoiBacktrack_BlocksPartyFollowLeaderCrossMapLowTierBacktrackEvenWhenActive()
        {
            Assert.True(LootAndInteractTask.IsLowTierBacktrackLabel("Item 'Scroll of Wisdom'"));
            Assert.False(LootAndInteractTask.IsLowTierBacktrackLabel("Item 'Divine Orb'"));

            // PartyFollowLeader must never backtrack >120f across map to Scroll of Wisdom (even if _activeBacktrackPoiId matched!)
            Assert.False(LootAndInteractTask.ShouldAllowLoggedPoiBacktrack(
                BotOperatingMode.PartyFollowLeader,
                inMapBacktrack: true,
                isActiveBacktrackPoi: true,
                distToSelf: 1361f,
                label: "Item 'Scroll of Wisdom'",
                hasForwardSeg: false,
                inForwardCorridor: true));

            // Also blocks long >120f non-ritual logged POI backtracks in PartyFollowLeader so mule never ping-pongs with leader
            Assert.False(LootAndInteractTask.ShouldAllowLoggedPoiBacktrack(
                BotOperatingMode.PartyFollowLeader,
                inMapBacktrack: true,
                isActiveBacktrackPoi: false,
                distToSelf: 450f,
                label: "Item 'Divine Orb'",
                hasForwardSeg: false,
                inForwardCorridor: true));

            // Close items within <=120f remain eligible
            Assert.True(LootAndInteractTask.ShouldAllowLoggedPoiBacktrack(
                BotOperatingMode.PartyFollowLeader,
                inMapBacktrack: true,
                isActiveBacktrackPoi: false,
                distToSelf: 80f,
                label: "Item 'Scroll of Wisdom'",
                hasForwardSeg: false,
                inForwardCorridor: true));
        }

        [Fact]
        public void NonUrgentGroundHazard_YieldsDuringOutOfCombatSprintTraversal()
        {
            var cfg = new ForbiddenRitesSuite.Routine.LichDecayRoutineConfig { EnergyShieldEscapePercent = 40f };

            // Out-of-combat CI traversal (0 hostiles, healthy ES 75%, urgent=False, no degen/beam) -> yield so Spacebar Sprint continues
            Assert.True(ForbiddenRitesSuite.Routine.ForbiddenRitesRoutine.ShouldYieldNonUrgentGroundHazardDuringTraversal(
                urgentExplosion: false,
                hasActiveBeamOrGroundDegen: false,
                hasNearbyHostiles: false,
                isCiHazard: true,
                healthPercent: 100f,
                energyShieldMax: 8000,
                energyShieldPercent: 75f,
                config: cfg));

            // With nearby combat hostiles, urgent explosion, active beam/degen, or low ES -> do NOT yield
            Assert.False(ForbiddenRitesSuite.Routine.ForbiddenRitesRoutine.ShouldYieldNonUrgentGroundHazardDuringTraversal(
                urgentExplosion: false, hasActiveBeamOrGroundDegen: false, hasNearbyHostiles: true,
                isCiHazard: true, healthPercent: 100f, energyShieldMax: 8000, energyShieldPercent: 75f, config: cfg));
            Assert.False(ForbiddenRitesSuite.Routine.ForbiddenRitesRoutine.ShouldYieldNonUrgentGroundHazardDuringTraversal(
                urgentExplosion: true, hasActiveBeamOrGroundDegen: false, hasNearbyHostiles: false,
                isCiHazard: true, healthPercent: 100f, energyShieldMax: 8000, energyShieldPercent: 75f, config: cfg));
            Assert.False(ForbiddenRitesSuite.Routine.ForbiddenRitesRoutine.ShouldYieldNonUrgentGroundHazardDuringTraversal(
                urgentExplosion: false, hasActiveBeamOrGroundDegen: true, hasNearbyHostiles: false,
                isCiHazard: true, healthPercent: 100f, energyShieldMax: 8000, energyShieldPercent: 75f, config: cfg));
            Assert.False(ForbiddenRitesSuite.Routine.ForbiddenRitesRoutine.ShouldYieldNonUrgentGroundHazardDuringTraversal(
                urgentExplosion: false, hasActiveBeamOrGroundDegen: false, hasNearbyHostiles: false,
                isCiHazard: true, healthPercent: 100f, energyShieldMax: 8000, energyShieldPercent: 42f, config: cfg));
        }

        [Fact]
        public void RavineT15CascadeGuards_PreventOneFailBlacklistsAndProtectDistantBossLandmark()
        {
            // 1. TryMoveTowardInteractableAsync must NOT return UnreachableOrStalled on fails == 1 (< maxMoveFails)
            Assert.Equal(LootAndInteractTask.ApproachStatus.Moving,
                LootAndInteractTask.EvaluateMoveFailureApproachStatus(currentFails: 1, maxMoveFails: 3));
            Assert.Equal(LootAndInteractTask.ApproachStatus.Moving,
                LootAndInteractTask.EvaluateMoveFailureApproachStatus(currentFails: 2, maxMoveFails: 3));
            Assert.Equal(LootAndInteractTask.ApproachStatus.UnreachableOrStalled,
                LootAndInteractTask.EvaluateMoveFailureApproachStatus(currentFails: 3, maxMoveFails: 3));

            // 2. When RitualsRemaining > 0 and no live targetable altar exists (e.g. just-completed altar turned tgt=False),
            //    Priority 3A yields instead of blacklisting cached far altars
            Assert.True(LootAndInteractTask.ShouldYieldRitualShopWhenNoLiveTargetableAltars(ritualsRemaining: 1, targetableLiveAltarCount: 0));
            Assert.False(LootAndInteractTask.ShouldYieldRitualShopWhenNoLiveTargetableAltars(ritualsRemaining: 0, targetableLiveAltarCount: 0));
            Assert.False(LootAndInteractTask.ShouldYieldRitualShopWhenNoLiveTargetableAltars(ritualsRemaining: 1, targetableLiveAltarCount: 1));

            // 3. Mover step-off & GridAndFrontier ResolvePathOrigin recover from unwalkable altar collision cells
            Assert.True(ForbiddenRitesSuite.Mover.ForbiddenRitesMover.ShouldStepOffUnwalkableOrigin(
                originIsWalkable: false,
                myPosition: new DreamPoeBot.Common.Vector2i(1823, 2182),
                snappedWalkableStart: new DreamPoeBot.Common.Vector2i(1829, 2182)));
            Assert.False(ForbiddenRitesSuite.Mover.ForbiddenRitesMover.ShouldStepOffUnwalkableOrigin(
                originIsWalkable: true,
                myPosition: new DreamPoeBot.Common.Vector2i(1823, 2182),
                snappedWalkableStart: new DreamPoeBot.Common.Vector2i(1829, 2182)));

            var snappedBad = new DreamPoeBot.Common.Vector2i(1824, 2182);
            var ringGood = new DreamPoeBot.Common.Vector2i(1838, 2182);
            var resolved = ZoneExplorerTask.ResolvePathOrigin(
                new DreamPoeBot.Common.Vector2i(1823, 2182),
                originIsWalkable: false,
                snappedWalkable: snappedBad,
                ringCandidates: new[] { new DreamPoeBot.Common.Vector2i(1822, 2180), ringGood },
                hasConnectedPath: pt => pt == ringGood);
            Assert.Equal(ringGood, resolved);

            // 4. Global stuck watchdog must NOT cool down a distant MapBossArena when preempted by Loot/Ritual
            Assert.False(ZoneExplorerTask.ShouldCooldownActiveForwardLandmarkOnGlobalWatchdog(
                hasActiveForwardLandmark: true,
                isQuestOrBossBonus: true,
                distToLandmark: 1450f,
                forwardTickGapIsRunning: true,
                forwardTickGapMs: 12000L));
            Assert.True(ZoneExplorerTask.ShouldCooldownActiveForwardLandmarkOnGlobalWatchdog(
                hasActiveForwardLandmark: true,
                isQuestOrBossBonus: true,
                distToLandmark: 120f,
                forwardTickGapIsRunning: true,
                forwardTickGapMs: 500L));

            // 5. EndgameMapTask holds frontier-exhausted early exit while IsMapCompleted == false and unvisited Boss Arena exists
            Assert.True(EndgameMapTask.ShouldRetryBossLandmarkCooldown(retriedAreaHash: 0u, currentAreaHash: 0x12345678u));
            Assert.False(EndgameMapTask.ShouldRetryBossLandmarkCooldown(retriedAreaHash: 0x12345678u, currentAreaHash: 0x12345678u));
            Assert.False(EndgameMapTask.ShouldRetryBossLandmarkCooldown(retriedAreaHash: 0u, currentAreaHash: 0u));
            Assert.False(EndgameMapTask.ShouldExitMapAfterFrontierExhaustion(
                nativeIsMapCompleted: false,
                hasUnvisitedBossArenaLandmark: true,
                frontierHoldElapsedMs: 30000L,
                frontierHoldCapMs: 90000L));
            Assert.True(EndgameMapTask.ShouldExitMapAfterFrontierExhaustion(
                nativeIsMapCompleted: false,
                hasUnvisitedBossArenaLandmark: true,
                frontierHoldElapsedMs: 90000L,
                frontierHoldCapMs: 90000L));
            Assert.True(EndgameMapTask.ShouldExitMapAfterFrontierExhaustion(
                nativeIsMapCompleted: true,
                hasUnvisitedBossArenaLandmark: false,
                frontierHoldElapsedMs: 0L,
                frontierHoldCapMs: 25000L));
        }

        [Fact]
        public void OnDeathExplosionDaemons_TriggerHazardEvasionWhileRemainingIgnoredForCombatTargeting()
        {
            // Positive volatile & OnDeath*Explosion monster-mod daemons
            Assert.True(FlaskAndDefenseTask.IsVolatileOrOnDeathExplosionMetadata(
                "Daemon", "Metadata/Monsters/MonsterMods/OnDeathFireExplosion"));
            Assert.True(FlaskAndDefenseTask.IsVolatileOrOnDeathExplosionMetadata(
                "Daemon", "Metadata/Monsters/MonsterMods/OnDeathColdExplosion"));
            Assert.True(FlaskAndDefenseTask.IsVolatileOrOnDeathExplosionMetadata(
                "Volatile Core", "Metadata/Monsters/MonsterMods/VolatileCore"));
            Assert.True(FlaskAndDefenseTask.IsVolatileOrOnDeathExplosionMetadata(
                "", "Metadata/Effects/Spells/flameblood_volatile/ao"));

            // Negative non-explosion daemons (DoodadDaemon / InvisibleFire / RitualDaemon)
            Assert.False(FlaskAndDefenseTask.IsVolatileOrOnDeathExplosionMetadata(
                "Daemon", "Metadata/Terrain/Leagues/Affliction/DoodadDaemons/DoodadDaemon"));
            Assert.False(FlaskAndDefenseTask.IsVolatileOrOnDeathExplosionMetadata(
                "Daemon", "Metadata/Monsters/InvisibleFire/InvisibleFireDaemon"));
            Assert.False(FlaskAndDefenseTask.IsVolatileOrOnDeathExplosionMetadata(
                "Daemon", "Metadata/Terrain/Leagues/Ritual/RitualDaemon"));

            // Ensure combat targeting STILL ignores OnDeathFireExplosion daemons
            Assert.True(ForbiddenRitesSuite.Routine.ForbiddenRitesRoutine.IsIgnoredDaemonNameOrMetadata(
                "Daemon", "Metadata/Monsters/MonsterMods/OnDeathFireExplosion"));
        }

        [Fact]
        public void AbyssAnchorTimeoutPerimeterSweepAndAbyssalDepthsFollow_WorkEndToEnd()
        {
            // 1. AbyssPitActive / AbyssChestActive timeouts: 16s idle vs 45s active cap
            Assert.Equal(16000L, LootAndInteractTask.GetAbyssAnchorReleaseTimeoutMs(activeContent: false));
            Assert.Equal(45000L, LootAndInteractTask.GetAbyssAnchorReleaseTimeoutMs(activeContent: true));

            // 2. Perimeter sweep runs only when anchored, idle (!activeContent), and 4s <= idleElapsedMs < 16s
            Assert.False(LootAndInteractTask.ShouldRunAbyssPerimeterSweep(false, false, 6000L));
            Assert.False(LootAndInteractTask.ShouldRunAbyssPerimeterSweep(true, true, 6000L));
            Assert.False(LootAndInteractTask.ShouldRunAbyssPerimeterSweep(true, false, 3500L));
            Assert.True(LootAndInteractTask.ShouldRunAbyssPerimeterSweep(true, false, 4000L));
            Assert.True(LootAndInteractTask.ShouldRunAbyssPerimeterSweep(true, false, 15999L));
            Assert.False(LootAndInteractTask.ShouldRunAbyssPerimeterSweep(true, false, 16000L));

            var pitPos = new DreamPoeBot.Common.Vector2i(1000, 2000);
            var seenSweepPts = new System.Collections.Generic.HashSet<DreamPoeBot.Common.Vector2i>();
            for (int step = 0; step < 8; step++)
            {
                var wp = LootAndInteractTask.ComputeAbyssPerimeterSweepTarget(pitPos, step, 65f);
                float d = pitPos.Distance(wp);
                Assert.InRange(d, 35f, 92f);
                seenSweepPts.Add(wp);
            }
            Assert.Equal(8, seenSweepPts.Count);

            // 3. PartyFollowTask cleanly recognizes Abyssal Depths / Abyss_Depths sub-zone entrances & ignores AbyssPitActive/AbyssChestActive
            Assert.True(PartyFollowTask.IsMatchingSubZoneEntranceCandidate(
                "Abyssal Depths", "Metadata/MiscellaneousObjects/Abyss/AbyssSubAreaTransition"));
            Assert.True(PartyFollowTask.IsMatchingSubZoneEntranceCandidate(
                "Abyss_Depths", "Metadata/MiscellaneousObjects/Abyss/Abyss_Depths"));
            Assert.False(PartyFollowTask.IsMatchingSubZoneEntranceCandidate("AbyssPitActive", string.Empty));
            Assert.False(PartyFollowTask.IsMatchingSubZoneEntranceCandidate("AbyssChestActive", string.Empty));

            Assert.True(PartyFollowTask.TryScoreCombatZoneLeaderExitCandidate(
                PartyFollowTask.CombatZoneExitKind.AreaTransition,
                inHideoutOrTown: false,
                isValid: true,
                isTargetable: true,
                isExcludedEntityType: false,
                isRecentlyUsed: false,
                name: "Abyssal Depths",
                metadata: "Metadata/MiscellaneousObjects/Abyss/AbyssSubAreaTransition",
                hasLastKnownLeaderPos: false,
                leaderSeenAgoSeconds: double.MaxValue,
                distToLastLeaderPos: float.MaxValue,
                distToSelf: 950f,
                failedFastGoAttemptsInArea: 0,
                out float abyssScore));
            Assert.True(abyssScore < 500f);

            var abyssIcons = new[]
            {
                new PartyFollowTask.SubZoneMinimapIconInfo { Name = "AbyssPitActive", Position = new DreamPoeBot.Common.Vector2i(1200, 1200) },
                new PartyFollowTask.SubZoneMinimapIconInfo { Name = "Entrance", Position = new DreamPoeBot.Common.Vector2i(1210, 1215) },
                new PartyFollowTask.SubZoneMinimapIconInfo { Name = "Checkpoint", Position = new DreamPoeBot.Common.Vector2i(1000, 1000) }
            };
            Assert.True(PartyFollowTask.TrySelectSubZoneEntranceIconPosition(
                abyssIcons,
                selfPos: new DreamPoeBot.Common.Vector2i(500, 500),
                lastUsedTransitionPos: DreamPoeBot.Common.Vector2i.Zero,
                secondsSinceLastTransitionUse: 999.0,
                out var selectedAbyssEntrance));
            Assert.Equal(new DreamPoeBot.Common.Vector2i(1210, 1215), selectedAbyssEntrance);
        }

        [Fact]
        public void TempleForwardExitGuard_PartyBounceGuards_BreachP0_EssenceP0_AndTemple9x9Grid_AllHold()
        {
            // 0a. Section 1 forward campaign transition MUST be disabled in Incursion areas & Endgame Maps
            Assert.False(ZoneExplorerTask.ShouldAllowForwardCampaignTransition(isEndgameMap: false, isInIncursionArea: true));
            Assert.False(ZoneExplorerTask.ShouldAllowForwardCampaignTransition(isEndgameMap: true, isInIncursionArea: false));
            Assert.True(ZoneExplorerTask.ShouldAllowForwardCampaignTransition(isEndgameMap: false, isInIncursionArea: false));

            // 0b. PartyFollowTask bounce guards: never treat one-way sub-zone chain (Map->VaalRuins->Temple->VaalRuins) or failed Hideout InteractWith as bounces
            Assert.False(PartyFollowTask.ShouldSuppressCombatZoneExitForBounce(
                currentAreaHash: 0x8C54FD0Bu, prevAreaHash: 0x11112222u, bounceCount: 2,
                elapsedSinceLastExitSec: 7.0, isSubZoneExit: true));
            Assert.True(PartyFollowTask.ShouldSuppressCombatZoneExitForBounce(
                currentAreaHash: 0x11112222u, prevAreaHash: 0x11112222u, bounceCount: 1,
                elapsedSinceLastExitSec: 7.0, isSubZoneExit: false));
            Assert.False(PartyFollowTask.ShouldRecordHideoutMapBounce(enteredTargetMap: false, returnedToHideoutWithoutLeader: true));
            Assert.True(PartyFollowTask.ShouldRecordHideoutMapBounce(enteredTargetMap: true, returnedToHideoutWithoutLeader: true));

            // 1. Breach / Breach Hives P0 helpers
            Assert.True(LootAndInteractTask.IsBreachOrHiveInteractableMetadata(
                "Stabiliser", "Metadata/Terrain/Leagues/Brequel/Objects/BrequelStabiliser"));
            Assert.True(LootAndInteractTask.IsBreachOrHiveInteractableMetadata(
                "Breach Hand", "Metadata/Terrain/Leagues/Breach/BreachSkillObject"));
            // BreachSkillObject & BrequelBlocker must be excluded from IsBrequelInitiatorMetadata (handled separately via BreachSkillObject.Activate())
            Assert.True(LootAndInteractTask.IsBrequelInitiatorMetadata("Metadata/Terrain/Leagues/Brequel/Objects/BrequelInitiator"));
            Assert.True(LootAndInteractTask.IsBrequelInitiatorMetadata("Metadata/Terrain/Leagues/Brequel/Objects/BrequelStabiliser"));
            Assert.False(LootAndInteractTask.IsBrequelInitiatorMetadata("Metadata/Terrain/Leagues/Breach/BreachSkillObject"));
            Assert.False(LootAndInteractTask.IsBrequelInitiatorMetadata("Metadata/Terrain/Leagues/Brequel/Objects/BrequelBlocker"));
            Assert.True(LootAndInteractTask.IsBrequelStageStatesInteracted(new[] { ("encounter_state", 1) }));
            Assert.True(LootAndInteractTask.IsBrequelStageStatesInteracted(new[] { ("activated", 1) }));
            Assert.True(LootAndInteractTask.IsBrequelStageStatesInteracted(new[] { ("interacted", 1) }));
            Assert.False(LootAndInteractTask.IsBrequelStageStatesInteracted(new[] { ("encounter_state", 0), ("activated", 0) }));
            Assert.True(LootAndInteractTask.IsBreachLootPriorityItem("Hiveblood", string.Empty));
            Assert.True(LootAndInteractTask.IsBreachLootPriorityItem("Lavish Wombgift", string.Empty));
            Assert.True(LootAndInteractTask.IsBreachLootPriorityItem("Breach Splinter", string.Empty));
            Assert.Equal(45000L, LootAndInteractTask.GetBreachAnchorReleaseTimeoutMs(hasActiveBreachContent: true, timerOrBarOpen: false));
            Assert.Equal(45000L, LootAndInteractTask.GetBreachAnchorReleaseTimeoutMs(hasActiveBreachContent: false, timerOrBarOpen: true));
            Assert.Equal(16000L, LootAndInteractTask.GetBreachAnchorReleaseTimeoutMs(hasActiveBreachContent: false, timerOrBarOpen: false));

            // 2. Essence Monolith P0 tier keep vs gated Vaal
            Assert.False(LootAndInteractTask.ShouldVaalEssenceMonolith(
                new[] { "Wailing Essence of Greed" }, autoVaalLowTierEnabled: false, vaalOrbCount: 10));
            Assert.False(LootAndInteractTask.ShouldVaalEssenceMonolith(
                new[] { "Deafening Essence of Wrath", "Whispering Essence of Greed" }, autoVaalLowTierEnabled: true, vaalOrbCount: 10));
            Assert.False(LootAndInteractTask.ShouldVaalEssenceMonolith(
                new[] { "Essence of Horror" }, autoVaalLowTierEnabled: true, vaalOrbCount: 10));
            Assert.True(LootAndInteractTask.ShouldVaalEssenceMonolith(
                new[] { "Wailing Essence of Greed", "Muttering Essence of Anger" }, autoVaalLowTierEnabled: true, vaalOrbCount: 10));

            // 3. Atziri's Temple 9x9 grid inspection & bounded room hold
            int placed = VaalTempleTask.CountPlacedNonEmptyTempleRooms(new[]
            {
                ("Foyer", "Entrance"),
                ("", "Empty"),
                ("Vault", "Vault Tier 2"),
                ("Armoury", "Armoury Tier 1")
            });
            Assert.Equal(3, placed);
            Assert.True(VaalTempleTask.ShouldInspectTempleMapOverlayOnZeroFrontier(
                isInIncursionTemple: true, currentAreaHash: 0xABCDEF01u, inspectedAreaHash: 0u,
                isOpenMapButtonAvailable: true, cachedPlacedRooms: 0));
            Assert.False(VaalTempleTask.ShouldInspectTempleMapOverlayOnZeroFrontier(
                isInIncursionTemple: true, currentAreaHash: 0xABCDEF01u, inspectedAreaHash: 0xABCDEF01u,
                isOpenMapButtonAvailable: true, cachedPlacedRooms: 3));
            Assert.True(VaalTempleTask.ShouldHoldTempleForRemainingPlacedRooms(26, 10, 4000L));
            Assert.False(VaalTempleTask.ShouldHoldTempleForRemainingPlacedRooms(26, 10, 15000L));
        }

        [Fact]
        public void CreekCombatAggressionAndLatencyTune_WorksCorrectly()
        {
            // 1. Healthy vitals (98% HP / 94% ES) suppresses Adaptive Escape at 12f unless <=5f or swarmed (>=5 @ <=7f)
            Assert.False(ForbiddenRitesSuite.Routine.ForbiddenRitesRoutine.ShouldEscapeNormalPack(
                hpPct: 98f, esPct: 94f, isHybridOrCi: true, esDefensiveTrigger: false, effectiveHpPct: 96f,
                closestDist: 12f, closestRarity: DreamPoeBot.Loki.Game.GameData.Rarity.Rare, closeHostileCount: 2,
                kiteDistThreshold: 18f, forceAdaptiveEscape: false, adaptiveRange: 10f, allowNonEmergencyEscape: true));
            Assert.True(ForbiddenRitesSuite.Routine.ForbiddenRitesRoutine.ShouldEscapeNormalPack(
                hpPct: 98f, esPct: 94f, isHybridOrCi: true, esDefensiveTrigger: false, effectiveHpPct: 96f,
                closestDist: 6.5f, closestRarity: DreamPoeBot.Loki.Game.GameData.Rarity.Normal, closeHostileCount: 5,
                kiteDistThreshold: 18f, forceAdaptiveEscape: false, adaptiveRange: 10f, allowNonEmergencyEscape: false));
            Assert.True(ForbiddenRitesSuite.Routine.ForbiddenRitesRoutine.ShouldEscapeNormalPack(
                hpPct: 98f, esPct: 84f, isHybridOrCi: true, esDefensiveTrigger: false, effectiveHpPct: 85f,
                closestDist: 12f, closestRarity: DreamPoeBot.Loki.Game.GameData.Rarity.Rare, closeHostileCount: 1,
                kiteDistThreshold: 18f, forceAdaptiveEscape: false, adaptiveRange: 10f, allowNonEmergencyEscape: false));

            // 2. ReverseBodyguard does NOT interrupt casts when ally <=65f and hostiles are <=45f
            Assert.False(CombatTask.ShouldInterruptCombatForReverseBodyguard(allyDist: 50f, nearestHostileDist: 22f));
            Assert.True(CombatTask.ShouldInterruptCombatForReverseBodyguard(allyDist: 70f, nearestHostileDist: 22f));
            Assert.True(CombatTask.ShouldInterruptCombatForReverseBodyguard(allyDist: 50f, nearestHostileDist: 52f));

            // 3. Tightened WS2 post-cast delay caps at 95ms
            Assert.Equal(95, ForbiddenRitesSuite.Routine.ForbiddenRitesRoutine.ComputeWeaponSet2PostCastDelayMs(450, 95f));
            Assert.Equal(0, ForbiddenRitesSuite.Routine.ForbiddenRitesRoutine.ComputeWeaponSet2PostCastDelayMs(450, 60f));
        }
    }
}
