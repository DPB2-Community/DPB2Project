using System;
using System.IO;
using System.Linq;
using ForbiddenRitesSuite.Bot;
using Xunit;

namespace ForbiddenRitesSuite.Tests
{
    public class TradeModeHeartbeatAndAngeOverflowTests
    {
        [Fact]
        public void ComputeEffectiveMinutesUnsold_NewPendingListing_AlwaysReturnsZero_EvenWithStaleTimestamp()
        {
            var now = new DateTime(2026, 12, 28, 13, 10, 24, DateTimeKind.Utc);
            var stale = now.AddMinutes(-416); // Exact Cataclysm Dew collision age from live log

            double mins = Poe2MarketAndMerchantEngine.ComputeEffectiveMinutesUnsoldForListing(
                isNewPendingListing: true,
                enableDecayLadder: true,
                firstListedUtc: stale,
                nowUtc: now);

            Assert.Equal(0.0, mins);
        }

        [Fact]
        public void ComputeEffectiveMinutesUnsold_AlreadyListed_ComputesElapsedMinutes()
        {
            var now = new DateTime(2026, 12, 28, 13, 10, 24, DateTimeKind.Utc);
            var listed = now.AddMinutes(-416);

            double mins = Poe2MarketAndMerchantEngine.ComputeEffectiveMinutesUnsoldForListing(
                isNewPendingListing: false,
                enableDecayLadder: true,
                firstListedUtc: listed,
                nowUtc: now);

            Assert.Equal(416.0, mins, precision: 3);
        }

        [Fact]
        public void ComputeEffectiveMinutesUnsold_DecayDisabledOrFutureTimestamp_ReturnsZero()
        {
            var now = new DateTime(2026, 12, 28, 13, 10, 24, DateTimeKind.Utc);
            Assert.Equal(0.0, Poe2MarketAndMerchantEngine.ComputeEffectiveMinutesUnsoldForListing(false, false, now.AddHours(-5), now));
            Assert.Equal(0.0, Poe2MarketAndMerchantEngine.ComputeEffectiveMinutesUnsoldForListing(false, true, null, now));
            Assert.Equal(0.0, Poe2MarketAndMerchantEngine.ComputeEffectiveMinutesUnsoldForListing(false, true, now.AddMinutes(10), now));
        }

        [Fact]
        public void CataclysmDewRegression_ProfitStopAt10Ex_FreshListingStays10Ex_Stale416mDroppedTo1Ex()
        {
            var fresh = Poe2MarketAndMerchantEngine.ApplyDecayLadderAndJackpotHold(
                initialTargetEx: 10.0,
                exaltsPerDivine: 375.0,
                chaosToExalt: 16.5,
                minutesUnsold: 0.0,
                isFlipItem: true,
                flipBoughtPriceEx: 0.0,
                flipMinProfitEx: 7.0,
                enableDecayLadder: true,
                repriceIntervalMinutes: 60,
                listMidTierInChaos: false,
                listInChaosThreshold: 2);

            Assert.True(fresh.ShouldList);
            Assert.Equal(10, fresh.Quantity);
            Assert.Equal(0, fresh.DecayStage);

            // Confirms the exact root cause observed in live log (416m stale Sapphire timestamp -> Stage 3 -> 0.10x = 1 Ex)
            var stale = Poe2MarketAndMerchantEngine.ApplyDecayLadderAndJackpotHold(
                initialTargetEx: 10.0,
                exaltsPerDivine: 375.0,
                chaosToExalt: 16.5,
                minutesUnsold: 416.0,
                isFlipItem: true,
                flipBoughtPriceEx: 0.0,
                flipMinProfitEx: 7.0,
                enableDecayLadder: true,
                repriceIntervalMinutes: 60,
                listMidTierInChaos: false,
                listInChaosThreshold: 2);

            Assert.Equal(3, stale.DecayStage);
            Assert.Equal(1, stale.Quantity);
        }

        [Fact]
        public void GetAngeTabScanOrder_PreferredFirstThenSpillsOverTabs1To7_CappedAndDeduplicated()
        {
            var order = Poe2MarketAndMerchantEngine.GetAngeTabScanOrder(tabCount: 10, preferredTabIndex: 2, maxTabs: 7);
            Assert.Equal(new[] { 2, 0, 1, 3, 4, 5, 6 }, order);

            var small = Poe2MarketAndMerchantEngine.GetAngeTabScanOrder(tabCount: 3, preferredTabIndex: 0, maxTabs: 7);
            Assert.Equal(new[] { 0, 1, 2 }, small);

            var outOfRange = Poe2MarketAndMerchantEngine.GetAngeTabScanOrder(tabCount: 4, preferredTabIndex: 9, maxTabs: 7);
            Assert.Equal(new[] { 0, 1, 2, 3 }, outOfRange);

            var empty = Poe2MarketAndMerchantEngine.GetAngeTabScanOrder(tabCount: 0, preferredTabIndex: 0, maxTabs: 7);
            Assert.Empty(empty);
        }

