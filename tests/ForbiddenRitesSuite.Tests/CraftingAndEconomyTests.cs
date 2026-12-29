using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using DreamPoeBot.Loki.Game;
using ForbiddenRitesMarketApp.Models;
using ForbiddenRitesMarketApp.Services;
using ForbiddenRitesSuite.Bot;
using Newtonsoft.Json.Linq;
using Xunit;
using BotBankroll = ForbiddenRitesSuite.Bot.StashBankrollSnapshot;
using MarketBankroll = ForbiddenRitesMarketApp.Models.StashBankrollSnapshot;
using MarketCharSnapshot = ForbiddenRitesMarketApp.Models.LiveCharacterSnapshot;
using MarketEquippedSlot = ForbiddenRitesMarketApp.Models.EquippedSlotSnapshot;

namespace ForbiddenRitesSuite.Tests
{
    public class CraftingAndEconomyTests
    {
        [Fact]
        public void Poe2AutoCraftingEngine_OrbTiersDesecrationSpiritFluxAndCraftPlanRulesHold()
        {
            // Tiered orb L_min cutoffs + Jewel L_min=0
            Assert.Equal(0, Poe2AutoCraftingEngine.GetOrbTierMinModLevel(OrbFamily.Exalted, OrbQualityTier.Normal));
            Assert.Equal(35, Poe2AutoCraftingEngine.GetOrbTierMinModLevel(OrbFamily.Exalted, OrbQualityTier.Greater));
            Assert.Equal(50, Poe2AutoCraftingEngine.GetOrbTierMinModLevel(OrbFamily.Exalted, OrbQualityTier.Perfect));
            Assert.Equal(44, Poe2AutoCraftingEngine.GetOrbTierMinModLevel(OrbFamily.Transmutation, OrbQualityTier.Greater));
            Assert.Equal(70, Poe2AutoCraftingEngine.GetOrbTierMinModLevel(OrbFamily.Augmentation, OrbQualityTier.Perfect));
            Assert.Equal(0, Poe2AutoCraftingEngine.GetOrbTierMinModLevel(OrbFamily.Exalted, OrbQualityTier.Perfect, isJewel: true));

            Assert.Equal(OrbQualityTier.Normal, Poe2AutoCraftingEngine.SelectSafeOrbTier(55, OrbFamily.Exalted, isJewel: true));
            Assert.Equal(OrbQualityTier.Perfect, Poe2AutoCraftingEngine.SelectSafeOrbTier(55, OrbFamily.Exalted, CraftCurrencyTier.Tier2EvAndBankrollGated));
            Assert.Equal(OrbQualityTier.Greater, Poe2AutoCraftingEngine.SelectSafeOrbTier(55, OrbFamily.Exalted, CraftCurrencyTier.Tier1Autonomous));

            // Desecration & Spirit class exclusions
            Assert.False(Poe2AutoCraftingEngine.CanDesecrateSide("Body Armour", isPrefix: true));
            Assert.True(Poe2AutoCraftingEngine.CanDesecrateSide("Body Armour", isPrefix: false));
            Assert.False(Poe2AutoCraftingEngine.CanDesecrateSide("Sceptre", isPrefix: false, requireExclusiveAbyssalMod: true));
            Assert.False(Poe2AutoCraftingEngine.CanRollSpiritOnItemClass("Focus"));
            Assert.True(Poe2AutoCraftingEngine.CanRollSpiritOnItemClass("Sceptre"));
            Assert.True(Poe2AutoCraftingEngine.CanRollSpiritOnItemClass("Amulet"));

            // 0-RNG Elemental Flux swap-rescue solver
            var fluxPlan = Poe2AutoCraftingEngine.TryPlanFluxResistanceRescue(
                otherEquippedRes: (Fire: 135, Cold: 90, Lightning: 125),
                replacedItemRes: (Fire: 20, Cold: 45, Lightning: 10),
                candidateItemRes: (Fire: 45, Cold: 0, Lightning: 10),
                combatZonePenalty: 60,
                candidateRawScore: 220.0,
                equippedRawScore: 150.0);

            Assert.True(fluxPlan.IsViableRescue);
            Assert.Equal(ResistElementKind.Fire, fluxPlan.SurplusElement);
            Assert.Equal(ResistElementKind.Cold, fluxPlan.DeficitElement);
            Assert.Equal("Chilling Flux", fluxPlan.RequiredFluxCurrencyName);
            Assert.True(fluxPlan.PostSwapColdNet >= 75);
            Assert.True(fluxPlan.PostSwapFireNet >= 60);

            // Craft plan JSON import
            string craftJson = "{\"schema\":\"crafter-trade.craft-plan\",\"planName\":\"ES Helmet\",\"corpus\":\"IntHelmet\",\"minItemLevel\":82,\"desiredMods\":[\"EnergyShield\"]}";
            var parsedPlan = Poe2AutoCraftingEngine.ParseCraftPlanJson(craftJson);
            Assert.NotNull(parsedPlan);
            Assert.Equal("ES Helmet", parsedPlan.PlanName);
            Assert.Equal(82, parsedPlan.MinItemLevel);
        }

        [Fact]
        public void Poe2MarketAndMerchantEngine_DecayLadderJackpotHoldFloorAndStatelessUrlWork()
        {
            // Normal non-jackpot item decays through stages
            var stage0 = Poe2MarketAndMerchantEngine.ApplyDecayLadderAndJackpotHold(
                initialTargetEx: 100.0, exaltsPerDivine: 380.0, chaosToExalt: 33.5,
                minutesUnsold: 0, isFlipItem: false, flipBoughtPriceEx: 0, flipMinProfitEx: 0,
                enableDecayLadder: true, repriceIntervalMinutes: 30);
            Assert.True(stage0.ShouldList);
            Assert.Equal(0, stage0.DecayStage);
            Assert.Equal(100, stage0.Quantity);

            var stage2 = Poe2MarketAndMerchantEngine.ApplyDecayLadderAndJackpotHold(
                initialTargetEx: 100.0, exaltsPerDivine: 380.0, chaosToExalt: 33.5,
                minutesUnsold: 65, isFlipItem: false, flipBoughtPriceEx: 0, flipMinProfitEx: 0,
                enableDecayLadder: true, repriceIntervalMinutes: 30);
            Assert.Equal(2, stage2.DecayStage);
            Assert.Equal(30, stage2.Quantity);

            // Outlier Jackpot Hold (>= 1.5 Div never drops below 1 Divine)
            var jackpot = Poe2MarketAndMerchantEngine.ApplyDecayLadderAndJackpotHold(
                initialTargetEx: 760.0, exaltsPerDivine: 380.0, chaosToExalt: 33.5,
                minutesUnsold: 300, isFlipItem: false, flipBoughtPriceEx: 0, flipMinProfitEx: 0,
                enableDecayLadder: true, repriceIntervalMinutes: 30);
            Assert.True(jackpot.IsJackpotHold);
            Assert.Equal(LokiPoe.InGameState.PriceCurrencyEnum.DivineOrb, jackpot.Currency);
            Assert.True(jackpot.Quantity >= 1);

            // Anti-price-fixer 2nd/3rd floor selection & Atziri hideout gate
            double floor = Poe2MarketAndMerchantEngine.SelectConservativeFloorPriceEx(1.0, 20.0, 24.0);
            Assert.True(floor >= 20.0);
            Assert.True(Poe2MarketAndMerchantEngine.IsAtzirisDisdainBlockedByEternalLife("Atziri's Disdain", isFlipOrder: false, eternalLifeAllocated: false));
            Assert.False(Poe2MarketAndMerchantEngine.IsAtzirisDisdainBlockedByEternalLife("Atziri's Disdain", isFlipOrder: true, eternalLifeAllocated: false));

            string url = Poe2MarketAndMerchantEngine.EncodeStatelessTrade2Url(string.Empty, "{\"query\":{}}");
            Assert.Contains("/poe2/Conquerors%20of%20Wraeclast/", url);
        }

