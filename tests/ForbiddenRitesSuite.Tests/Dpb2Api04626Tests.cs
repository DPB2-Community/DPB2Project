using ForbiddenRitesSuite.Bot;
using Xunit;

namespace ForbiddenRitesSuite.Tests
{
    public class Dpb2Api04626Tests
    {
        [Theory]
        [InlineData(true, "ReservedForCatapult", "Empty", true)]
        [InlineData(true, "Catapult", "Empty", false)]
        [InlineData(true, "Catapult", "CarryingCatapult", true)]
        [InlineData(false, "", "CarryingCatapult", true)]
        [InlineData(false, "", "Empty", false)]
        [InlineData(true, "Empty", "Empty", false)]
        public void ShouldDeployCatapultFromState_MatchesSdkContract(
            bool hasCatapultCell,
            string occupancy,
            string cursorState,
            bool expected)
        {
            Assert.Equal(expected, ConquerorsStrongholdTask.ShouldDeployCatapultFromState(hasCatapultCell, occupancy, cursorState));
        }

        [Theory]
        [InlineData(true, true, 5, 2, 1000, 35000, 30000, false, true)]
        [InlineData(true, true, 5, 2, 6000, 35000, 30000, false, false)] // breaches gold floor
        [InlineData(true, true, 5, 2, 1000, 35000, 30000, true, false)]  // already dispatched
        [InlineData(true, false, 5, 2, 1000, 35000, 30000, false, false)] // CanHire == false
        [InlineData(false, true, 5, 2, 1000, 35000, 30000, false, false)] // closed
        [InlineData(true, true, 0, 0, 0, 35000, 30000, false, false)]     // no stock
        public void CanHireFromOutpost_RespectsGoldFloorAndSingleDispatch(
            bool isOpened,
            bool canHire,
            int availableQty,
            int selectedQty,
            int totalCost,
            int currentGold,
            int minGoldReserveFloor,
            bool alreadyDispatched,
            bool expected)
        {
            Assert.Equal(
                expected,
                ConquerorsStrongholdTask.CanHireFromOutpost(
                    isOpened, canHire, availableQty, selectedQty, totalCost, currentGold, minGoldReserveFloor, alreadyDispatched));
        }

        [Theory]
        [InlineData(true, false, true, 100, 100, 500, true)]    // PvP castle skipped
        [InlineData(false, true, false, 100, 100, 500, true)]   // Requires siege weapon player lacks
        [InlineData(false, true, true, 100, 100, 500, false)]   // Has siege weapon and meets power
        [InlineData(false, false, null, 200, 300, 250, true)]   // Below RequiredArmyPower
        [InlineData(false, false, null, 200, 300, 300, false)]  // Meets RequiredArmyPower
        [InlineData(false, false, null, 400, null, 350, true)]  // Below EnemyPower fallback
        [InlineData(null, null, null, null, null, 0, false)]    // Non-battle / unavailable node allowed
        public void ShouldSkipNodeForUnreadyBattle_EvaluatesAllGuards(
            bool? isPvpCastle,
            bool? requiresSiegeWeapon,
            bool? hasSiegeWeapon,
            int? enemyPower,
            int? requiredArmyPower,
            int currentArmyPower,
            bool expected)
        {
            Assert.Equal(
                expected,
                AtlasProgressionService.ShouldSkipNodeForUnreadyBattle(
                    isPvpCastle, requiresSiegeWeapon, hasSiegeWeapon, enemyPower, requiredArmyPower, currentArmyPower));
        }

        [Theory]
        [InlineData("Exceptional Greatsword", true)]
        [InlineData("  exceptional Ornate Knife", true)]
        [InlineData("Greatsword", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void HasExceptionalPrefix_MatchesExpectedPrefix(string fullName, bool expected)
        {
            Assert.Equal(expected, Poe2LootTriageEngine.HasExceptionalPrefix(fullName));
        }
    }
}
