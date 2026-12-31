using DPB2BotSuite.Bot;
using Xunit;

namespace DPB2BotSuite.Tests;

public class DataHygieneLearnerTests
{
    [Theory]
    [InlineData("MapFixedSeed")]
    [InlineData("MapModSeed")]
    [InlineData("MapItemDropQuantityPosPct")]
    [InlineData("MapItemDropRarityPosPct")]
    [InlineData("MapNoNaturalCoreLeagues")]
    [InlineData("MapNoMonstersNoContent")]
    [InlineData("MapPreviouslyAttempted")]
    [InlineData("MapAtlasNodeHasBreach")]
    [InlineData("MapAtlasNodeHasIncursion")]
    [InlineData("MapSwampBiome")]
    [InlineData("MapVaalCityBiome")]
    [InlineData("GroundIceArtVariation")]
    [InlineData("GroundFireArtVariation")]
    [InlineData("MapMonsterSlainExperiencePosPctFinalFromAttemptedMap")]
    [InlineData("MapPackSizePosPctFinalFromMap")]
    [InlineData("MapDeliriumTowerAugmentQuantityPosPct")]
    [InlineData("MapStrongboxChancePosPct")]
    [InlineData("MapBreachFruitCurrencyChancePosPct")]
    [InlineData("MapRogueExileChancePosPct")]
    public void IsIgnoredCosmeticMapStat_FiltersNonHazardMetaAndRewardStats(string statName)
    {
        Assert.True(BotLearnerService.IsIgnoredCosmeticMapStat(statName));
    }

    [Theory]
    [InlineData("MapMonstersLifePosPct")]
    [InlineData("MapMonsterAttackCastAndMovementSpeedPosPct")]
    [InlineData("MapMonstersPctAllDamageToGainAsLightning")]
    [InlineData("MapMonstersPctAllDamageToGainAsFire")]
    [InlineData("MapEnfeebleCurseZones")]
    [InlineData("MapBaseGroundFireDamageToDealPer10Seconds")]
    [InlineData("MapGroundIceBaseMagnitude")]
    [InlineData("MapMonstersBaseSelfCriticalStrikeMultiplierNegPct")]
    [InlineData("MapPlayerChargesGainedPosPct")]
    [InlineData("MapMonstersAdditionalElementalResistance")]
    public void IsIgnoredCosmeticMapStat_PreservesRealCombatHazardStats(string statName)
    {
        Assert.False(BotLearnerService.IsIgnoredCosmeticMapStat(statName));
    }
}
