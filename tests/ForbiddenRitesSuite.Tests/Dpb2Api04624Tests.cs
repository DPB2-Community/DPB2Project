using DreamPoeBot.Loki.Game;
using ForbiddenRitesSuite.Bot;
using Xunit;

namespace ForbiddenRitesSuite.Tests
{
    public class Dpb2Api04624Tests
    {
        [Fact]
        public void SquireGearSnapshot_ClosedPanel_ReportsClosedSummary()
        {
            var snapshot = SquireGearSnapshotHelper.BuildSnapshot(false, new SquireSlotSnapshot[0]);
            Assert.False(snapshot.IsOpened);
            Assert.False(snapshot.IsComplete);
            Assert.Equal(0, snapshot.AvailableSlotCount);
            Assert.Equal(0, snapshot.EquippedCount);
            Assert.Equal("SquirePanel=Closed", snapshot.FormatSummary());
        }

        [Fact]
        public void SquireGearSnapshot_SixAvailableSlots_ReportsCompleteAndEquippedCount()
        {
            var slots = new[]
            {
                new SquireSlotSnapshot("BodyArmour", true, true, 1, "Plate", "Iron Plate", null),
                new SquireSlotSnapshot("Helmet", true, true),
                new SquireSlotSnapshot("Gloves", true, true, 2, "Mitts", "Leather Mitts", null),
                new SquireSlotSnapshot("Boots", true, true),
                new SquireSlotSnapshot("MainHand", true, true, 3, "Sword", "Bastard Sword", null),
                new SquireSlotSnapshot("OffHand", true, true)
            };

            var snapshot = SquireGearSnapshotHelper.BuildSnapshot(true, slots);
            Assert.True(snapshot.IsComplete);
            Assert.Equal(6, snapshot.AvailableSlotCount);
            Assert.Equal(3, snapshot.EquippedCount);
            Assert.Contains("BodyArmour=Iron Plate", snapshot.FormatSummary());
            Assert.Contains("Helmet=Empty", snapshot.FormatSummary());
        }

        [Theory]
        [InlineData(0, false, false, 0)]
        [InlineData(5, false, false, 5)]
        [InlineData(0, true, false, 11)]
        [InlineData(14, true, false, 14)]
        [InlineData(0, false, true, 6)]
        [InlineData(8, false, true, 8)]
        [InlineData(4, true, true, 11)]
        public void ComputeEffectiveMinWaystoneTierRequired_EnforcesDocumentedFloors(
            int rawTier,
            bool isSelectedForRite,
            bool isInnerDelirium,
            int expected)
        {
            Assert.Equal(
                expected,
                AtlasProgressionService.ComputeEffectiveMinWaystoneTierRequired(
                    rawTier, isSelectedForRite, isInnerDelirium));
        }

        [Theory]
        [InlineData(GetItemTributeCostResult.None, 500, true, 600, true)]
        [InlineData(GetItemTributeCostResult.None, 0, true, 600, false)]
        [InlineData(GetItemTributeCostResult.NoTooltip, 500, true, 600, false)]
        [InlineData(GetItemTributeCostResult.CostTextNotFound, 0, true, 600, false)]
        [InlineData(GetItemTributeCostResult.None, 500, false, 600, false)]
        [InlineData(GetItemTributeCostResult.None, 500, true, 499, false)]
        public void IsRitualTributeCostReadableAndAffordable_NeverTreatsMissingOrZeroAsFree(
            GetItemTributeCostResult result,
            int cost,
            bool canAfford,
            int available,
            bool expected)
        {
            Assert.Equal(
                expected,
                LootAndInteractTask.IsRitualTributeCostReadableAndAffordable(result, cost, canAfford, available));
        }

        [Theory]
        [InlineData(GetItemDeferalCostResult.None, 250, 300, true)]
        [InlineData(GetItemDeferalCostResult.None, 0, 300, false)]
        [InlineData(GetItemDeferalCostResult.NoTooltip, 250, 300, false)]
        [InlineData(GetItemDeferalCostResult.CostTextNotFound, 0, 300, false)]
        [InlineData(GetItemDeferalCostResult.DeferNotActive, 250, 300, false)]
        [InlineData(GetItemDeferalCostResult.None, 250, 249, false)]
        public void IsRitualDeferCostReadableAndAffordable_NeverTreatsMissingOrZeroAsFree(
            GetItemDeferalCostResult result,
            int totalCost,
            int available,
            bool expected)
        {
            Assert.Equal(
                expected,
                LootAndInteractTask.IsRitualDeferCostReadableAndAffordable(result, totalCost, available));
        }

        [Theory]
        [InlineData(LokiPoe.InGameState.PortalRequestStatus.NotSent, true)]
        [InlineData(LokiPoe.InGameState.PortalRequestStatus.Unconfirmed, true)]
        [InlineData(LokiPoe.InGameState.PortalRequestStatus.Pending, false)]
        [InlineData(LokiPoe.InGameState.PortalRequestStatus.Confirmed, false)]
        public void IsPortalRequestTerminal_OnlyStopsOnNotSentOrUnconfirmed(
            LokiPoe.InGameState.PortalRequestStatus status,
            bool expected)
        {
            Assert.Equal(expected, EndgameMapTask.IsPortalRequestTerminal(status));
        }
    }
}