        [Fact]
        public void WhisperTradeListenerAndMapPortalSafetyGuard_ParseAndGuardDeterministically()
        {
            Assert.True(WhisperTradeListener.TryParseTradeWhisper(
                "BuyerOne",
                "@From BuyerOne: Hi, I would like to buy your Headhunter listed for 5 divine in Conquerors of Wraeclast (stash tab \"Sales\"; position: left 3, top 4)",
                out var req));
            Assert.NotNull(req);
            Assert.Equal("BuyerOne", req.BuyerName);
            Assert.Equal("Headhunter", req.ItemName);
            Assert.Equal(5.0, req.ListedAmount);
            Assert.Equal("Sales", req.StashTabName);
            Assert.Equal(3, req.Left);
            Assert.Equal(4, req.Top);

            // Outgoing @To echoes are never treated as incoming buyer whispers
            Assert.False(WhisperTradeListener.TryParseTradeWhisper("Self", "@To BuyerOne: ty", out _));

            // Pinnacle / No-Revive Portal Safety
            Assert.True(MapPortalSafetyGuard.IsPinnacleNoReviveEncounter(
                areaId: "MapUberBossArbiter", areaName: "The Burning Monolith",
                disablePlayerPortals: true, mapDisablePortalUse: false, mapPinnaclesHave1Portal: true,
                mapContainsPosPortals: 1, deathsInCurrentMap: 0));
            Assert.False(MapPortalSafetyGuard.IsPinnacleNoReviveEncounter(
                areaId: "MapDryPeninsula", areaName: "Dry Peninsula",
                disablePlayerPortals: false, mapDisablePortalUse: false, mapPinnaclesHave1Portal: false,
                mapContainsPosPortals: 6, deathsInCurrentMap: 0));
        }

        [Fact]
        public async Task MarketAppServices_RateLimiterRatesGoldFeesUpgradesAndFlipsWorkDeterministically()
        {
            // 1. Trade2RateLimiter parses policy headers & enforces 429 block
            var limiter = new Trade2RateLimiter();
            using var resp = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            resp.Headers.TryAddWithoutValidation("Retry-After", "2");
            resp.Headers.TryAddWithoutValidation("X-Rate-Limit-Policy", "trade-search-request-limit");
            resp.Headers.TryAddWithoutValidation("X-Rate-Limit-Ip", "5:10:60");
            resp.Headers.TryAddWithoutValidation("X-Rate-Limit-Ip-State", "5:10:0");
            limiter.RecordResponse("trade-search-request-limit", resp.Headers, 429);

            Assert.True(limiter.IsRateLimited);
            Assert.True(limiter.GetBlockedRemainingSeconds() > 0);
            bool acquired = await limiter.TryAcquireTurnAsync("trade-search-request-limit", TimeSpan.FromMilliseconds(50));
            Assert.False(acquired);

            // 2. EconomyRateService offline parse + conversion
            var rates = new EconomyRateService();
            var leagueObj = JObject.Parse("{\"c\":[\"exalted\",\"divine\",\"chaos\"],\"r\":[[0,1,0,0,380,1,380,1,380,1],[0,2,0,0,30,1,30,1,30,1]]}");
            var parsedRates = EconomyRateService.ParseAurecueilExaltRates(leagueObj);
            Assert.Equal(1.0, parsedRates["exalted"]);
            Assert.True(parsedRates["divine"] > 100.0);
            Assert.Equal(380.0, rates.ToExaltedOrbs(1.0, "divine"));

            // 3. CurrencyExchangeGoldFeeService (687 fees)
            Assert.True(CurrencyExchangeGoldFeeService.TryGetPerUnitGoldFee("Divine Orb", out int divFee));
            Assert.True(divFee > 0);
            Assert.True(CurrencyExchangeGoldFeeService.TryGetPerUnitGoldFee("ex", out int exFee));
            Assert.True(exFee > 0);

            // 4. UpgradeEvaluator constraint checks
            var evaluator = new UpgradeEvaluator();
            var charSnap = new MarketCharSnapshot
            {
                Level = 80,
                EternalLifeAllocated = false,
                CombatZoneResPenalty = 60,
                TotalFireRes = 135,
                TotalColdRes = 135,
                TotalLightningRes = 135,
                EffectiveGoldReserveFloor = 30_000,
                ActiveStatWeights = new Dictionary<string, double> { ["EnergyShield"] = 2.0, ["MovementSpeed"] = 4.0 },
                Bankroll = new MarketBankroll { Gold = 500_000, ExaltedOrbs = 200, DivineOrbs = 2 }
            };
            var helmSlot = new MarketEquippedSlot { SlotName = "Head", TradeCategory = "armour.helmet", EquippedScore = 50, MaxUsableInt = 200 };
            var atziri = new Trade2ListingItem
            {
                Id = "atz-1", Name = "Atziri's Disdain", TypeLine = "Gold Circlet", Rarity = "Unique",
                ReqLevel = 60, ReqInt = 60, PriceAmount = 10, PriceCurrency = "exalted", GoldFee = 2000, HideoutToken = "tok"
            };
            var opts = new UpgradeEvaluationOptions { MaxExaltBudget = 100, MaxDivineBudget = 1 };

            Assert.False(evaluator.EvaluateAndRank(charSnap, helmSlot, new[] { atziri }, rates, opts)[0].PassesConstraints);
            charSnap.EternalLifeAllocated = true;
            Assert.True(evaluator.EvaluateAndRank(charSnap, helmSlot, new[] { atziri }, rates, opts)[0].PassesConstraints);

            // 5. FlipScannerService guardrail evaluation
            var scanner = new FlipScannerService();
            var cfg = new FlipGuardrailConfig { MinMarginPct = 25.0, MinProfitEx = 5.0, MaxBankrollPct = 50.0, GoldReserveFloor = 30_000, MaxGoldPerExalt = 5000 };
            var flipGood = scanner.EvaluateListing(
                new Trade2ListingItem { Id = "f1", Name = "Ingenuity", TypeLine = "Utility Belt", PriceAmount = 40, PriceCurrency = "exalted", GoldFee = 3000, HideoutToken = "tok-f1" },
                new FlipTarget { Name = "Ingenuity", Category = "Unique", BaselineMedianEx = 100 },
                rates, charSnap, cfg, secondFloorEx: 95, thirdFloorEx: 100);
            Assert.True(flipGood.PassesGuardrails);
            Assert.True(flipGood.EstimatedNetProfitEx > 40);
        }

        [Fact]
        public async Task LocalTradeProxyServer_EphemeralPortSessionStatusStartAndBoundedStop()
        {
            int port = SuiteTestHelpers.GetFreeTcpPort();
            var trade2 = new Trade2Client();
            var rates = new EconomyRateService();
            using var proxy = new LocalTradeProxyServer(trade2, port, rates);

            proxy.Start();
            Assert.True(proxy.IsRunning);

            using var handler = new HttpClientHandler { UseProxy = false };
            using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(2) };
            using var resp = await http.GetAsync($"http://127.0.0.1:{port}/api/session/status");
            resp.EnsureSuccessStatusCode();
            string body = await resp.Content.ReadAsStringAsync();
            var json = JObject.Parse(body);
            Assert.True(json["ok"]?.Value<bool>() == true);
            Assert.False(json["authenticated"]?.Value<bool>() ?? true);

            var sw = Stopwatch.StartNew();
            proxy.Stop();
            sw.Stop();

            Assert.False(proxy.IsRunning);
            Assert.True(sw.ElapsedMilliseconds <= 2500, $"LocalTradeProxyServer.Stop() took {sw.ElapsedMilliseconds}ms");
        }

