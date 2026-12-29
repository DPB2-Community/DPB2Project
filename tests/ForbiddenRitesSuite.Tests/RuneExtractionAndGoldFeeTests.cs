using System;
using System.Collections.Generic;
using ForbiddenRitesSuite.Bot;
using Xunit;

namespace ForbiddenRitesSuite.Tests
{
    public class RuneExtractionAndGoldFeeTests
    {
        [Fact]
        public void IsValidExtractionBase_AcceptsCorruptedFourSocketBaseWithoutSocketBoundRunes()
        {
            // Live Onslaught Jack proof: corrupted 4-socket base, empty sockets, 86 Ex <= 150 Ex cap.
            Assert.True(Poe2RuneExtractionService.IsValidExtractionBase(
                isCorrupted: true,
                socketCount: 4,
                socketedRuneNames: Array.Empty<string>(),
                priceEx: 86.0,
                maxBasePriceEx: 150.0));
        }

        [Fact]
        public void IsValidExtractionBase_AcceptsCleanFourSocketBaseWithNormalRune()
        {
            Assert.True(Poe2RuneExtractionService.IsValidExtractionBase(
                isCorrupted: false,
                socketCount: 4,
                socketedRuneNames: new[] { "Greater Iron Rune" },
                priceEx: 10.0,
                maxBasePriceEx: 150.0));
        }

        [Theory]
        [InlineData(true, 3, 50.0, 150.0)]
        [InlineData(false, 2, 10.0, 150.0)]
        [InlineData(true, 4, 150.1, 150.0)]
        [InlineData(true, 4, -1.0, 150.0)]
        [InlineData(true, 4, 10.0, 0.0)]
        [InlineData(true, 4, double.NaN, 150.0)]
        public void IsValidExtractionBase_RejectsInvalidSocketsOrPrice(
            bool isCorrupted,
            int socketCount,
            double priceEx,
            double maxBasePriceEx)
        {
            Assert.False(Poe2RuneExtractionService.IsValidExtractionBase(
                isCorrupted, socketCount, Array.Empty<string>(), priceEx, maxBasePriceEx));
        }

        [Theory]
        [InlineData("Aldur's Legacy")]
        [InlineData("aldurs legacy")]
        [InlineData("Socket-Bound Iron Rune")]
        [InlineData("Socket Bound Rune")]
        public void IsValidExtractionBase_RejectsSocketBoundRunes(string socketedRune)
        {
            Assert.False(Poe2RuneExtractionService.IsValidExtractionBase(
                isCorrupted: true,
                socketCount: 4,
                socketedRuneNames: new List<string> { "Greater Iron Rune", socketedRune },
                priceEx: 86.0,
                maxBasePriceEx: 150.0));
        }

        [Theory]
        [InlineData("Exalted Orb", 500, false)]
        [InlineData("Exalted Orb", 501, true)]
        [InlineData("Exalted Orb", 2740, true)]
        [InlineData("exalted", 1000, true)]
        [InlineData("ex", 600, true)]
        [InlineData("exalt", 501, true)]
        [InlineData("Divine Orb", 7, false)]
        [InlineData("Divine Orb", 1000, false)]
        [InlineData("Chaos Orb", 1000, false)]
        [InlineData("", 1000, false)]
        [InlineData(null, 1000, false)]
        public void ShouldPreferDivineQuoteForGoldSavings_Enforces500ExThreshold(
            string wantCurrency,
            int wantQuantity,
            bool expected)
        {
            Assert.Equal(
                expected,
                Poe2RuneExtractionService.ShouldPreferDivineQuoteForGoldSavings(wantCurrency, wantQuantity));
        }

        [Fact]
        public void CurrencyExchangeMarketApiAdapter_ValidateGoldFeeQuoteCurrency_RejectsHighExaltedOrders()
        {
            Assert.False(CurrencyExchangeMarketApiAdapter.ValidateGoldFeeQuoteCurrency("Exalted Orb", 2740, out string reason));
            Assert.Contains("Divine Orb", reason);
            Assert.Contains("328,800", reason);

            Assert.True(CurrencyExchangeMarketApiAdapter.ValidateGoldFeeQuoteCurrency("Exalted Orb", 500, out string okExReason));
            Assert.Equal(string.Empty, okExReason);

            Assert.True(CurrencyExchangeMarketApiAdapter.ValidateGoldFeeQuoteCurrency("Divine Orb", 7, out string okDivReason));
            Assert.Equal(string.Empty, okDivReason);
        }