        [Fact]
        public void MissingMaterialCooldown_SkipsFor15MinutesThenExpiresAndClears()
        {
            Poe2AutoCraftingEngine.ResetMissingMaterialCooldownsForTests();
            var t0 = new DateTime(2026, 12, 28, 13, 10, 0, DateTimeKind.Utc);
            const string essence = "Greater Essence of Ruin";

            Assert.False(Poe2AutoCraftingEngine.IsMaterialOnMissingCooldown(essence, t0));
            Poe2AutoCraftingEngine.MarkMaterialMissing(essence, t0);

            Assert.True(Poe2AutoCraftingEngine.IsMaterialOnMissingCooldown(essence, t0.AddMinutes(1)));
            Assert.True(Poe2AutoCraftingEngine.IsMaterialOnMissingCooldown(essence, t0.AddMinutes(14.9)));
            Assert.False(Poe2AutoCraftingEngine.IsMaterialOnMissingCooldown(essence, t0.AddMinutes(15.0)));

            // Re-mark and verify explicit clear (e.g., when picked up or bought)
            Poe2AutoCraftingEngine.MarkMaterialMissing(essence, t0);
            Poe2AutoCraftingEngine.ClearMaterialMissingCooldown(essence);
            Assert.False(Poe2AutoCraftingEngine.IsMaterialOnMissingCooldown(essence, t0.AddMinutes(1)));
        }

        [Theory]
        [InlineData("Exalted Orb", true)]
        [InlineData("Orb of Alchemy", true)]
        [InlineData("Regal Orb", true)]
        [InlineData("Orb of Augmentation", true)]
        [InlineData("Orb of Transmutation", true)]
        [InlineData("Divine Orb", false)]
        [InlineData("Perfect Exalted Orb", false)]
        [InlineData("Greater Essence of Ruin", false)]
        [InlineData("Omen of Whittling", false)]
        public void IsWorkingOrbEligibleForRestock_EnforcesNormalOrGreaterWorkingOrbsOnly(string orb, bool expected)
        {
            Assert.Equal(expected, Poe2MarketAndMerchantEngine.IsWorkingOrbEligibleForRestock(orb));
        }

        [Fact]
        public void CanSpendWithinSafePilotCap_Enforces5DivAnd30kGoldFloor()
        {
            Assert.True(Poe2MarketAndMerchantEngine.CanSpendWithinSafePilotCap(0.0, 0.5, 50_000, 30_000));
            Assert.True(Poe2MarketAndMerchantEngine.CanSpendWithinSafePilotCap(4.5, 0.5, 30_000, 30_000));
            Assert.False(Poe2MarketAndMerchantEngine.CanSpendWithinSafePilotCap(4.6, 0.5, 100_000, 30_000));
            Assert.False(Poe2MarketAndMerchantEngine.CanSpendWithinSafePilotCap(0.0, 0.1, 29_999, 30_000));
            Assert.False(Poe2MarketAndMerchantEngine.CanSpendWithinSafePilotCap(0.0, 0.0, 100_000, 30_000));
        }

        [Fact]
        public void TryBuildWorkingOrbRestockOrder_RespectsGoldFloorAndIneligibleOrbs()
        {
            Poe2MarketAndMerchantEngine.ResetRestockStateForTests();
            var settings = ForbiddenRitesSettings.Instance;
            int prevGold = settings.MinGoldReserveFloor;
            settings.MinGoldReserveFloor = 30_000;
            try
            {
                var now = new DateTime(2026, 12, 28, 13, 15, 0, DateTimeKind.Utc);

                Assert.False(Poe2MarketAndMerchantEngine.TryBuildWorkingOrbRestockOrder(
                    "Divine Orb", settings, 375.0, 100_000, now, out _, out _, out string ineligibleReason));
                Assert.Contains("not an eligible", ineligibleReason, StringComparison.OrdinalIgnoreCase);

                Assert.False(Poe2MarketAndMerchantEngine.TryBuildWorkingOrbRestockOrder(
                    "Exalted Orb", settings, 375.0, 25_000, now, out _, out _, out string goldReason));
                Assert.Contains("Safe Pilot Cap", goldReason, StringComparison.OrdinalIgnoreCase);

                Assert.True(Poe2MarketAndMerchantEngine.TryBuildWorkingOrbRestockOrder(
                    "Orb of Alchemy", settings, 375.0, 80_000, now, out var order, out double costDiv, out _));
                Assert.NotNull(order);
                Assert.Equal("Orb of Alchemy", order.WantCurrency);
                Assert.Equal(20, order.WantQuantity);
                Assert.Equal("Exalted Orb", order.HaveCurrency);
                Assert.True(costDiv > 0.0 && costDiv <= 5.0);
            }
            finally
            {
                settings.MinGoldReserveFloor = prevGold;
            }
        }