        [Fact]
        public void Poe2AutoCraftingEngine_EvaluateBuiltInMetaArchetypeEx_PricesPoE2_1_0ItemsAccurately()
        {
            // Rending Staff with +3 gems + 91% StaffModAllSpellDamagePosPctFinal -> 35.0 Ex (NOT miscounted as +94 gem levels!)
            double staffEx = Poe2AutoCraftingEngine.EvaluateBuiltInMetaArchetypeEx(
                itemClass: "Staff", baseName: "Rending Staff", gemLevels: 3, staffMoreSpellDmgPct: 91,
                spirit: 0, moveSpeed: 0, totalRes: 0, life: 0, baseEnergyShield: 0,
                castOrAtkSpeed: 0, crit: 0, rarity: 0, affixCount: 4, witchScore: 0, out string staffReason);
            Assert.Equal(35.0, staffEx);
            Assert.Contains("+3 Skills", staffReason);

            // Scholar's Raiment with +49 Spirit + 60% Res -> 18.0 Ex
            double chestEx = Poe2AutoCraftingEngine.EvaluateBuiltInMetaArchetypeEx(
                itemClass: "Body Armour", baseName: "Scholar's Raiment", gemLevels: 0, staffMoreSpellDmgPct: 0,
                spirit: 49, moveSpeed: 0, totalRes: 60, life: 100, baseEnergyShield: 190,
                castOrAtkSpeed: 0, crit: 0, rarity: 0, affixCount: 5, witchScore: 0, out _);
            Assert.Equal(18.0, chestEx);

            // Early-league 25% MS + 65% Res Boots -> 12.0 Ex
            double bootsEx = Poe2AutoCraftingEngine.EvaluateBuiltInMetaArchetypeEx(
                itemClass: "Boots", baseName: "Elaborate Sandals", gemLevels: 0, staffMoreSpellDmgPct: 0,
                spirit: 0, moveSpeed: 25, totalRes: 65, life: 60, baseEnergyShield: 100,
                castOrAtkSpeed: 0, crit: 0, rarity: 0, affixCount: 4, witchScore: 0, out _);
            Assert.Equal(12.0, bootsEx);
        }

        [Fact]
        public void EngraveUncutGem_DespairPlan_UsesEfficiencyAndImpendingDoomInsteadOfCursedGround()
        {
            string root = SuiteTestHelpers.ResolveRepoRoot();
            string src = File.ReadAllText(Path.Combine(root, "ForbiddenRitesSuite", "ForbiddenRitesBot", "Task.EngraveUncutGem.cs"));
            int despairIdx = src.IndexOf("SkillName = \"Despair\"", StringComparison.Ordinal);
            Assert.True(despairIdx >= 0);
            int lineEnd = src.IndexOf('\n', despairIdx);
            string despairLine = src.Substring(despairIdx, (lineEnd > despairIdx ? lineEnd : src.Length) - despairIdx);

            Assert.DoesNotContain("Cursed Ground", despairLine);
            Assert.Contains("Efficiency I", despairLine);
            Assert.Contains("Impending Doom", despairLine);

            // Verify synced BuildProfiles\Witch_ED_Contagion_Lich_1_0.json includes explicit BuildGemPlan without Cursed Ground/Unearth
            string profileJson = File.ReadAllText(Path.Combine(root, "BuildProfiles", "Witch_ED_Contagion_Lich_1_0.json"));
            Assert.Contains("\"BuildGemPlan\"", profileJson);
            Assert.DoesNotContain("Cursed Ground", profileJson);
            Assert.DoesNotContain("\"Unearth\"", profileJson);
            Assert.Contains("\"Efficiency I\"", profileJson);
        }

        [Fact]
        public void Poe2AutoCraftingEngine_EvaluateAllClassMetaArchetypeEx_PricesMartialQuiverArmourAndJewellery()
        {
            // High-DPS Bow
            double bowEx = Poe2AutoCraftingEngine.EvaluateAllClassMetaArchetypeEx(
                itemClass: "Bow", baseName: "Dualstring Bow", gemLevels: 4, staffMoreSpellDmgPct: 0,
                spirit: 0, moveSpeed: 0, totalRes: 0, life: 0, baseEnergyShield: 0,
                castOrAtkSpeed: 16, crit: 0, rarity: 0, affixCount: 5, witchScore: 0,
                localPhysPct: 120, localFlatEle: 0, localAtkSpd: 16, localCritChance: 15,
                attackDmg: 0, flatSpellDmg: 0, baseArmour: 0, baseEvasion: 0, out string bowReason);
            Assert.True(bowEx >= 40.0, $"Expected >= 40 Ex for +4 Bow, got {bowEx}");
            Assert.Contains("+4 Martial", bowReason);

            // Meta Quiver (+2 Proj + AS + Crit)
            double quiverEx = Poe2AutoCraftingEngine.EvaluateAllClassMetaArchetypeEx(
                itemClass: "Quiver", baseName: "Feathered Quiver", gemLevels: 2, staffMoreSpellDmgPct: 0,
                spirit: 0, moveSpeed: 0, totalRes: 0, life: 60, baseEnergyShield: 0,
                castOrAtkSpeed: 12, crit: 24, rarity: 0, affixCount: 5, witchScore: 0,
                localPhysPct: 0, localFlatEle: 0, localAtkSpd: 0, localCritChance: 0,
                attackDmg: 30, flatSpellDmg: 0, baseArmour: 0, baseEvasion: 0, out string qReason);
            Assert.Equal(55.0, quiverEx);
            Assert.Contains("Quiver", qReason);

            // Early-map Evasion Chest
            double evChestEx = Poe2AutoCraftingEngine.EvaluateAllClassMetaArchetypeEx(
                itemClass: "Body Armour", baseName: "Falconer's Jacket", gemLevels: 0, staffMoreSpellDmgPct: 0,
                spirit: 0, moveSpeed: 0, totalRes: 55, life: 80, baseEnergyShield: 0,
                castOrAtkSpeed: 0, crit: 0, rarity: 0, affixCount: 4, witchScore: 0,
                localPhysPct: 0, localFlatEle: 0, localAtkSpd: 0, localCritChance: 0,
                attackDmg: 0, flatSpellDmg: 0, baseArmour: 0, baseEvasion: 850, out _);
            Assert.Equal(6.0, evChestEx);

            // Dynamic sale floors: 3 Ex (< Lv80), 10 Ex (>= Lv80)
            Assert.Equal(3.0, Poe2AutoCraftingEngine.GetDynamicMinSaleFloorEx(67));
            Assert.Equal(10.0, Poe2AutoCraftingEngine.GetDynamicMinSaleFloorEx(85));
            Assert.Equal(3.0, Poe2MarketAndMerchantEngine.GetDynamicMerchantMinExFloor(67));
            Assert.Equal(10.0, Poe2MarketAndMerchantEngine.GetDynamicMerchantMinExFloor(85));
        }

        [Fact]
        public void SelfSufficientEconomyPipeline_OrderNullSafetyAndTier3Gate_AreEnforced()
        {
            string root = SuiteTestHelpers.ResolveRepoRoot();
            string botDir = Path.Combine(root, "ForbiddenRitesSuite", "ForbiddenRitesBot");

            // 1. TownVendorAndStash: Free Doryani Identification runs BEFORE Ange MerchantUI
            string tvSrc = File.ReadAllText(Path.Combine(botDir, "Task.TownVendorAndStash.cs"));
            int idIdx = tvSrc.IndexOf("0b. FREE TOWN IDENTIFICATION FIRST", StringComparison.Ordinal);
            int angeIdx = tvSrc.IndexOf("0c. ANGE MERCHANT UI", StringComparison.Ordinal);
            Assert.True(idIdx > 0 && angeIdx > idIdx, $"Expected Free ID ({idIdx}) before Ange ({angeIdx}).");
            Assert.Contains("IsCrossBuildIdentifyCandidate", tvSrc);
            Assert.Contains("ResolveBestPublicPriceTab", tvSrc);

            // 2. Poe2AutoCraftingEngine: null-safe backpack fallback & Artificer sockName guard
            string craftSrc = File.ReadAllText(Path.Combine(botDir, "Poe2AutoCraftingEngine.cs"));
            Assert.Contains("Pre-Ange socket on '{sockName}'", craftSrc);
            Assert.Contains("GetDynamicMinSaleFloorEx", craftSrc);
            Assert.Contains("IsWeakSlotSelfUpgradeCraftCandidate", craftSrc);

            // 3. Poe2MarketAndMerchantEngine: Tier-3 proxy gated to >= 5 Ex & overflow queue wired
            string mktSrc = File.ReadAllText(Path.Combine(botDir, "Poe2MarketAndMerchantEngine.cs"));
            Assert.Contains("preQuote.ListedPriceEx >= 5.0", mktSrc);
            Assert.Contains("_overflowPublicTabKeys.Add(moveKey)", mktSrc);
            Assert.Contains("dueForMaintenance", mktSrc);
        }

