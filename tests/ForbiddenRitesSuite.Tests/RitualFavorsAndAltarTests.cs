using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DreamPoeBot.Common;
using DreamPoeBot.Loki.Game.GameData;
using ForbiddenRitesSuite.Bot;
using Xunit;

namespace ForbiddenRitesSuite.Tests
{
    public class RitualFavorsAndAltarTests
    {
        [Fact]
        public void DeduplicateRitualAltars_ExcludesRuneObjectWithinFiveUnitsOfPreferredAltar()
        {
            var candidates = new List<(int Id, string Metadata, string Name, Vector2i Position)>
            {
                (1, "Metadata/MiscellaneousObjects/Ritual/RitualRuneInteractable", "Ritual Altar", new Vector2i(100, 100)),
                (2, "Metadata/MiscellaneousObjects/Ritual/RitualRuneObject", "Ritual Altar", new Vector2i(103, 102)), // dist ~3.6 <= 5
                (3, "Metadata/Terrain/Leagues/Ritual/CanopyRitualAltar", "Ritual Altar", new Vector2i(300, 300)),
                (4, "Metadata/MiscellaneousObjects/Ritual/RitualRuneObject", "Ritual Altar", new Vector2i(305, 300)), // dist == 5 <= 5
                (5, "Metadata/MiscellaneousObjects/Ritual/RitualRuneObject", "Ritual Altar", new Vector2i(500, 500)), // standalone > 5 away
            };

            var deduped = LootAndInteractTask.DeduplicateRitualAltars(candidates, 5f);

            Assert.Equal(new[] { 1, 3, 5 }, deduped.Select(d => d.Id).ToArray());
        }

        [Fact]
        public void DeduplicateRitualAltars_HandlesEmptyAndNull()
        {
            Assert.Empty(LootAndInteractTask.DeduplicateRitualAltars(null));
            Assert.Empty(LootAndInteractTask.DeduplicateRitualAltars(Array.Empty<(int, string, string, Vector2i)>()));
        }

        [Fact]
        public void DeduplicateRitualAltars_SuppressesRuneObjectNearCachedPreferredPositionAndDedupesIds()
        {
            var candidates = new List<(int Id, string Metadata, string Name, Vector2i Position)>
            {
                (20, "Metadata/MiscellaneousObjects/Ritual/RitualRuneObject", "Ritual Altar", new Vector2i(102, 101)), // near cached preferred (100,100)
                (21, "Metadata/MiscellaneousObjects/Ritual/RitualRuneObject", "Ritual Altar", new Vector2i(300, 300)), // standalone
                (21, "Metadata/MiscellaneousObjects/Ritual/RitualRuneObject", "Ritual Altar", new Vector2i(300, 300)), // duplicate ID
            };

            var deduped = LootAndInteractTask.DeduplicateRitualAltars(
                candidates,
                5f,
                existingPreferredPositions: new[] { new Vector2i(100, 100) });

            Assert.Equal(new[] { 21 }, deduped.Select(d => d.Id).ToArray());
        }

        [Theory]
        [InlineData("Omen of Chance")]
        [InlineData("Omen of Homogenising Exaltation")]
        [InlineData("Head of the King")]
        [InlineData("Call of the Shadows")]
        [InlineData("Idol of the Sycophant")]
        [InlineData("Idol of the Martyr")]
        [InlineData("Idol of the Pharisee")]
        public void ScoreRitualFavorItemCore_NewPoE2_1_0_JackpotsScore1000(string itemName)
        {
            double scoreAffordable = Poe2LootTriageEngine.ScoreRitualFavorItemCore(
                itemName, "Currency", string.Empty, Rarity.Currency,
                tributeCost: 2000, availableTribute: 3000,
                out bool buyNow, out bool deferNow);
            Assert.Equal(1000.0, scoreAffordable);
            Assert.True(buyNow);
            Assert.False(deferNow);

            double scoreUnaffordable = Poe2LootTriageEngine.ScoreRitualFavorItemCore(
                itemName, "Currency", string.Empty, Rarity.Currency,
                tributeCost: 5000, availableTribute: 1000,
                out bool buyLater, out bool deferLater);
            Assert.Equal(1000.0, scoreUnaffordable);
            Assert.False(buyLater);
            Assert.True(deferLater);
        }