        [Fact]
        public void CanReconcileMerchantListings_RequiresAllExpectedTabsVisitedWithZeroFailures()
        {
            Assert.True(Poe2MarketAndMerchantEngine.CanReconcileMerchantListings(expectedTabCount: 7, visitedTabCount: 7, failedTabCount: 0));
            Assert.True(Poe2MarketAndMerchantEngine.CanReconcileMerchantListings(expectedTabCount: 1, visitedTabCount: 1, failedTabCount: 0));
            Assert.False(Poe2MarketAndMerchantEngine.CanReconcileMerchantListings(expectedTabCount: 7, visitedTabCount: 6, failedTabCount: 0));
            Assert.False(Poe2MarketAndMerchantEngine.CanReconcileMerchantListings(expectedTabCount: 7, visitedTabCount: 7, failedTabCount: 1));
            Assert.False(Poe2MarketAndMerchantEngine.CanReconcileMerchantListings(expectedTabCount: 0, visitedTabCount: 0, failedTabCount: 0));
        }

        [Fact]
        public void TryPickNextAngeTab_SkipsHandledAndFailedTabs()
        {
            var scanOrder = new[] { 0, 1, 2, 3 };
            var handled = new System.Collections.Generic.HashSet<int> { 0 };
            var failed = new System.Collections.Generic.HashSet<int> { 1 };

            Assert.True(Poe2MarketAndMerchantEngine.TryPickNextAngeTab(scanOrder, handled, failed, out int next));
            Assert.Equal(2, next);

            handled.Add(2);
            failed.Add(3);
            Assert.False(Poe2MarketAndMerchantEngine.TryPickNextAngeTab(scanOrder, handled, failed, out _));
            Assert.False(Poe2MarketAndMerchantEngine.TryPickNextAngeTab(Array.Empty<int>(), handled, failed, out _));
        }

        [Fact]
        public void ShouldMarkPricingAttemptExhausted_RespectsMaxAttempts()
        {
            Assert.False(Poe2MarketAndMerchantEngine.ShouldMarkPricingAttemptExhausted(0));
            Assert.False(Poe2MarketAndMerchantEngine.ShouldMarkPricingAttemptExhausted(1));
            Assert.True(Poe2MarketAndMerchantEngine.ShouldMarkPricingAttemptExhausted(2));
            Assert.True(Poe2MarketAndMerchantEngine.ShouldMarkPricingAttemptExhausted(3));
        }

        [Fact]
        public void SourceContracts_HeartbeatAngeOverflowAndFreshListingGuardsPresent()
        {
            string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            string marketSrc = File.ReadAllText(Path.Combine(repoRoot, "ForbiddenRitesSuite", "ForbiddenRitesBot", "Poe2MarketAndMerchantEngine.cs"));
            string taskSrc = File.ReadAllText(Path.Combine(repoRoot, "ForbiddenRitesSuite", "ForbiddenRitesBot", "Task.TownVendorAndStash.cs"));

            Assert.Contains("forceFreshListing: true", marketSrc);
            Assert.Contains("MarkFlipRelistListed(listedFlip)", marketSrc);
            Assert.Contains("return $\"{fp}|N:{item.FullName}\";", marketSrc);
            Assert.Contains("_seenMerchantKeysThisVisit", marketSrc);
            Assert.Contains("MaxAngeTabsToScan = 7", marketSrc);
            Assert.Contains("CanReconcileMerchantListings(", marketSrc);
            Assert.Contains("TryPickNextAngeTab(", marketSrc);
            Assert.Contains("_deferredPricingLocalIdsThisVisit", marketSrc);
            Assert.Contains("deferring retry to next Ange visit instead of marking stage complete", marketSrc);

            Assert.Contains("TradeHeartbeatFaustusInterval = TimeSpan.FromMinutes(2)", taskSrc);
            Assert.Contains("TradeHeartbeatCraftInterval = TimeSpan.FromMinutes(5)", taskSrc);
            Assert.Contains("TradeHeartbeatAngeInterval = TimeSpan.FromMinutes(10)", taskSrc);
            Assert.Contains("TryCollectReadyOrdersHeadlessAsync", taskSrc);
            Assert.Contains("TryQueueNextDepletedWorkingOrbRestock", taskSrc);
            Assert.Contains("_skipAngeForCraftHeartbeat", taskSrc);
            Assert.DoesNotContain("Thread.Sleep(", taskSrc);
            Assert.DoesNotContain("Task.Run(", taskSrc);
        }
    }
}