        [Fact]
        public void Poe2MarketAndMerchantEngine_FlipMatchAndAngePlacement_GuardsMagicFalseMatchesAndUsesFastMove()
        {
            string root = SuiteTestHelpers.ResolveRepoRoot();
            string mktSrc = File.ReadAllText(Path.Combine(root, "ForbiddenRitesSuite", "ForbiddenRitesBot", "Poe2MarketAndMerchantEngine.cs"));

            // 1. TryGetFlipRelistEntry must reject Normal/Magic, require Status==PendingRelist, and NOT match bare BaseType
            int flipIdx = mktSrc.IndexOf("private static bool TryGetFlipRelistEntry", StringComparison.Ordinal);
            Assert.True(flipIdx > 0);
            string flipBlock = mktSrc.Substring(flipIdx, Math.Min(1400, mktSrc.Length - flipIdx));
            Assert.Contains("item.Rarity == Rarity.Normal || item.Rarity == Rarity.Magic", flipBlock);
            Assert.Contains("\"PendingRelist\"", flipBlock);
            Assert.DoesNotContain("string.Equals(e.BaseType, baseName", flipBlock);

            // 2. ProcessAngeMerchantUiAsync must guard TabNames bounds, try FastMove first, and guard cursor returns
            Assert.Contains("upperTabs?.TabNames != null && upperTabs.TabNames.Count > 1", mktSrc);
            Assert.Contains("settings.MerchantTabIndex < lowerTabs.TabNames.Count", mktSrc);
            Assert.Contains("var fmRes = mainCtrl.FastMove(moveLocalId);", mktSrc);
            Assert.Contains("Returning stray cursor item", mktSrc);
        }

        [Fact]
        public void Poe2MarketAndMerchantEngine_AngeCanonicalKeyAndPriorityQueue_PreventsFalseSalesAndStarvation()
        {
            string root = SuiteTestHelpers.ResolveRepoRoot();
            string mktSrc = File.ReadAllText(Path.Combine(root, "ForbiddenRitesSuite", "ForbiddenRitesBot", "Poe2MarketAndMerchantEngine.cs"));

            // Must use canonical fingerprint key (fpKey) instead of backpack moveKey for cache & listing ledger
            Assert.Contains("private static string GetCanonicalMerchantItemKey(Item item)", mktSrc);
            Assert.Contains("!TryGetCachedTier3Price(fpKey, out _)", mktSrc);
            Assert.Contains("ListedItemTimestampsUtc[fpKey] = DateTime.UtcNow;", mktSrc);
            Assert.Contains("ItemRepriceStageByKey[fpKey] = 0;", mktSrc);
            Assert.Contains("ActiveMerchantListingMeta[fpKey] = new ActiveMerchantListingRecord", mktSrc);
            Assert.DoesNotContain("TryGetCachedTier3Price(moveKey,", mktSrc);
            Assert.DoesNotContain("ActiveMerchantListingMeta[moveKey]", mktSrc);

            // Both backpack intake and existing shop items must prioritize highest-value items first for Tier-3 budget
            Assert.Contains(".OrderByDescending(i => ComputeMerchantPrice(i, settings)?.ListedPriceEx ?? 0.0)", mktSrc);
            Assert.Contains(".OrderByDescending(m => ComputeMerchantPrice(m, settings)?.ListedPriceEx ?? 0.0)", mktSrc);
        }

        [Fact]
        public void CraftPlans_CoW10PlansAndMixedCorpusCeilingResolution_AreValid()
        {
            string root = SuiteTestHelpers.ResolveRepoRoot();
            string plansDir = Path.Combine(root, "DPB2_Live", "Plugins", "ForbiddenRitesBot", "CraftPlans");
            string weightsPath = Path.Combine(root, ".agents", "skills", "poe2-crafting-agent", "data", "poe2_mod_weights_82.json");

            Assert.True(File.Exists(weightsPath), $"Expected mod weights corpus at '{weightsPath}'.");
            var weightsRoot = JObject.Parse(File.ReadAllText(weightsPath));
            var corporaObj = (weightsRoot["corpora"] as JObject) ?? weightsRoot;

            string[] planFiles = Directory.GetFiles(plansDir, "CoW_1_0_*.json")
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            Assert.True(planFiles.Length >= 8, $"Expected >= 8 active CoW_1_0_*.json CraftPlans, found {planFiles.Length}.");

            foreach (string file in planFiles)
            {
                string json = File.ReadAllText(file);
                var plan = Poe2AutoCraftingEngine.ParseCraftPlanJson(json);
                Assert.NotNull(plan);
                Assert.Equal("crafter-trade.craft-plan", plan.Schema);
                Assert.True(plan.Enabled, $"{Path.GetFileName(file)} must be enabled.");
                Assert.Equal("poe2", plan.GameEdition);
                Assert.False(plan.AllowTier3Currency, $"{Path.GetFileName(file)} must default allowTier3Currency=false.");
                Assert.NotNull(corporaObj[plan.Corpus]);
                Assert.NotEmpty(plan.DesiredMods);
                Assert.NotEmpty(plan.BaseTypes);

                Assert.True(Poe2AutoCraftingEngine.ResolveCorpusAndOrbCeilingForItem(
                    string.Empty,
                    plan.BaseTypes[0],
                    plan,
                    out string effectiveCorpus,
                    out OrbQualityTier tier,
                    out int safeMinLevel),
                    $"{Path.GetFileName(file)} failed ResolveCorpusAndOrbCeilingForItem for '{plan.BaseTypes[0]}'.");
                Assert.NotNull(corporaObj[effectiveCorpus]);

                var odds = Poe2AutoCraftingEngine.ComputeExactOrbHitOdds(
                    effectiveCorpus,
                    plan.MinItemLevel,
                    OrbFamily.Augmentation,
                    tier,
                    sideFilter: null,
                    matchSubstring: plan.DesiredMods[0]);
                Assert.True(odds.HitProbability > 0.0,
                    $"{Path.GetFileName(file)} corpus '{effectiveCorpus}' had 0% hit odds for '{plan.DesiredMods[0]}' at iLvl {plan.MinItemLevel} ({tier}, minFloor={safeMinLevel}).");

                if (string.Equals(plan.PlanName, "CoW_1_0_SceptresAndFoci", StringComparison.OrdinalIgnoreCase))
                {
                    Assert.Equal("Foci", effectiveCorpus);
                    Assert.Equal(OrbQualityTier.Normal, tier);
                    Assert.Equal(0, safeMinLevel);

                    Assert.True(Poe2AutoCraftingEngine.ResolveCorpusAndOrbCeilingForItem(
                        "Sceptre", "Omen Sceptre", plan, out string mixedSceptreCorpus, out var mixedSceptreTier, out int mixedSceptreFloor));
                    Assert.Equal("Sceptres", mixedSceptreCorpus);
                    Assert.Equal(OrbQualityTier.Greater, mixedSceptreTier);
                    Assert.Equal(44, mixedSceptreFloor);
                }
            }

            // Mixed-corpus item resolution & orb ceiling validation
            Assert.True(Poe2AutoCraftingEngine.ResolveCorpusAndOrbCeilingForItem("Focus", "Antler Focus", null, out string focusCorpus, out var focusTier, out int focusFloor));
            Assert.Equal("Foci", focusCorpus);
            Assert.Equal(OrbQualityTier.Normal, focusTier);
            Assert.Equal(0, focusFloor);

            Assert.True(Poe2AutoCraftingEngine.ResolveCorpusAndOrbCeilingForItem("Sceptre", "Omen Sceptre", null, out string sceptreCorpus, out var sceptreTier, out int sceptreFloor));
            Assert.Equal("Sceptres", sceptreCorpus);
            Assert.Equal(OrbQualityTier.Greater, sceptreTier);
            Assert.Equal(44, sceptreFloor);

            Assert.True(Poe2AutoCraftingEngine.ResolveCorpusAndOrbCeilingForItem("Jewel", "Sapphire", null, out string sapCorpus, out var sapTier, out int sapFloor));
            Assert.Equal("Sapphire", sapCorpus);
            Assert.Equal(OrbQualityTier.Normal, sapTier);
            Assert.Equal(0, sapFloor);

            Assert.True(Poe2AutoCraftingEngine.ResolveCorpusAndOrbCeilingForItem("Jewel", "Time-Lost Sapphire", null, out string tlSapCorpus, out var tlSapTier, out int tlSapFloor));
            Assert.Equal("Time-Lost_Sapphire", tlSapCorpus);
            Assert.Equal(OrbQualityTier.Normal, tlSapTier);
            Assert.Equal(0, tlSapFloor);

            Assert.True(Poe2AutoCraftingEngine.ResolveCorpusAndOrbCeilingForItem("Boots", "Sekhema Sandals", null, out string bootsCorpus, out var bootsTier, out _, baseArmour: 0, baseEvasion: 0, baseEnergyShield: 120));
            Assert.Equal("Boots_int", bootsCorpus);
            Assert.Equal(OrbQualityTier.Greater, bootsTier);

            Assert.True(Poe2AutoCraftingEngine.ResolveCorpusAndOrbCeilingForItem("Wand", "Withered Wand", null, out string wandCorpus, out var wandTier, out _));
            Assert.Equal("Wands", wandCorpus);
            Assert.Equal(OrbQualityTier.Greater, wandTier);
        }