        [Fact]
        public void ScoreRitualFavorItemCore_MatchesOmenClassDirectly()
        {
            double score = Poe2LootTriageEngine.ScoreRitualFavorItemCore(
                "Mysterious Ritual Charm", "Omen", string.Empty, Rarity.Currency,
                tributeCost: 800, availableTribute: 1200,
                out bool shouldBuy, out bool shouldDefer);
            Assert.Equal(650.0, score);
            Assert.True(shouldBuy);
            Assert.False(shouldDefer);
        }

        [Fact]
        public void ScoreRitualFavorItemCore_JunkUniqueStaysBelowBuyThreshold()
        {
            double score = Poe2LootTriageEngine.ScoreRitualFavorItemCore(
                "Bramblejack Plate Vest", "Body Armour", string.Empty, Rarity.Unique,
                tributeCost: 350, availableTribute: 2500,
                out bool shouldBuy, out bool shouldDefer,
                uniqueScoreOverride: () => 320.0);
            Assert.Equal(320.0, score);
            Assert.False(shouldBuy);
            Assert.False(shouldDefer);
        }

        [Theory]
        [InlineData(320.0, Rarity.Unique, false)]
        [InlineData(450.0, Rarity.Unique, false)]
        [InlineData(420.0, Rarity.Currency, true)]
        [InlineData(480.0, Rarity.Normal, true)]
        [InlineData(419.0, Rarity.Currency, false)]
        [InlineData(500.0, Rarity.Currency, false)]
        public void ShouldSweepRitualFavorInPass2_SkipsJunkUniquesAndPreservesTributeForKing(
            double score, Rarity rarity, bool expected)
        {
            Assert.Equal(expected, LootAndInteractTask.ShouldSweepRitualFavorInPass2(score, rarity));
        }

        [Theory]
        [InlineData(1500, 0, 5, false, true)]
        [InlineData(2000, 4, 5, false, true)]
        [InlineData(2000, 5, 5, false, false)]
        [InlineData(1499, 0, 5, false, false)]
        [InlineData(3000, 0, 5, true, false)]
        public void ShouldRerollRitualFavors_EnforcesBudgetCapAndNoUnresolvedHighValue(
            int tribute, int rerollsUsed, int maxRerolls, bool hasUnresolved, bool expected)
        {
            Assert.Equal(expected, LootAndInteractTask.ShouldRerollRitualFavors(tribute, rerollsUsed, maxRerolls, hasUnresolved));
        }

        [Fact]
        public void ShouldLatchRitualFavorsInspected_OnlyAfterShopRunsOrAllAltarsExhausted()
        {
            Assert.False(LootAndInteractTask.ShouldLatchRitualFavorsInspected(shopRan: false, remainingCandidateAltars: 2));
            Assert.False(LootAndInteractTask.ShouldLatchRitualFavorsInspected(shopRan: false, remainingCandidateAltars: 1));
            Assert.True(LootAndInteractTask.ShouldLatchRitualFavorsInspected(shopRan: false, remainingCandidateAltars: 0));
            Assert.True(LootAndInteractTask.ShouldLatchRitualFavorsInspected(shopRan: true, remainingCandidateAltars: 3));
        }

