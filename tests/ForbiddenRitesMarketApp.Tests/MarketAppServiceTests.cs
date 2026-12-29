using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using ForbiddenRitesMarketApp.Models;
using ForbiddenRitesMarketApp.Services;
using Newtonsoft.Json;
using Xunit;

namespace ForbiddenRitesMarketApp.Tests;

public class MarketAppServiceTests
{
    [Fact]
    public async Task Trade2RateLimiter_TracksBootstrapAndEnforces429Backoff()
    {
        var limiter = new Trade2RateLimiter();
        Assert.True(await limiter.TryAcquireTurnAsync("search", TimeSpan.FromSeconds(1)));

        using var resp = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        resp.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(5));
        limiter.RecordResponse("search", resp.Headers, 429);

        Assert.True(limiter.IsRateLimited);
        Assert.True(limiter.GetBlockedRemainingSeconds() >= 3.0);
        Assert.False(await limiter.TryAcquireTurnAsync("search", TimeSpan.FromMilliseconds(100)));
    }

    [Fact]
    public void CurrencyExchangeGoldFeeService_NormalizesHyphenatedSlugs()
    {
        Assert.True(CurrencyExchangeGoldFeeService.TryGetPerUnitGoldFee("orb-of-alchemy", out int feeSlug));
        Assert.True(CurrencyExchangeGoldFeeService.TryGetPerUnitGoldFee("Orb of Alchemy", out int feeName));
        Assert.True(feeSlug > 0);
        Assert.Equal(feeName, feeSlug);
    }

    [Fact]
    public void FlipScannerService_TagsCraftingArbitrageRowsWithCraftPrefix()
    {
        var baselines = new Dictionary<string, FlipTarget>(StringComparer.OrdinalIgnoreCase)
        {
            ["Greater Iron Rune"] = new() { Name = "Greater Iron Rune", BaselineMedianEx = 1.0, VelocityScore = 100 },
            ["Masterwork Rune"] = new() { Name = "Masterwork Rune", BaselineMedianEx = 1.0, VelocityScore = 100 },
            ["Orb of Extraction"] = new() { Name = "Orb of Extraction", BaselineMedianEx = 2.0, VelocityScore = 100 },
            ["Perfect Iron Rune"] = new() { Name = "Perfect Iron Rune", BaselineMedianEx = 10.0, VelocityScore = 100 }
        };
        var cfg = new FlipGuardrailConfig { MinProfitEx = 1.0, GoldReserveFloor = 0 };
        var extract = FlipScannerService.ScanExtractionArbitrage(baselines, null, cfg, sockets: 4);
        Assert.Single(extract);
        Assert.StartsWith("[CRAFT]", extract[0].StatusMessage);
        Assert.Equal(3, FlipScannerService.EstimateCatalystSalvageCount(15));
    }

    [Fact]
    public void EconomyRateService_ProvidesValidDivineToExaltRate()
    {
        var rates = new EconomyRateService();
        Assert.True(rates.DivineToExaltRate > 1.0);
        Assert.Equal(rates.DivineToExaltRate, rates.ToExaltedOrbs(1.0, "divine"));
    }

    [Fact]
    public void ProfitLedgerEnvelope_ParsesEntriesPayload()
    {
        const string json = """
        {
          "totalRealizedProfitEx": 42.5,
          "entryCount": 1,
          "entries": [
            { "Kind": "FlipRelist", "ItemOrPair": "Test Ring", "NetProfitEx": 42.5, "GoldSpent": 500 }
          ]
        }
        """;
        var env = JsonConvert.DeserializeObject<ProfitLedgerEnvelope>(json);
        Assert.NotNull(env);
        Assert.Single(env.Entries);
        Assert.Equal("Test Ring", env.Entries[0].ItemOrPair);
        Assert.Equal(42.5, env.Entries[0].NetProfitEx);
    }

    [Fact]
    public void FlipScannerService_IsQueueableFaustusArbitrageOrder_EnforcesGuardrails()
    {
        var cfg = new FlipGuardrailConfig
        {
            MinMarginPct = 30.0,
            MinProfitEx = 2.0,
            MaxGoldPerExalt = 5000,
            GoldReserveFloor = 30000
        };
        var snapshot = new LiveCharacterSnapshot
        {
            Bankroll = new StashBankrollSnapshot { Gold = 50000, ExaltedOrbs = 200 }
        };

        var goodOrder = new ArbitrageOrder
        {
            HaveCurrency = "Exalted Orb",
            WantCurrency = "Chaos Orb",
            GiveAmount = 50,
            ExpectedReceiveAmount = 2,
            ProfitMarginPct = 34.0,
            NetProfitEx = 10.0,
            GoldFee = 320,
            StatusMessage = "Maker bid/ask"
        };
        Assert.True(FlipScannerService.IsQueueableFaustusArbitrageOrder(goodOrder, cfg, snapshot, out _));

        // Regular Exalt-funded arbitrage order (> 25% of 200 Ex = 50 Ex, or 0 Ex bankroll) must be rejected
        var oversizeRegularOrder = new ArbitrageOrder
        {
            HaveCurrency = "Exalted Orb",
            WantCurrency = "Chaos Orb",
            GiveAmount = 100,
            ExpectedReceiveAmount = 4,
            ProfitMarginPct = 34.0,
            NetProfitEx = 10.0,
            GoldFee = 640,
            StatusMessage = "Maker bid/ask"
        };
        Assert.False(FlipScannerService.IsQueueableFaustusArbitrageOrder(oversizeRegularOrder, cfg, snapshot, out string bankReason));
        Assert.Contains("bankroll", bankReason);

        var zeroExSnapshot = new LiveCharacterSnapshot
        {
            Bankroll = new StashBankrollSnapshot { Gold = 50000, ExaltedOrbs = 0 }
        };
        Assert.False(FlipScannerService.IsQueueableFaustusArbitrageOrder(goodOrder, cfg, zeroExSnapshot, out string zeroExReason));
        Assert.Contains("Exalted bankroll", zeroExReason);

        var craftOrder = new ArbitrageOrder
        {
            HaveCurrency = "Essence",
            WantCurrency = "Greater Essence",
            GiveAmount = 3,
            ExpectedReceiveAmount = 1,
            ProfitMarginPct = 50.0,
            NetProfitEx = 10.0,
            GoldFee = 100,
            StatusMessage = "[CRAFT] Reforge: 3x Essence"
        };
        Assert.False(FlipScannerService.IsQueueableFaustusArbitrageOrder(craftOrder, cfg, snapshot, out string craftReason));
        Assert.Contains("Non-Faustus", craftReason);

        var lowGoldSnapshot = new LiveCharacterSnapshot
        {
            Bankroll = new StashBankrollSnapshot { Gold = 30200, ExaltedOrbs = 200 }
        };
        Assert.False(FlipScannerService.IsQueueableFaustusArbitrageOrder(goodOrder, cfg, lowGoldSnapshot, out string goldReason));
        Assert.Contains("reserve floor", goldReason);
    }

    [Fact]
    public void FlipGuardrailConfig_HasConservativeSafeDefaults()
    {
        var cfg = new FlipGuardrailConfig();
        Assert.Equal(2.0, cfg.MinProfitEx);
        Assert.Equal(15.0, cfg.MinItemFlipProfitEx);
        Assert.Equal(30.0, cfg.MinMarginPct);
        Assert.Equal(25.0, cfg.MaxBankrollPct);
        Assert.Equal(30000, cfg.GoldReserveFloor);
        Assert.Equal(5000.0, cfg.MaxGoldPerExalt);
    }

    [Fact]
    public void FlipScannerService_EvaluateListing_EnforcesMinItemFlipProfitExAndGuardrails()
    {
        var scanner = new FlipScannerService();
        var rates = new EconomyRateService();
        var cfg = new FlipGuardrailConfig();
        var snapshot = new LiveCharacterSnapshot
        {
            Bankroll = new StashBankrollSnapshot { Gold = 500000, ExaltedOrbs = 400 }
        };

        // 20 Ex buy -> 30.61 Ex targetRelist (~10 Ex profit, 50% margin) -> rejected because 10 Ex < 15.0 MinItemFlipProfitEx
        var lowProfitListing = new Trade2ListingItem
        {
            Id = "flip-low-10",
            Name = "Polcirkeln",
            TypeLine = "Sapphire Ring",
            PriceAmount = 20,
            PriceCurrency = "exalted",
            GoldFee = 1500,
            HideoutToken = "tok-low"
        };
        var lowProfitOrder = scanner.EvaluateListing(
            lowProfitListing,
            new FlipTarget { Name = "Polcirkeln", Category = "Unique", BaselineMedianEx = 30.61 },
            rates, snapshot, cfg, secondFloorEx: 30.61, thirdFloorEx: 30.61);
        Assert.False(lowProfitOrder.PassesGuardrails);
        Assert.Contains("ItemProfit", lowProfitOrder.GuardrailSummary);

        // 40 Ex buy -> 58.8 Ex targetRelist (~17.6 Ex profit >= 15.0, >= 30% margin) -> accepted
        var validListing = new Trade2ListingItem
        {
            Id = "flip-high-18",
            Name = "Ingenuity",
            TypeLine = "Utility Belt",
            PriceAmount = 40,
            PriceCurrency = "exalted",
            GoldFee = 2500,
            HideoutToken = "tok-high"
        };
        var validOrder = scanner.EvaluateListing(
            validListing,
            new FlipTarget { Name = "Ingenuity", Category = "Unique", BaselineMedianEx = 60.0 },
            rates, snapshot, cfg, secondFloorEx: 59.0, thirdFloorEx: 60.0);
        Assert.True(validOrder.PassesGuardrails);
        Assert.True(validOrder.EstimatedNetProfitEx >= 15.0);
    }

    [Fact]
    public void FlipScannerService_IsQueueableFaustusArbitrageOrder_ExemptsTreasuryAndBulkFromMarginWhileEnforcingSafety()
    {
        var cfg = new FlipGuardrailConfig();
        var snapshot = new LiveCharacterSnapshot
        {
            EffectiveGoldReserveFloor = 30000,
            Bankroll = new StashBankrollSnapshot { Gold = 100000, ExaltedOrbs = 1600 }
        };

        var treasuryOrder = new ArbitrageOrder
        {
            HaveCurrency = "Exalted Orb",
            WantCurrency = "Divine Orb",
            GiveAmount = 375,
            ExpectedReceiveAmount = 1,
            ProfitMarginPct = 0.0,
            NetProfitEx = 0.0,
            GoldFee = 800,
            StatusMessage = "[TREASURY] Exalted -> Divine Preservation"
        };
        Assert.True(FlipScannerService.IsQueueableFaustusArbitrageOrder(treasuryOrder, cfg, snapshot, out _));

        var bulkOrder = new ArbitrageOrder
        {
            HaveCurrency = "Greater Essence of Sorcery",
            WantCurrency = "Exalted Orb",
            GiveAmount = 10,
            ExpectedReceiveAmount = 20,
            ProfitMarginPct = 0.0,
            NetProfitEx = 0.0,
            GoldFee = 2400,
            StatusMessage = "[BULK] Liquidate 10x Greater Essence of Sorcery -> 20 Ex"
        };
        Assert.True(FlipScannerService.IsQueueableFaustusArbitrageOrder(bulkOrder, cfg, snapshot, out _));

        // Missing GoldFee -> rejected
        var zeroGoldFee = new ArbitrageOrder
        {
            HaveCurrency = "Exalted Orb",
            WantCurrency = "Divine Orb",
            GiveAmount = 375,
            ExpectedReceiveAmount = 1,
            GoldFee = 0,
            StatusMessage = "[TREASURY] Exalted -> Divine Preservation"
        };
        Assert.False(FlipScannerService.IsQueueableFaustusArbitrageOrder(zeroGoldFee, cfg, snapshot, out _));

        // Breaches 30k gold reserve -> rejected
        var lowGoldSnap = new LiveCharacterSnapshot
        {
            EffectiveGoldReserveFloor = 30000,
            Bankroll = new StashBankrollSnapshot { Gold = 30500, ExaltedOrbs = 1600 }
        };
        Assert.False(FlipScannerService.IsQueueableFaustusArbitrageOrder(treasuryOrder, cfg, lowGoldSnap, out _));

        // Exceeds 25% bankroll -> rejected (375 > 0.25 * 1000 = 250)
        var smallBankrollSnap = new LiveCharacterSnapshot
        {
            EffectiveGoldReserveFloor = 30000,
            Bankroll = new StashBankrollSnapshot { Gold = 100000, ExaltedOrbs = 1000 }
        };
        Assert.False(FlipScannerService.IsQueueableFaustusArbitrageOrder(treasuryOrder, cfg, smallBankrollSnap, out _));

        // Gold/Ex > 5000 -> rejected
        var badGoldRatio = new ArbitrageOrder
        {
            HaveCurrency = "Greater Essence of Sorcery",
            WantCurrency = "Exalted Orb",
            GiveAmount = 1,
            ExpectedReceiveAmount = 1,
            GoldFee = 6000,
            StatusMessage = "[BULK] Bad Gold Ratio"
        };
        Assert.False(FlipScannerService.IsQueueableFaustusArbitrageOrder(badGoldRatio, cfg, snapshot, out _));

        // [CRAFT] still rejected
        var craftOrder = new ArbitrageOrder
        {
            HaveCurrency = "Essence",
            WantCurrency = "Greater Essence",
            GiveAmount = 3,
            ExpectedReceiveAmount = 1,
            ProfitMarginPct = 80.0,
            NetProfitEx = 25.0,
            GoldFee = 200,
            StatusMessage = "[CRAFT] 3-to-1 Reforge"
        };
        Assert.False(FlipScannerService.IsQueueableFaustusArbitrageOrder(craftOrder, cfg, snapshot, out _));
    }

    [Fact]
    public void FlipScannerService_EvaluateTreasuryPreservationOpportunity_Respects250ExReserveAndGoldFloor()
    {
        var rates = new EconomyRateService();
        double divRate = rates.DivineToExaltRate;
        var cfg = new FlipGuardrailConfig();

        // ExaltedOrbs <= 250 + divRate -> null
        var belowReserveSnap = new LiveCharacterSnapshot
        {
            EffectiveGoldReserveFloor = 30000,
            Bankroll = new StashBankrollSnapshot { Gold = 100000, ExaltedOrbs = (int)Math.Floor(250 + divRate) }
        };
        Assert.Null(FlipScannerService.EvaluateTreasuryPreservationOpportunity(rates, belowReserveSnap, cfg));

        // Gold < 30800 -> null
        var lowGoldSnap = new LiveCharacterSnapshot
        {
            EffectiveGoldReserveFloor = 30000,
            Bankroll = new StashBankrollSnapshot { Gold = 30700, ExaltedOrbs = 2000 }
        };
        Assert.Null(FlipScannerService.EvaluateTreasuryPreservationOpportunity(rates, lowGoldSnap, cfg));

        // Sufficient ExaltedOrbs & Gold -> emits [TREASURY] order
        var healthySnap = new LiveCharacterSnapshot
        {
            ActiveExchangeOrderCount = 2,
            EffectiveGoldReserveFloor = 30000,
            Bankroll = new StashBankrollSnapshot { Gold = 100000, ExaltedOrbs = 2000 }
        };
        Assert.Equal(2, healthySnap.ActiveExchangeOrderCount);
        var order = FlipScannerService.EvaluateTreasuryPreservationOpportunity(rates, healthySnap, cfg);
        Assert.NotNull(order);
        Assert.Equal("TreasuryRotation", order.OrderKind);
        Assert.StartsWith("[TREASURY]", order.StatusMessage);
        Assert.Equal("Exalted Orb", order.HaveCurrency);
        Assert.Equal("Divine Orb", order.WantCurrency);
        Assert.True(order.ExpectedReceiveAmount >= 1);
        Assert.True(FlipScannerService.IsQueueableFaustusArbitrageOrder(order, cfg, healthySnap, out _));
    }

    [Fact]
    public void FlipScannerService_FiltersBaitOutlierSpreadsAndFractionalGiveQuantities()
    {
        var cfg = new FlipGuardrailConfig { MinMarginPct = 30.0, MinProfitEx = 2.0, MaxGoldPerExalt = 5000, GoldReserveFloor = 30000 };
        var snapshot = new LiveCharacterSnapshot { Bankroll = new StashBankrollSnapshot { Gold = 500000, ExaltedOrbs = 200 } };

        var baitSpike = new ArbitrageOrder
        {
            HaveCurrency = "Exalted Orb", WantCurrency = "Artificer's Orb",
            GiveAmount = 1, ExpectedReceiveAmount = 2,
            SpreadPct = 69064.5, ProfitMarginPct = 69064.5, NetProfitEx = 690.64,
            GoldFee = 1840, HourlyVolumeEx = 4007, StatusMessage = "Maker bid/ask"
        };
        Assert.False(FlipScannerService.IsHealthyDisplayedArbitrageRow(baitSpike));
        Assert.False(FlipScannerService.IsQueueableFaustusArbitrageOrder(baitSpike, cfg, snapshot, out string spikeReason));
        Assert.Contains("Outlier/bait spread", spikeReason);

        var fractional = new ArbitrageOrder
        {
            HaveCurrency = "Chaos Orb", WantCurrency = "Artificer's Orb",
            GiveAmount = 0.6, ExpectedReceiveAmount = 2,
            SpreadPct = 40.0, ProfitMarginPct = 40.0, NetProfitEx = 5.0,
            GoldFee = 304, HourlyVolumeEx = 11107, StatusMessage = "Maker bid/ask"
        };
        Assert.False(FlipScannerService.IsHealthyDisplayedArbitrageRow(fractional));
        Assert.False(FlipScannerService.IsQueueableFaustusArbitrageOrder(fractional, cfg, snapshot, out string fracReason));
        Assert.Contains("Fractional", fracReason);

        var healthy = new ArbitrageOrder
        {
            HaveCurrency = "Exalted Orb", WantCurrency = "Vaal Orb",
            GiveAmount = 3, ExpectedReceiveAmount = 1,
            SpreadPct = 40.6, ProfitMarginPct = 40.6, NetProfitEx = 2.5,
            GoldFee = 168, HourlyVolumeEx = 130201, StatusMessage = "Maker bid/ask"
        };
        Assert.True(FlipScannerService.IsHealthyDisplayedArbitrageRow(healthy));
        Assert.True(FlipScannerService.IsQueueableFaustusArbitrageOrder(healthy, cfg, snapshot, out _));
    }

    [Fact]
    public void Trade2Client_NormalizeTrade2RarityOption_PreservesExactRarity()
    {
        Assert.Equal("unique", Trade2Client.NormalizeTrade2RarityOption(isUnique: true, "Unique"));
        Assert.Equal("magic", Trade2Client.NormalizeTrade2RarityOption(isUnique: false, "Magic"));
        Assert.Equal("normal", Trade2Client.NormalizeTrade2RarityOption(isUnique: false, "Normal"));
        Assert.Equal("rare", Trade2Client.NormalizeTrade2RarityOption(isUnique: false, "Rare"));
        Assert.Equal("rare", Trade2Client.NormalizeTrade2RarityOption(isUnique: false, ""));
    }

    [Fact]
    public void EoddbOpportunitiesService_ComputesExtractionReforgeAndCraftOrBuy()
    {
        const string sampleJson = """
        {
          "league": "Conquerors of Wraeclast",
          "generated_utc": "2026-12-28T00:15:45+00:00",
          "divine_exalt": 385.36,
          "divine_chaos": 22.92,
          "socketables": {
            "Greater Iron Rune": { "price_exalt": 4.043, "volume_traded": 5980 },
            "Masterwork Rune": { "price_exalt": 249.11, "volume_traded": 633 },
            "Orb of Extraction": { "price_exalt": 842.57, "volume_traded": 17 },
            "Perfect Iron Rune": { "price_exalt": 690.73, "volume_traded": 18 }
          },
          "families": {
            "refined_catalysts": {
              "cheapest_input": "Adaptive",
              "cheapest_input_exalt": 7.0302,
              "cost_per_attempt_exalt": 21.091,
              "ev_equal": 59.441,
              "pnl_equal": 38.35,
              "roi_equal_pct": 181.8
            },
            "delirium": {
              "kind": "ladder",
              "best_route": {
                "from": "Envy",
                "to": "Isolation",
                "steps": 5,
                "units": 243,
                "cost_exalt": 1234.93,
                "pnl_exalt": 431.10,
                "roi_pct": 34.9
              }
            }
          }
        }
        """;

        var snap = EoddbOpportunitiesService.ParseSnapshotJson(sampleJson);
        var rows = EoddbOpportunitiesService.EvaluateOpportunities(snap, extractionBasePriceEx: 10.0, socketCount: 4);
        Assert.Equal(3, rows.Count);
        Assert.Equal("Extraction (0-RNG)", rows[0].Strategy);
        Assert.True(rows[0].ProfitEx > 890.0 && rows[0].ProfitEx < 905.0);
        Assert.Contains("rune_sockets", rows[0].TradeUrl);
        Assert.Contains("securable", rows[0].TradeUrl);
        Assert.Equal("Delirium Ladder (3^k)", rows[1].Strategy);
        Assert.Contains("243x Envy -> 1x Isolation", rows[1].Route);

        var cob = EoddbOpportunitiesService.SolveCraftOrBuy(new CraftOrBuyInput
        {
            PoolSize = 197,
            PooledHitCount = 5,
            AttemptsPerItem = 1,
            BasePriceEx = 1.0,
            CostPerAttemptEx = 5.0,
            TargetSellPriceEx = 1925.0
        });
        Assert.Equal("CRAFT", cob.Verdict);
        Assert.True(cob.NetProfitEx > 1600.0);
        Assert.True(cob.StopAt90Pct > 80 && cob.StopAt90Pct < 100);
        Assert.True(cob.StopAt99Pct > cob.StopAt90Pct);
    }

    [Fact]
    public void EoddbOpportunitiesService_IsReforgeableStandardSoulCoreId_ExcludesBossOutliersAndTheses()
    {
        // Standard reforgeable Trial of Chaos Soul Cores
        Assert.True(EoddbOpportunitiesService.IsReforgeableStandardSoulCoreId("soul-core-of-azcapa"));
        Assert.True(EoddbOpportunitiesService.IsReforgeableStandardSoulCoreId("soul-core-of-jiquani"));
        Assert.True(EoddbOpportunitiesService.IsReforgeableStandardSoulCoreId("soul-core-of-vizoma"));
        Assert.True(EoddbOpportunitiesService.IsReforgeableStandardSoulCoreId("Soul-Core-Of-Tacati"));

        // Boss/upgraded/non-reforgeable outlier cores, theses, shards
        Assert.False(EoddbOpportunitiesService.IsReforgeableStandardSoulCoreId("jiquanis-soul-core-of-severing"));
        Assert.False(EoddbOpportunitiesService.IsReforgeableStandardSoulCoreId("jiquanis-soul-core-of-quaking"));
        Assert.False(EoddbOpportunitiesService.IsReforgeableStandardSoulCoreId("opilotis-soul-core-of-assault"));
        Assert.False(EoddbOpportunitiesService.IsReforgeableStandardSoulCoreId("tzamotos-soul-core-of-ferocity"));
        Assert.False(EoddbOpportunitiesService.IsReforgeableStandardSoulCoreId("atziris-soul-core-of-vitality"));
        Assert.False(EoddbOpportunitiesService.IsReforgeableStandardSoulCoreId("guatelitzis-thesis"));
        Assert.False(EoddbOpportunitiesService.IsReforgeableStandardSoulCoreId("raven-touched-shard"));
        Assert.False(EoddbOpportunitiesService.IsReforgeableStandardSoulCoreId(""));
        Assert.False(EoddbOpportunitiesService.IsReforgeableStandardSoulCoreId(null));
    }

    [Fact]
    public void EoddbOpportunitiesService_BuildTrade2SecurableUrl_AllowsCorruptedFourSocketExtractionBases()
    {
        string url4Sock = EoddbOpportunitiesService.BuildTrade2SecurableUrl("Conquerors of Wraeclast", runeSockets: 4);
        string decoded4Sock = Uri.UnescapeDataString(url4Sock);
        Assert.Contains("\"rune_sockets\":{\"min\":4}", decoded4Sock);
        Assert.DoesNotContain("\"corrupted\"", decoded4Sock);

        string url4SockClean = EoddbOpportunitiesService.BuildTrade2SecurableUrl("Conquerors of Wraeclast", runeSockets: 4, cleanCraftBase: true);
        string decoded4SockClean = Uri.UnescapeDataString(url4SockClean);
        Assert.Contains("\"rune_sockets\":{\"min\":4}", decoded4SockClean);
        Assert.DoesNotContain("\"corrupted\"", decoded4SockClean);
        Assert.Contains("\"sanctified\":{\"option\":\"false\"}", decoded4SockClean);
        Assert.Contains("\"fractured_item\":{\"option\":\"false\"}", decoded4SockClean);

        string url2SockClean = EoddbOpportunitiesService.BuildTrade2SecurableUrl("Conquerors of Wraeclast", runeSockets: 2, cleanCraftBase: true);
        string decoded2SockClean = Uri.UnescapeDataString(url2SockClean);
        Assert.Contains("\"corrupted\":{\"option\":\"false\"}", decoded2SockClean);
    }
}