        [Fact]
        public void ComputeExtractionRunEconomics_MatchesLiveProofAndProfitabilityGuard()
        {
            // Live proof: Onslaught Jack 86 Ex + 4x Greater (3.1 ea) + 4x Masterwork (254.75 ea) + 1x Extraction (832) = 1949.4 Ex
            // Sold 4x Perfect Iron Rune for 7 Divine Orb (7 * 345 = 2415 Ex) -> +465.6 Ex (+1.35 Div / +23.88% ROI)
            var econ = Poe2RuneExtractionService.ComputeExtractionRunEconomics(
                basePriceEx: 86.0,
                greaterRuneEx: 3.1,
                masterworkRuneEx: 254.75,
                extractionOrbEx: 832.0,
                perfectRuneSellDiv: 7.0,
                divToEx: 345.0,
                sockets: 4);

            Assert.Equal(4, econ.Sockets);
            Assert.Equal(1949.4, econ.TotalCostEx, 1);
            Assert.Equal(2415.0, econ.SellRevenueEx, 1);
            Assert.Equal(465.6, econ.NetProfitEx, 1);
            Assert.Equal(1.3496, econ.NetProfitDiv, 3);
            Assert.Equal(23.88, econ.RoiPct, 2);
            Assert.True(econ.IsProfitable);

            // Unprofitable run (sold for 5 Div = 1725 Ex < 1949.4 Ex)
            var loss = Poe2RuneExtractionService.ComputeExtractionRunEconomics(
                basePriceEx: 86.0,
                greaterRuneEx: 3.1,
                masterworkRuneEx: 254.75,
                extractionOrbEx: 832.0,
                perfectRuneSellDiv: 5.0,
                divToEx: 345.0,
                sockets: 4);
            Assert.False(loss.IsProfitable);
            Assert.True(loss.NetProfitEx < 0);

            // Exact threshold boundary (150 Ex profit -> profitable; 149.9 Ex -> not profitable)
            var atThreshold = Poe2RuneExtractionService.ComputeExtractionRunEconomics(
                basePriceEx: 100.0,
                greaterRuneEx: 0.0,
                masterworkRuneEx: 0.0,
                extractionOrbEx: 0.0,
                perfectRuneSellDiv: 1.0,
                divToEx: 250.0,
                sockets: 4);
            Assert.Equal(150.0, atThreshold.NetProfitEx, 2);
            Assert.True(atThreshold.IsProfitable);

            var belowThreshold = Poe2RuneExtractionService.ComputeExtractionRunEconomics(
                basePriceEx: 100.1,
                greaterRuneEx: 0.0,
                masterworkRuneEx: 0.0,
                extractionOrbEx: 0.0,
                perfectRuneSellDiv: 1.0,
                divToEx: 250.0,
                sockets: 4);
            Assert.Equal(149.9, belowThreshold.NetProfitEx, 2);
            Assert.False(belowThreshold.IsProfitable);

            var invalid = Poe2RuneExtractionService.ComputeExtractionRunEconomics(86, 3, 254, 832, 7, 345, sockets: 0);
            Assert.False(invalid.IsProfitable);

            var nanBase = Poe2RuneExtractionService.ComputeExtractionRunEconomics(double.NaN, 3, 254, 832, 7, 345, sockets: 4);
            Assert.False(nanBase.IsProfitable);
            Assert.Equal(0.0, nanBase.TotalCostEx);

            var infSell = Poe2RuneExtractionService.ComputeExtractionRunEconomics(86, 3, 254, 832, double.PositiveInfinity, 345, sockets: 4);
            Assert.False(infSell.IsProfitable);
            Assert.Equal(0.0, infSell.NetProfitEx);
        }

        [Fact]
        public async System.Threading.Tasks.Task CurrencyExchangeMarketApiAdapter_TryExecutePendingOrderHeadlessAsync_RejectsHighExaltedBeforeRpc()
        {
            var order = new CurrencyArbitrageOrder
            {
                OrderId = "test-gold-fee-block",
                WantCurrency = "Exalted Orb",
                WantQuantity = 2740,
                HaveCurrency = "Perfect Iron Rune",
                HaveQuantity = 4
            };
            var settings = (ForbiddenRitesSettings)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(ForbiddenRitesSettings));

            bool handled = await CurrencyExchangeMarketApiAdapter.TryExecutePendingOrderHeadlessAsync(order, settings);
            Assert.True(handled);
        }
    }
}