        [Fact]
        public void TaskLootAndInteract_ImplementsWalkToAltarFallbackAndKingOfferContracts()
        {
            string root = SuiteTestHelpers.ResolveRepoRoot();
            string src = File.ReadAllText(Path.Combine(root, "ForbiddenRitesSuite", "ForbiddenRitesBot", "Task.LootAndInteract.cs"));

            // Altar position cache cleared in SyncAreaHash and Start()
            Assert.Contains("_knownRitualAltarPosById", src);
            Assert.Contains("_knownPreferredRitualAltarIds", src);
            Assert.Contains("_knownRitualAltarPosById.Clear();", src);
            Assert.Contains("_knownPreferredRitualAltarIds.Clear();", src);
            Assert.Contains("public void Start()", src);
            int startIdx = src.IndexOf("public void Start()", StringComparison.Ordinal);
            string startBlock = src.Substring(startIdx, Math.Min(900, src.Length - startIdx));
            Assert.Contains("_knownRitualAltarPosById.Clear();", startBlock);
            Assert.Contains("_knownPreferredRitualAltarIds.Clear();", startBlock);
            Assert.Contains("_failedRitualShopAltarIds.Clear();", startBlock);
            Assert.Contains("_ritualShopAltarClickAttempts.Clear();", startBlock);
            Assert.Contains("_triedRitualHotkeyThisArea = false;", startBlock);

            // Walk-to-altar fallback has no <= 45f cap and uses TryMoveTowardInteractableAsync + ritual_rewards_window_combo
            Assert.Contains("ritual_rewards_window_combo", src);
            Assert.Contains("\"RitualFavorsAltar\"", src);
            Assert.DoesNotContain("Exhausted 3 attempts opening RitualFavorsUi", src);

            // Deferral safety, bounded reroll loop, and OfferTributeToTheKing
            Assert.Contains("TributeRemainingAndTotalDeferCost", src);
            Assert.Contains("OfferTributeToTheKing()", src);
            Assert.Contains("const int maxRerolls = 5;", src);
            Assert.Contains("GetItemTributeCostResult.NoTooltip", src);
            Assert.Contains("ShouldSweepRitualFavorInPass2", src);

            // ZoneExplorer deduplicates Ritual altars when seeding waypoints
            string explorerSrc = File.ReadAllText(Path.Combine(root, "ForbiddenRitesSuite", "ForbiddenRitesBot", "Task.ZoneExplorer.GridAndFrontier.cs"));
            Assert.Contains("DeduplicateRitualAltars", explorerSrc);
        }

        [Fact]
        public void RitualWalkLogThrottle_AndExitHoldTimeout_PreventSpamAndPrematureTimeout()
        {
            // First log (timer not running), target ID change, or >=5000ms elapsed must log; intra-window same-target ticks must throttle
            Assert.True(LootAndInteractTask.ShouldLogRitualWalkThrottle(targetAltarId: 101, lastLoggedTargetAltarId: 0, elapsedMs: 0, timerRunning: false));
            Assert.False(LootAndInteractTask.ShouldLogRitualWalkThrottle(targetAltarId: 101, lastLoggedTargetAltarId: 101, elapsedMs: 1200, timerRunning: true));
            Assert.False(LootAndInteractTask.ShouldLogRitualWalkThrottle(targetAltarId: 101, lastLoggedTargetAltarId: 101, elapsedMs: 4999, timerRunning: true));
            Assert.True(LootAndInteractTask.ShouldLogRitualWalkThrottle(targetAltarId: 101, lastLoggedTargetAltarId: 101, elapsedMs: 5000, timerRunning: true));
            Assert.True(LootAndInteractTask.ShouldLogRitualWalkThrottle(targetAltarId: 202, lastLoggedTargetAltarId: 101, elapsedMs: 300, timerRunning: true));

            // UninspectedRitualFavors gets 25s exit hold timeout for cross-map altar walk; Beacon/Doryani get 15s; generic holds get 10s
            Assert.Equal(25000, EndgameMapTask.GetExitHoldTimeoutMs("UninspectedRitualFavors"));
            Assert.Equal(15000, EndgameMapTask.GetExitHoldTimeoutMs("UnactivatedTowerBeacon"));
            Assert.Equal(15000, EndgameMapTask.GetExitHoldTimeoutMs("QuestDoryaniDialog"));
            Assert.Equal(10000, EndgameMapTask.GetExitHoldTimeoutMs("NearbyVisibleLoot"));

            string root = SuiteTestHelpers.ResolveRepoRoot();
            string lootSrc = File.ReadAllText(Path.Combine(root, "ForbiddenRitesSuite", "ForbiddenRitesBot", "Task.LootAndInteract.cs"));
            Assert.Contains("ShouldLogRitualWalkThrottle(", lootSrc);
            string mapSrc = File.ReadAllText(Path.Combine(root, "ForbiddenRitesSuite", "ForbiddenRitesBot", "EndgameMapTask.cs"));
            Assert.Contains("GetExitHoldTimeoutMs(exitHoldReason)", mapSrc);
            Assert.Contains("timed out after {1}s", mapSrc);
        }
    }
}