        [Fact]
        public void Poe2AutoCraftingEngine_Tier3ProtectionEvN90GateAndPerPlanTelemetry_WorkDeterministically()
        {
            Assert.True(Poe2AutoCraftingEngine.IsTier3ProtectedCurrency("Perfect Orb of Augmentation"));
            Assert.True(Poe2AutoCraftingEngine.IsTier3ProtectedCurrency("Perfect Exalted Orb"));
            Assert.True(Poe2AutoCraftingEngine.IsTier3ProtectedCurrency("Omen of Whittling"));
            Assert.True(Poe2AutoCraftingEngine.IsTier3ProtectedCurrency("Omen of Light"));
            Assert.True(Poe2AutoCraftingEngine.IsTier3ProtectedCurrency("Fracturing Orb"));
            Assert.False(Poe2AutoCraftingEngine.IsTier3ProtectedCurrency("Greater Orb of Augmentation"));
            Assert.False(Poe2AutoCraftingEngine.IsTier3ProtectedCurrency("Greater Exalted Orb"));

            var s = ForbiddenRitesSettings.Instance;
            bool prevAutoCraft = s.EnableAutoCrafting;
            bool prevTier3 = s.EnableTier3ProfitPlanHighCurrency;
            int prevFrac = s.MaxCraftBankrollFractionPercent;
            int prevReserve = s.MinExaltReserveForTier2Crafting;

            Poe2AutoCraftingEngine.ResetTelemetryForTesting();
            try
            {
                s.EnableAutoCrafting = true;
                s.MinExaltReserveForTier2Crafting = 50;
                s.MaxCraftBankrollFractionPercent = 20;

                var bankroll = new BotBankroll { ExaltedOrbs = 1000, Gold = 100000, StashScanned = true };
                var plan = new TradeCraftPlanImport
                {
                    PlanName = "TestTier3Plan",
                    AllowTier3Currency = true,
                    EstimatedCraftCostEx = 100.0,
                    ExpectedSellEx = 150.0,
                    TargetExpectedProfitRatio = 1.25
                };

                // 1. Settings flag off -> blocked
                s.EnableTier3ProfitPlanHighCurrency = false;
                Assert.False(Poe2AutoCraftingEngine.CanSpendTier3Currency(s, bankroll, plan, 150.0, 20.0, 5, out _));

                // 2. Plan flag off -> blocked
                s.EnableTier3ProfitPlanHighCurrency = true;
                plan.AllowTier3Currency = false;
                Assert.False(Poe2AutoCraftingEngine.CanSpendTier3Currency(s, bankroll, plan, 150.0, 20.0, 5, out _));

                // 3. EV < 1.25x -> blocked
                plan.AllowTier3Currency = true;
                Assert.False(Poe2AutoCraftingEngine.CanSpendTier3Currency(s, bankroll, plan, 120.0, 20.0, 5, out _));

                // 4. N_90% * unitOrbCostEx > 20% of 1000 Ex (200 Ex) -> blocked (10 * 25 = 250 > 200)
                Assert.False(Poe2AutoCraftingEngine.CanSpendTier3Currency(s, bankroll, plan, 150.0, 25.0, 10, out _));

                // 5. True Tier-3 orbMeanCostEx overrides stale low plan.EstimatedCraftCostEx (8.6 Ex vs 84*18/2.302585 = ~656.7 Ex -> 220 < 1.25x -> rejected)
                var generousBankroll = new BotBankroll { ExaltedOrbs = 10000, Gold = 100000, StashScanned = true };
                var lowEstimatePlan = new TradeCraftPlanImport
                {
                    PlanName = "LowEstimateTier3Plan",
                    AllowTier3Currency = true,
                    EstimatedCraftCostEx = 8.6,
                    ExpectedSellEx = 220.0,
                    TargetExpectedProfitRatio = 1.25
                };
                Assert.False(Poe2AutoCraftingEngine.CanSpendTier3Currency(
                    s, generousBankroll, lowEstimatePlan, expectedSaleEx: 220.0, unitOrbCostEx: 84.0, attempts90Pct: 18, out string lowEvReason));
                Assert.Contains("expected craft cost", lowEvReason);

                // 6. All gates pass (5 * 20 = 100 <= 200, EV 150/100 = 1.5x >= 1.25x) -> approved
                Assert.True(Poe2AutoCraftingEngine.CanSpendTier3Currency(s, bankroll, plan, 150.0, 20.0, 5, out _));

                // Per-PlanName Telemetry tracking
                double expectedUnitCost = Poe2AutoCraftingEngine.GetCurrencyExaltRate("Greater Orb of Augmentation", 0.25);
                Poe2AutoCraftingEngine.RecordCraftSpend("Greater Orb of Augmentation", "Try 1", "PlanAlpha");
                Poe2AutoCraftingEngine.RecordCraftSpend("Greater Orb of Augmentation", "Try 2", "PlanAlpha");
                Poe2AutoCraftingEngine.RecordCraftPromotionSuccess("PlanAlpha");
                Poe2AutoCraftingEngine.RecordCraftProfitStopHit("PlanAlpha", 120.0, "ProfitStop hit");

                var snap = Poe2AutoCraftingEngine.GetTelemetrySnapshot();
                Assert.True(snap.PerPlanStats.TryGetValue("PlanAlpha", out var stats));
                Assert.Equal(2, stats.Attempts);
                Assert.Equal(1, stats.PromotionSuccesses);
                Assert.Equal(1, stats.ProfitStopHits);
                Assert.Equal(expectedUnitCost * 2.0, stats.TotalSpentEx, 2);
                Assert.Equal(120.0, stats.TotalCraftedValueEx, 2);
                Assert.Equal(50.0, stats.HitRatePct, 2);
                Assert.True(stats.RoiPct > 1000.0);
            }
            finally
            {
                s.EnableAutoCrafting = prevAutoCraft;
                s.EnableTier3ProfitPlanHighCurrency = prevTier3;
                s.MaxCraftBankrollFractionPercent = prevFrac;
                s.MinExaltReserveForTier2Crafting = prevReserve;
                Poe2AutoCraftingEngine.ResetTelemetryForTesting();
            }
        }

