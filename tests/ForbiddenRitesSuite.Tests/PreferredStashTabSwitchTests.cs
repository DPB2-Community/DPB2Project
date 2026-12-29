using DreamPoeBot.Loki.Game;
using ForbiddenRitesSuite.Bot;
using Xunit;

namespace ForbiddenRitesSuite.Tests
{
    public class PreferredStashTabSwitchTests
    {
        [Theory]
        [InlineData(0, true)]
        [InlineData(1, true)]
        [InlineData(2, false)]
        [InlineData(5, false)]
        public void ShouldAttemptPreferredStashTabSwitch_CapsAtMaxFailures(int failures, bool expected)
        {
            Assert.Equal(expected, TownVendorAndStashTask.ShouldAttemptPreferredStashTabSwitch(failures));
        }

        [Fact]
        public void MaxPreferredTabSwitchFailures_IsTwo()
        {
            Assert.Equal(2, TownVendorAndStashTask.MaxPreferredTabSwitchFailures);
        }

        [Theory]
        [InlineData(SwitchToTabResult.None, false)]
        [InlineData(SwitchToTabResult.UnableToFindTabInScrollView, true)]
        [InlineData(SwitchToTabResult.UiNotOpen, true)]
        public void ShouldFallbackToKeyboardTabSwitch_MatchesNonSuccessResult(SwitchToTabResult res, bool expected)
        {
            Assert.Equal(expected, TownVendorAndStashTask.ShouldFallbackToKeyboardTabSwitch(res));
        }

        [Theory]
        [InlineData(false, false, false, BotOperatingMode.HideoutTradeOnly, 10000, false)]
        [InlineData(true, true, false, BotOperatingMode.HideoutTradeOnly, 10000, false)]
        [InlineData(true, false, false, BotOperatingMode.PartyFollowLeader, 10000, false)]
        [InlineData(true, false, false, BotOperatingMode.HideoutTradeOnly, 1000, false)]
        [InlineData(true, false, false, BotOperatingMode.HideoutTradeOnly, 2000, true)]
        [InlineData(true, false, true, BotOperatingMode.HideoutTradeOnly, 4000, false)]
        [InlineData(true, false, true, BotOperatingMode.HideoutTradeOnly, 6500, true)]
        [InlineData(true, false, false, BotOperatingMode.SoloCampaignAndMaps, 2000, true)]
        public void ShouldLeaveStaleSellerHideout_RespectsGraceModeAndWindow(
            bool inSellerHideout,
            bool npcBuyOpen,
            bool hasActiveBuyOrder,
            BotOperatingMode mode,
            long elapsedMs,
            bool expected)
        {
            Assert.Equal(expected, Poe2MarketAndMerchantEngine.ShouldLeaveStaleSellerHideout(
                inSellerHideout, npcBuyOpen, hasActiveBuyOrder, mode, elapsedMs));
        }

        [Theory]
        [InlineData(FastMoveResult.None, false, true)]
        [InlineData(FastMoveResult.None, true, false)]
        [InlineData(FastMoveResult.ItemNotFound, false, false)]
        [InlineData(FastMoveResult.ItemNotFound, true, false)]
        public void IsInstantBuyoutFastMoveConfirmed_RequiresNoneAndNotHighlighted(
            FastMoveResult moveRes,
            bool stillHighlighted,
            bool expected)
        {
            Assert.Equal(expected, Poe2MarketAndMerchantEngine.IsInstantBuyoutFastMoveConfirmed(moveRes, stillHighlighted));
        }
    }
}