        [Fact]
        public void Poe2MarketAndMerchantEngine_AngeEarningsDeltaPersistenceEvictionTtlAndChaosLadder_WorkDeterministically()
        {
            // 1. ComputeEarningsCollectionDeltaEx
            var beforeByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["Exalted Orb"] = 45,
                ["Chaos Orb"] = 4,
                ["Divine Orb"] = 2,
                ["Mystery Unknown Token"] = 10
            };
            var afterByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["Exalted Orb"] = 20,
                ["Chaos Orb"] = 1,
                ["Divine Orb"] = 1,
                ["Mystery Unknown Token"] = 0
            };
            double unknownOnly = Poe2MarketAndMerchantEngine.ComputeEarningsCollectionDeltaEx(
                new Dictionary<string, int> { ["Mystery Unknown Token"] = 3 },
                new Dictionary<string, int>());
            Assert.Equal(0.0, unknownOnly);

            double deltaEx = Poe2MarketAndMerchantEngine.ComputeEarningsCollectionDeltaEx(
                beforeByName,
                afterByName,
                name => name switch
                {
                    "Exalted Orb" => 1.0,
                    "Chaos Orb" => 16.5,
                    "Divine Orb" => 375.0,
                    _ => 0.0
                });
            // (45-20)*1 + (4-1)*16.5 + (2-1)*375 = 25 + 49.5 + 375 = 449.5
            Assert.Equal(449.5, deltaEx, 3);

            // 2. BotLearnerService persistence for AngeEarningsCollectedEx & ActiveMerchantListings
            string tempDir = Path.Combine(Path.GetTempPath(), "AngeLearnerTest_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            try
            {
                BotLearnerService.Initialize(tempDir);
                BotLearnerService.RecordAngeEarningsCollected(42.5);
                BotLearnerService.RecordAngeEarningsCollected(7.5);
                var tsIn = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase)
                {
                    ["fp-key-1"] = new DateTime(2026, 12, 28, 1, 0, 0, DateTimeKind.Utc)
                };
                var stIn = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                {
                    ["fp-key-1"] = 1
                };
                var activeIn = new Dictionary<string, ActiveMerchantListingEntry>(StringComparer.OrdinalIgnoreCase)
                {
                    ["fp-key-1"] = new ActiveMerchantListingEntry
                    {
                        Category = "Rare_Gear",
                        UndercutPercent = 15,
                        ListedPriceEx = 85.0,
                        FirstListedUtc = new DateTime(2026, 12, 28, 1, 0, 0, DateTimeKind.Utc)
                    }
                };
                BotLearnerService.SaveListedMerchantState(tsIn, stIn, activeIn);
                BotLearnerService.FlushToDisk();

                BotLearnerService.LoadFromDisk();
                BotLearnerService.LoadListedMerchantState(out var tsOut, out var stOut, out var activeOut);
                Assert.Equal(50.0, BotLearnerService.GetAngeEarningsCollectedEx(), 3);
                Assert.True(tsOut.ContainsKey("fp-key-1"));
                Assert.Equal(1, stOut["fp-key-1"]);
                Assert.True(activeOut.TryGetValue("fp-key-1", out var loadedEntry));
                Assert.Equal(85.0, loadedEntry.ListedPriceEx, 2);
            }
            finally
            {
                try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
            }

            // 3. Dead-stock eviction rules
            var listings = new[]
            {
                new MerchantListingCandidate { LocalId = 1, Key = "jackpot", ListedPriceEx = 400.0, DecayStage = 4, MinutesUnsold = 2000, IsJackpotHold = true },
                new MerchantListingCandidate { LocalId = 2, Key = "highval", ListedPriceEx = 35.0, DecayStage = 3, MinutesUnsold = 500, IsJackpotHold = false },
                new MerchantListingCandidate { LocalId = 3, Key = "stale-mid", ListedPriceEx = 10.0, DecayStage = 2, MinutesUnsold = 180, IsJackpotHold = false },
                new MerchantListingCandidate { LocalId = 4, Key = "dead-cheap", ListedPriceEx = 4.0, DecayStage = 4, MinutesUnsold = 400, IsJackpotHold = false }
            };
            var incomingSpaceEvict = Poe2MarketAndMerchantEngine.SelectDeadStockItemForEviction(listings, incomingItemPriceEx: 40.0, requireSpaceForIncoming: true);
            Assert.NotNull(incomingSpaceEvict);
            Assert.Equal(4, incomingSpaceEvict.LocalId);

            // Never evict JackpotHold or >= 30 Ex even when no cheaper stock exists
            var protectedOnly = new[] { listings[0], listings[1] };
            Assert.Null(Poe2MarketAndMerchantEngine.SelectDeadStockItemForEviction(protectedOnly, incomingItemPriceEx: 100.0, requireSpaceForIncoming: true));
            Assert.Null(Poe2MarketAndMerchantEngine.SelectDeadStockItemForEviction(protectedOnly, incomingItemPriceEx: 0.0, requireSpaceForIncoming: false));

            // Proactive eviction for >= 1440m unsold even if DecayStage < 4
            var oldUnsold = new[]
            {
                new MerchantListingCandidate { LocalId = 5, Key = "old-24h", ListedPriceEx = 12.0, DecayStage = 2, MinutesUnsold = 1440.0, IsJackpotHold = false }
            };
            var proactive = Poe2MarketAndMerchantEngine.SelectDeadStockItemForEviction(oldUnsold, incomingItemPriceEx: 0.0, requireSpaceForIncoming: false);
            Assert.NotNull(proactive);
            Assert.Equal(5, proactive.LocalId);

            // 4. Tier-3 cache TTLs & visit budget priority reserve
            Assert.Equal(30.0, Poe2MarketAndMerchantEngine.GetTier3CacheTtlMinutes(new Tier3PriceCheckResult { Success = true, ListingCount = 4 }));
            Assert.Equal(15.0, Poe2MarketAndMerchantEngine.GetTier3CacheTtlMinutes(new Tier3PriceCheckResult { Success = true, ListingCount = 0 }));
            Assert.Equal(5.0, Poe2MarketAndMerchantEngine.GetTier3CacheTtlMinutes(new Tier3PriceCheckResult { Success = false, ListingCount = 0 }));

            int generalUsed = 0;
            int priorityUsed = 0;
            Assert.True(Poe2MarketAndMerchantEngine.TryConsumeTier3VisitBudget(false, ref generalUsed, ref priorityUsed));
            Assert.True(Poe2MarketAndMerchantEngine.TryConsumeTier3VisitBudget(false, ref generalUsed, ref priorityUsed));
            Assert.True(Poe2MarketAndMerchantEngine.TryConsumeTier3VisitBudget(false, ref generalUsed, ref priorityUsed));
            Assert.False(Poe2MarketAndMerchantEngine.TryConsumeTier3VisitBudget(false, ref generalUsed, ref priorityUsed));
            Assert.True(Poe2MarketAndMerchantEngine.TryConsumeTier3VisitBudget(true, ref generalUsed, ref priorityUsed));
            Assert.True(Poe2MarketAndMerchantEngine.TryConsumeTier3VisitBudget(true, ref generalUsed, ref priorityUsed));
            Assert.False(Poe2MarketAndMerchantEngine.TryConsumeTier3VisitBudget(true, ref generalUsed, ref priorityUsed));

            // 5. Optional 11-param Chaos denomination vs 9-param Exalted default
            var chaosOptIn = Poe2MarketAndMerchantEngine.ApplyDecayLadderAndJackpotHold(
                initialTargetEx: 66.0, exaltsPerDivine: 375.0, chaosToExalt: 16.5,
                minutesUnsold: 0, isFlipItem: false, flipBoughtPriceEx: 0, flipMinProfitEx: 0,
                enableDecayLadder: true, repriceIntervalMinutes: 30,
                listMidTierInChaos: true, listInChaosThreshold: 2);
            Assert.Equal(LokiPoe.InGameState.PriceCurrencyEnum.ChaosOrb, chaosOptIn.Currency);
            Assert.Equal(4, chaosOptIn.Quantity);

            var legacyExalt = Poe2MarketAndMerchantEngine.ApplyDecayLadderAndJackpotHold(
                initialTargetEx: 66.0, exaltsPerDivine: 375.0, chaosToExalt: 16.5,
                minutesUnsold: 0, isFlipItem: false, flipBoughtPriceEx: 0, flipMinProfitEx: 0,
                enableDecayLadder: true, repriceIntervalMinutes: 30);
            Assert.Equal(LokiPoe.InGameState.PriceCurrencyEnum.ExaltedOrb, legacyExalt.Currency);
            Assert.Equal(66, legacyExalt.Quantity);

            // 6. ShouldMarkEarningsCheckedAfterClaim prevents infinite Earnings loop on 0 delta
            Assert.False(Poe2MarketAndMerchantEngine.ShouldMarkEarningsCheckedAfterClaim(collectedEx: 5.0, zeroDeltaAttemptCount: 1));
            Assert.False(Poe2MarketAndMerchantEngine.ShouldMarkEarningsCheckedAfterClaim(collectedEx: 0.0, zeroDeltaAttemptCount: 0));
            Assert.True(Poe2MarketAndMerchantEngine.ShouldMarkEarningsCheckedAfterClaim(collectedEx: 0.0, zeroDeltaAttemptCount: 1));
        }

        [Fact]
        public void Poe2BulkLiquidationService_SurplusReservesTreasuryPreservationAndSurplusTablets_WorkDeterministically()
        {
            Poe2BulkLiquidationService.ResetCooldownForTests();
            Poe2MarketAndMerchantEngine.ClearSurplusTabletsForAnge();
            try
            {
                // 1. Bulk currency surplus evaluation
                var stock = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Greater Essence of Sorcery"] = 15, // reserve 10 -> 5 surplus * 2.0 = 10 Ex
                    ["Liquid Despair"] = 8,              // reserve 6  -> 2 surplus * 4.0 = 8 Ex
                    ["Flesh Catalyst"] = 25,             // reserve 20 -> 5 surplus * 1.5 = 7.5 Ex
                    ["Greater Iron Rune"] = 12,          // reserve 10 -> 2 surplus * 3.0 = 6 Ex
                    ["Greater Essence of Battle"] = 12,  // reserve 10 -> 2 surplus * 1.0 = 2 Ex (< 5 Ex skip)
                    ["Omen of Light"] = 5,               // protected
                    ["Fracturing Orb"] = 3,              // protected
                    ["Divine Orb"] = 5                   // protected
                };
                double Rate(string name) => name switch
                {
                    "Greater Essence of Sorcery" => 2.0,
                    "Liquid Despair" => 4.0,
                    "Flesh Catalyst" => 1.5,
                    "Greater Iron Rune" => 3.0,
                    "Greater Essence of Battle" => 1.0,
                    "Omen of Light" => 6835.0,
                    "Fracturing Orb" => 1292.0,
                    "Divine Orb" => 375.0,
                    _ => 0.0
                };

                int count = Poe2BulkLiquidationService.EvaluateBulkCurrencySurplus(
                    stock, Rate, goldAvailable: 200000, goldReserveFloor: 30000, activeOrPendingExchangeOrders: 0, out var bulkOrders);
                Assert.Equal(4, count);
                Assert.All(bulkOrders, o =>
                {
                    Assert.Equal("BulkLiquidation", o.OrderKind);
                    Assert.StartsWith("[BULK]", o.StatusMessage);
                    Assert.Equal("Exalted Orb", o.WantCurrency);
                });
                Assert.DoesNotContain(bulkOrders, o => o.HaveCurrency.Contains("Omen", StringComparison.OrdinalIgnoreCase) ||
                                                        o.HaveCurrency.Contains("Fracturing", StringComparison.OrdinalIgnoreCase) ||
                                                        o.HaveCurrency.Contains("Divine", StringComparison.OrdinalIgnoreCase) ||
                                                        o.HaveCurrency.Contains("Battle", StringComparison.OrdinalIgnoreCase));

                // Gold floor & >= 8 order cap enforcement
                Assert.Equal(0, Poe2BulkLiquidationService.EvaluateBulkCurrencySurplus(
                    stock, Rate, goldAvailable: 30100, goldReserveFloor: 30000, activeOrPendingExchangeOrders: 0, out _));
                Assert.Equal(0, Poe2BulkLiquidationService.EvaluateBulkCurrencySurplus(
                    stock, Rate, goldAvailable: 200000, goldReserveFloor: 30000, activeOrPendingExchangeOrders: 8, out _));

                // 2. Exalt-to-Divine Treasury Preservation
                var belowReserve = new BotBankroll { ExaltedOrbs = 600, Gold = 200000 };
                Assert.False(Poe2BulkLiquidationService.TryBuildTreasuryPreservationOrder(
                    belowReserve, divToExRate: 375.0, goldReserveFloor: 30000, maxBankrollPct: 25, activeOrPendingExchangeOrders: 0, out _, out _));

                var lowGold = new BotBankroll { ExaltedOrbs = 1600, Gold = 30500 };
                Assert.False(Poe2BulkLiquidationService.TryBuildTreasuryPreservationOrder(
                    lowGold, divToExRate: 375.0, goldReserveFloor: 30000, maxBankrollPct: 25, activeOrPendingExchangeOrders: 0, out _, out _));

                var healthy = new BotBankroll { ExaltedOrbs = 1600, Gold = 200000 };
                Assert.True(Poe2BulkLiquidationService.TryBuildTreasuryPreservationOrder(
                    healthy, divToExRate: 375.0, goldReserveFloor: 30000, maxBankrollPct: 25, activeOrPendingExchangeOrders: 0, out var treasuryOrder, out _));
                Assert.NotNull(treasuryOrder);
                Assert.Equal("TreasuryRotation", treasuryOrder.OrderKind);
                Assert.Equal("Exalted Orb", treasuryOrder.HaveCurrency);
                Assert.Equal("Divine Orb", treasuryOrder.WantCurrency);
                Assert.Equal(1, treasuryOrder.WantQuantity);
                Assert.Equal(375, treasuryOrder.HaveQuantity);

                // 3. Surplus Tablet Ange routing & tagging
                Assert.True(Poe2BulkLiquidationService.ShouldRouteSurplusTabletToAnge("Breach", countForKey: 45, estimatedValueEx: 12.0, alreadyFailedMove: false));
                Assert.False(Poe2BulkLiquidationService.ShouldRouteSurplusTabletToAnge("Breach", countForKey: 40, estimatedValueEx: 12.0, alreadyFailedMove: false));
                Assert.False(Poe2BulkLiquidationService.ShouldRouteSurplusTabletToAnge("Breach", countForKey: 45, estimatedValueEx: 4.0, alreadyFailedMove: false));
                Assert.False(Poe2BulkLiquidationService.ShouldRouteSurplusTabletToAnge("Breach", countForKey: 45, estimatedValueEx: 12.0, alreadyFailedMove: true));

                Assert.True(Poe2MarketAndMerchantEngine.MarkSurplusTabletForAnge(98765));
                Assert.False(Poe2MarketAndMerchantEngine.MarkSurplusTabletForAnge(98765));
                Assert.False(Poe2MarketAndMerchantEngine.IsSurplusTabletForAnge(null));
                Poe2MarketAndMerchantEngine.ClearSurplusTabletsForAnge();
                Assert.True(Poe2MarketAndMerchantEngine.MarkSurplusTabletForAnge(98765));

                // 4. MarketBridgeService OrderKind inference, single-pending TreasuryRotation dedup & LiveCharacterSnapshot.ActiveExchangeOrderCount
                var botSnap = new ForbiddenRitesSuite.Bot.LiveCharacterSnapshot { ActiveExchangeOrderCount = 3 };
                Assert.Equal(3, botSnap.ActiveExchangeOrderCount);

                var inferredTreasury = new CurrencyArbitrageOrder
                {
                    OrderId = "test-treasury-1-" + Guid.NewGuid().ToString("N"),
                    HaveCurrency = "Exalted Orb",
                    WantCurrency = "Divine Orb",
                    HaveQuantity = 375,
                    WantQuantity = 1,
                    GoldFee = 800,
                    OrderKind = "Arbitrage",
                    StatusMessage = "[TREASURY] Exalted -> Divine Preservation"
                };
                var dupTreasury = new CurrencyArbitrageOrder
                {
                    OrderId = "test-treasury-2-" + Guid.NewGuid().ToString("N"),
                    HaveCurrency = "Exalted Orb",
                    WantCurrency = "Divine Orb",
                    HaveQuantity = 750,
                    WantQuantity = 2,
                    GoldFee = 1600,
                    OrderKind = string.Empty,
                    StatusMessage = "[TREASURY] Second Preservation"
                };
                var inferredBulk = new CurrencyArbitrageOrder
                {
                    OrderId = "test-bulk-1-" + Guid.NewGuid().ToString("N"),
                    HaveCurrency = "Greater Essence of Sorcery",
                    WantCurrency = "Exalted Orb",
                    HaveQuantity = 5,
                    WantQuantity = 10,
                    GoldFee = 1200,
                    OrderKind = "Arbitrage",
                    StatusMessage = "[BULK] Liquidate 5x Greater Essence of Sorcery -> 10 Ex"
                };

                try
                {
                    Assert.True(MarketBridgeService.TryQueueArbitrageOrder(inferredTreasury, out _));
                    Assert.Equal("TreasuryRotation", inferredTreasury.OrderKind);

                    Assert.False(MarketBridgeService.TryQueueArbitrageOrder(dupTreasury, out string dupReason));
                    Assert.Contains("TreasuryRotation", dupReason);

                    Assert.True(MarketBridgeService.TryQueueArbitrageOrder(inferredBulk, out _));
                    Assert.Equal("BulkLiquidation", inferredBulk.OrderKind);
                }
                finally
                {
                    MarketBridgeService.UpdateArbitrageOrderStatus(inferredTreasury.OrderId, "Completed", "Test cleanup");
                    MarketBridgeService.UpdateArbitrageOrderStatus(inferredBulk.OrderId, "Completed", "Test cleanup");
                }
            }
            finally
            {
                Poe2BulkLiquidationService.ResetCooldownForTests();
                Poe2MarketAndMerchantEngine.ClearSurplusTabletsForAnge();
            }
        }

        [Fact]
        public void CurrencyExchangeMarketApiAdapter_EnforcesLimitsCollectibilityAndNoRetryOnUncertain()
        {
            CurrencyExchangeMarketApiAdapter.ClearStateForTests();

            // Quantity validation (1..999,999 raw, <= 65,000 reduced)
            Assert.True(CurrencyExchangeMarketApiAdapter.ValidateOrderQuantities(1, 375, out _));
            Assert.True(CurrencyExchangeMarketApiAdapter.ValidateOrderQuantities(200, 75000, out _)); // reduces to 1:375
            Assert.False(CurrencyExchangeMarketApiAdapter.ValidateOrderQuantities(0, 10, out _));
            Assert.False(CurrencyExchangeMarketApiAdapter.ValidateOrderQuantities(1, 65001, out _));
            Assert.False(CurrencyExchangeMarketApiAdapter.ValidateOrderQuantities(1_000_000, 1, out _));

            // Collection allowed ONLY when no longer Listed
            Assert.False(CurrencyExchangeMarketApiAdapter.IsOrderCollectibleWantedSide(
                DreamPoeBot.Loki.Game.ETrade.CurrencyExchangeOrderStatus.Listed, 10));
            Assert.True(CurrencyExchangeMarketApiAdapter.IsOrderCollectibleWantedSide(
                DreamPoeBot.Loki.Game.ETrade.CurrencyExchangeOrderStatus.Complete, 10));
            Assert.True(CurrencyExchangeMarketApiAdapter.IsOrderCollectibleWantedSide(
                DreamPoeBot.Loki.Game.ETrade.CurrencyExchangeOrderStatus.Partial, 5));
            Assert.True(CurrencyExchangeMarketApiAdapter.IsOrderCollectibleWantedSide(
                DreamPoeBot.Loki.Game.ETrade.CurrencyExchangeOrderStatus.Cancelled, 5));
            Assert.False(CurrencyExchangeMarketApiAdapter.IsOrderCollectibleWantedSide(
                DreamPoeBot.Loki.Game.ETrade.CurrencyExchangeOrderStatus.Complete, 0));

            // Command outcome classification: never retry uncertain orders
            Assert.Equal((true, false), CurrencyExchangeMarketApiAdapter.ClassifyCommandOutcome(
                DreamPoeBot.Loki.Game.ETrade.CurrencyExchangeCommandStatus.ExpectedStateObserved, true));
            Assert.Equal((false, false), CurrencyExchangeMarketApiAdapter.ClassifyCommandOutcome(
                DreamPoeBot.Loki.Game.ETrade.CurrencyExchangeCommandStatus.NotDispatched, false));
            Assert.Equal((false, true), CurrencyExchangeMarketApiAdapter.ClassifyCommandOutcome(
                DreamPoeBot.Loki.Game.ETrade.CurrencyExchangeCommandStatus.NotConfirmed, true));
            Assert.Equal((false, true), CurrencyExchangeMarketApiAdapter.ClassifyCommandOutcome(
                DreamPoeBot.Loki.Game.ETrade.CurrencyExchangeCommandStatus.Dispatched, null));

            // Uncertain order latching
            Assert.False(CurrencyExchangeMarketApiAdapter.IsOrderMarkedUncertain("ORD-1"));
            CurrencyExchangeMarketApiAdapter.MarkOrderUncertain("ORD-1");
            Assert.True(CurrencyExchangeMarketApiAdapter.IsOrderMarkedUncertain("ORD-1"));

            // Currency slug normalization (data.aurecueil.uk -> Dat.BaseItemTypeDat canonical names)
            Assert.Equal("Vaal Orb", CurrencyExchangeMarketApiAdapter.NormalizeCurrencyName("vaal"));
            Assert.Equal("Exalted Orb", CurrencyExchangeMarketApiAdapter.NormalizeCurrencyName("exalted"));
            Assert.Equal("Divine Orb", CurrencyExchangeMarketApiAdapter.NormalizeCurrencyName("divine"));
            Assert.Equal("Chaos Orb", CurrencyExchangeMarketApiAdapter.NormalizeCurrencyName("chaos"));
            Assert.Equal("Greater Regal Orb", CurrencyExchangeMarketApiAdapter.NormalizeCurrencyName("greater-regal-orb"));
            Assert.Equal("Orb of Alchemy", CurrencyExchangeMarketApiAdapter.NormalizeCurrencyName("alch"));
            Assert.Equal("Artificer's Orb", CurrencyExchangeMarketApiAdapter.NormalizeCurrencyName("artificers"));
            CurrencyExchangeMarketApiAdapter.ClearStateForTests();
        }
    }
}
