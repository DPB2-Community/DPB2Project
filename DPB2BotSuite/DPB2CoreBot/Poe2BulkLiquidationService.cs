using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using DreamPoeBot.Loki.Bot;
using DreamPoeBot.Loki.Common;
using DreamPoeBot.Loki.Coroutine;
using DreamPoeBot.Loki.Game;
using DreamPoeBot.Loki.Game.GameData;
using DreamPoeBot.Loki.Game.NativeWrappers;
using DreamPoeBot.Loki.Game.Objects;
using log4net;

namespace DPB2BotSuite.Bot
{
    /// <summary>
    /// Milestone C2: Hideout Bulk Surplus Liquidation (Essences, Liquid/Distilled Emotions, Catalysts,
    /// non-Lesser Runes/Soul Cores, and over-cap Precursor Tablets) + Exalt-to-Divine Treasury Preservation.
    /// Exposes pure static evaluation helpers for offline unit testing alongside the live Stash-open runner.
    /// </summary>
    public static class Poe2BulkLiquidationService
    {
        private static readonly ILog Log = Logger.GetLoggerInstanceForType();
        private static readonly Stopwatch _liquidationCooldownSw = new Stopwatch();
        private static readonly HashSet<int> _failedBulkTabletStashIds = new HashSet<int>();

        public const int MinEssenceStockReserve = 10;
        public const int MinEmotionStockReserve = 6;
        public const int MinCatalystStockReserve = 20;
        public const int MinUsableRuneStockReserve = 10;
        public const int MaxTabletStockPerType = TabletManager.MaxPerTabletType;
        public const int MaxTotalExchangeOrdersCap = 10;
        public const int SafeExchangeOrderCeiling = 8;
        public const int MinGoldReserveFloor = 30000;
        public const int WorkingExaltReserve = 250;
        public const double MinBulkBatchValueEx = 5.0;
        public const double MaxGoldPerExalt = 5000.0;
        public const int MaxSurplusTabletsPerVisit = 4;
        public const double LiquidationCooldownMinutes = 60.0;

        public static readonly string[] CatalystFamilyNames =
        {
            "Flesh Catalyst",
            "Neural Catalyst",
            "Carapace Catalyst",
            "Adaptive Catalyst",
            "Xoph's Catalyst",
            "Tul's Catalyst",
            "Esh's Catalyst",
            "Uul-Netol's Catalyst",
            "Reaver Catalyst",
            "Sibilant Catalyst",
            "Necrotic Catalyst",
            "Chayula's Catalyst",
            "Skittering Catalyst"
        };

        public static void ResetCooldownForTests()
        {
            _liquidationCooldownSw.Reset();
            _failedBulkTabletStashIds.Clear();
        }

        public static bool IsProtectedFromBulkLiquidation(string itemName)
        {
            if (string.IsNullOrWhiteSpace(itemName))
                return true;

            string n = itemName.Trim();
            if (n.Contains("Waystone", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Omen", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Mirror of Kalandra", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Mirror Shard", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Hinekora", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Fracturing Orb", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Simulacrum", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(n, "Orb of Chance", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(n, "Divine Orb", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(n, "Exalted Orb", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(n, "Chaos Orb", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(n, "Orb of Annulment", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(n, "Scroll of Wisdom", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (n.StartsWith("Lesser ", StringComparison.OrdinalIgnoreCase) &&
                n.Contains("Rune", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        public static int GetStockReserveForItem(string itemName)
        {
            if (string.IsNullOrWhiteSpace(itemName))
                return MinUsableRuneStockReserve;

            string n = itemName.Trim();
            if (n.Contains("Essence", StringComparison.OrdinalIgnoreCase))
                return MinEssenceStockReserve;
            if (n.Contains("Liquid ", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Distilled ", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Emotion", StringComparison.OrdinalIgnoreCase))
                return MinEmotionStockReserve;
            if (n.Contains("Catalyst", StringComparison.OrdinalIgnoreCase))
                return MinCatalystStockReserve;
            if (n.Contains("Rune", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Soul Core", StringComparison.OrdinalIgnoreCase))
                return MinUsableRuneStockReserve;

            return MinUsableRuneStockReserve;
        }

        public static int EstimateBulkSaleGoldFee(int wantExaltQuantity)
        {
            if (wantExaltQuantity <= 0)
                return 0;
            return Math.Max(120, wantExaltQuantity * 120);
        }

        public static int EvaluateBulkCurrencySurplus(
            IReadOnlyDictionary<string, int> stockByName,
            Func<string, double> rateLookup,
            int goldAvailable,
            int goldReserveFloor,
            int activeOrPendingExchangeOrders,
            out List<CurrencyArbitrageOrder> orders)
        {
            orders = new List<CurrencyArbitrageOrder>();
            if (stockByName == null || stockByName.Count == 0)
                return 0;

            int existingOrders = Math.Max(0, activeOrPendingExchangeOrders);
            if (existingOrders >= SafeExchangeOrderCeiling)
                return 0;

            int effectiveGoldFloor = Math.Max(MinGoldReserveFloor, goldReserveFloor);
            Func<string, double> resolveRate = rateLookup ?? (name => Poe2AutoCraftingEngine.GetCurrencyExaltRate(name, 0.0));

            var candidates = new List<(string ItemName, int Reserve, int SurplusQty, double RateEx, double TotalValueEx)>();
            foreach (var kvp in stockByName)
            {
                string itemName = kvp.Key?.Trim();
                int qty = kvp.Value;
                if (string.IsNullOrWhiteSpace(itemName) || qty <= 0 || IsProtectedFromBulkLiquidation(itemName))
                    continue;

                int reserve = GetStockReserveForItem(itemName);
                int surplusQty = qty - reserve;
                if (surplusQty <= 0)
                    continue;

                double rateEx = resolveRate(itemName);
                if (!double.IsFinite(rateEx) || rateEx <= 0.0)
                    continue;

                double totalValueEx = surplusQty * rateEx;
                if (!double.IsFinite(totalValueEx) || totalValueEx < MinBulkBatchValueEx)
                    continue;

                candidates.Add((itemName, reserve, surplusQty, rateEx, totalValueEx));
            }

            if (candidates.Count == 0)
                return 0;

            int totalGoldFee = 0;
            foreach (var cand in candidates
                .OrderByDescending(c => c.TotalValueEx)
                .ThenBy(c => c.ItemName, StringComparer.OrdinalIgnoreCase))
            {
                if (existingOrders + orders.Count >= SafeExchangeOrderCeiling)
                    break;

                int wantEx = Math.Max(1, (int)Math.Floor(cand.TotalValueEx));
                int goldFee = EstimateBulkSaleGoldFee(wantEx);
                if (goldAvailable - totalGoldFee - goldFee < effectiveGoldFloor)
                    continue;

                double goldPerEx = (double)goldFee / Math.Max(1, wantEx);
                if (goldPerEx > MaxGoldPerExalt)
                    continue;

                orders.Add(new CurrencyArbitrageOrder
                {
                    WantCurrency = "Exalted Orb",
                    HaveCurrency = cand.ItemName,
                    WantQuantity = wantEx,
                    HaveQuantity = cand.SurplusQty,
                    GoldFee = goldFee,
                    ExpectedProfitEx = 0.0,
                    OrderKind = "BulkLiquidation",
                    Status = "Pending",
                    StatusMessage = $"[BULK] Liquidate {cand.SurplusQty}x {cand.ItemName} -> {wantEx} Ex (reserve {cand.Reserve})"
                });
                totalGoldFee += goldFee;
            }

            return orders.Count;
        }

        public static bool TryBuildTreasuryPreservationOrder(
            StashBankrollSnapshot bankroll,
            double divToExRate,
            int goldReserveFloor,
            int maxBankrollPct,
            int activeOrPendingExchangeOrders,
            out CurrencyArbitrageOrder order,
            out string reason)
        {
            order = null;
            reason = string.Empty;

            if (bankroll == null)
            {
                reason = "Bankroll snapshot is null.";
                return false;
            }

            if (!double.IsFinite(divToExRate) || divToExRate <= 1.0)
            {
                reason = "Invalid Divine-to-Exalt rate.";
                return false;
            }

            if (activeOrPendingExchangeOrders >= SafeExchangeOrderCeiling)
            {
                reason = $"Exchange order ceiling reached ({activeOrPendingExchangeOrders}/{SafeExchangeOrderCeiling}).";
                return false;
            }

            if (maxBankrollPct <= 0)
            {
                reason = "MaxBankrollPct must be positive.";
                return false;
            }

            int cappedBankrollPct = Math.Min(25, maxBankrollPct);
            int effectiveGoldFloor = Math.Max(MinGoldReserveFloor, goldReserveFloor);

            var rot = Poe2MarketAndMerchantEngine.EvaluateExaltedTreasuryRotation(
                bankroll, divToExRate, WorkingExaltReserve);
            if (!rot.ShouldRotate || rot.TargetDivines <= 0)
            {
                reason = $"Exalted balance ({bankroll.ExaltedOrbs}) below {WorkingExaltReserve} Ex working reserve + 1 Divine ({divToExRate:F1} Ex).";
                return false;
            }

            double maxBankrollEx = bankroll.ExaltedOrbs * (cappedBankrollPct / 100.0);
            double allowedEx = Math.Min(rot.SurplusExalts, maxBankrollEx);
            int divQty = (int)Math.Floor(allowedEx / divToExRate);
            while (divQty >= 1 && (int)Math.Round(divQty * divToExRate) > allowedEx)
                divQty--;

            if (divQty < 1)
            {
                reason = $"1 Divine ({divToExRate:F1} Ex) exceeds {cappedBankrollPct}% bankroll cap ({maxBankrollEx:F1} Ex).";
                return false;
            }

            int haveEx = Math.Max(1, (int)Math.Round(divQty * divToExRate));
            int goldFee = divQty * 800;
            if (bankroll.Gold - goldFee < effectiveGoldFloor)
            {
                reason = $"Gold ({bankroll.Gold}) - Fee ({goldFee}) < Reserve ({effectiveGoldFloor}).";
                return false;
            }

            double goldPerEx = (double)goldFee / Math.Max(1, haveEx);
            if (goldPerEx > MaxGoldPerExalt)
            {
                reason = $"Gold/Ex ({goldPerEx:F1}) > {MaxGoldPerExalt}.";
                return false;
            }

            order = new CurrencyArbitrageOrder
            {
                WantCurrency = "Divine Orb",
                HaveCurrency = "Exalted Orb",
                WantQuantity = divQty,
                HaveQuantity = haveEx,
                GoldFee = goldFee,
                ExpectedProfitEx = 0.0,
                OrderKind = "TreasuryRotation",
                Status = "Pending",
                StatusMessage = $"[TREASURY] Exalted -> Divine Preservation ({haveEx} Ex -> {divQty} Div; reserve {WorkingExaltReserve} Ex)"
            };
            reason = "Queued";
            return true;
        }

        public static bool ShouldRouteSurplusTabletToAnge(
            string tabletKey,
            int countForKey,
            double estimatedValueEx,
            bool alreadyFailedMove)
        {
            if (string.IsNullOrWhiteSpace(tabletKey) || alreadyFailedMove)
                return false;

            return countForKey > MaxTabletStockPerType &&
                   double.IsFinite(estimatedValueEx) &&
                   estimatedValueEx >= MinBulkBatchValueEx;
        }

        /// <summary>
        /// Runs at most once per 60 minutes in personal Hideout while StashUi is open:
        /// 1. Evaluates Exalt-to-Divine Treasury Preservation (&lt;= 1 order/cycle).
        /// 2. Scans EssenceTab, DeliriumTab, SocketableTab, and BreachTab for surplus stock above reserves.
        /// 3. Withdraws up to 4 over-cap Precursor Tablets (&gt; 40) from FragmentTab.Tablets and marks them for Ange.
        /// Returns true if one or more surplus tablets were tagged for Ange so the caller resets _stashedThisVisit.
        /// </summary>
        public static async Task<bool> TryRunHideoutLiquidationAndPreservationAsync(DPB2CoreSettings settings)
        {
            if (settings == null ||
                !LokiPoe.IsInGame ||
                LokiPoe.Me == null ||
                LokiPoe.Me.IsDead ||
                !LokiPoe.ProcessHookManager.IsEnabled)
            {
                return false;
            }

            if (LokiPoe.CurrentWorldArea?.IsHideoutArea != true ||
                LokiPoe.InGameState.IsLeaveHideoutButtonShowing ||
                !LokiPoe.InGameState.StashUi.IsOpened ||
                !settings.EnableMarketAndMerchantAutomation ||
                settings.BotOperatingMode == BotOperatingMode.PartyFollowLeader)
            {
                return false;
            }

            if (!settings.EnableExaltTreasuryPreservation && !settings.EnableBulkSurplusLiquidation)
                return false;

            if (_liquidationCooldownSw.IsRunning &&
                _liquidationCooldownSw.Elapsed.TotalMinutes < LiquidationCooldownMinutes)
            {
                return false;
            }

            _liquidationCooldownSw.Restart();
            int newlyTaggedTablets = 0;

            try
            {
                var topTabs = Poe2AutoCraftingEngine.GetTopLevelStashTabs(LokiPoe.InstanceInfo.StashTabs)
                    .Where(t => t != null && !string.IsNullOrEmpty(t.DisplayName))
                    .ToList();

                // 1. Exalt-to-Divine Treasury Preservation
                if (settings.EnableExaltTreasuryPreservation)
                {
                    if (!Poe2MarketAndMerchantEngine.CurrentBankroll.StashScanned)
                    {
                        var currTab = topTabs.FirstOrDefault(t => t.TabType == InventoryTabType.Currency);
                        if (currTab != null && LokiPoe.InGameState.StashUi.StashTabInfo?.DisplayIndex != currTab.DisplayIndex)
                        {
                            TownVendorAndStashTask.SwitchStashTabSafe(LokiPoe.InGameState.StashUi.TabControl, currTab.DisplayIndex);
                            await global::DPB2CoreBot.Humanizer.SleepRangeAsync(260, 460);
                        }
                    }

                    var bankroll = Poe2MarketAndMerchantEngine.AuditBankroll(settings);
                    double divRate = Poe2AutoCraftingEngine.GetCurrencyExaltRate("Divine Orb", 375.0);
                    int activeOrPending = Poe2MarketAndMerchantEngine.LastKnownActiveExchangeOrderCount +
                                          MarketBridgeService.GetPendingArbitrageCount();
                    int maxPct = Math.Min(25, settings.MaxCraftBankrollFractionPercent);

                    if (TryBuildTreasuryPreservationOrder(
                            bankroll,
                            divRate,
                            settings.MinGoldReserveFloor,
                            maxPct,
                            activeOrPending,
                            out var treasuryOrder,
                            out string treasuryReason) &&
                        treasuryOrder != null)
                    {
                        if (MarketBridgeService.TryQueueArbitrageOrder(treasuryOrder, out string qReason))
                        {
                            Log.InfoFormat("[Poe2BulkLiquidationService] Queued {0} (Reason={1}).",
                                treasuryOrder.StatusMessage, qReason);
                        }
                    }
                    else if (!string.IsNullOrWhiteSpace(treasuryReason))
                    {
                        Log.DebugFormat("[Poe2BulkLiquidationService] Treasury preservation skipped: {0}", treasuryReason);
                    }
                }

                // 2. Bulk Currency Surplus Liquidation & Over-Cap Tablet Routing
                if (settings.EnableBulkSurplusLiquidation && LokiPoe.InGameState.StashUi.IsOpened)
                {
                    var stockByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                    void AccumulateWrapper(InventoryControlWrapper ctrl, bool emotionsOnly = false, bool skipLesserRunes = false)
                    {
                        if (ctrl == null)
                            return;

                        void RecordItem(Item item)
                        {
                            if (item == null || !item.IsValid)
                                return;

                            string name = (item.Name ?? item.FullName ?? string.Empty).Trim();
                            if (string.IsNullOrWhiteSpace(name))
                                return;

                            if (emotionsOnly &&
                                !name.Contains("Liquid ", StringComparison.OrdinalIgnoreCase) &&
                                !name.Contains("Distilled ", StringComparison.OrdinalIgnoreCase) &&
                                !name.Contains("Emotion", StringComparison.OrdinalIgnoreCase))
                            {
                                return;
                            }

                            if (skipLesserRunes &&
                                name.StartsWith("Lesser ", StringComparison.OrdinalIgnoreCase) &&
                                name.Contains("Rune", StringComparison.OrdinalIgnoreCase))
                            {
                                return;
                            }

                            int stack = Math.Max(1, item.StackCount);
                            stockByName[name] = stockByName.TryGetValue(name, out int cur) ? cur + stack : stack;
                        }

                        try
                        {
                            if (ctrl.HasCustomTabOverride)
                            {
                                RecordItem(ctrl.CustomTabItem);
                                return;
                            }
                        }
                        catch { }

                        try
                        {
                            var items = ctrl.Inventory?.Items;
                            if (items != null)
                            {
                                foreach (var it in items)
                                    RecordItem(it);
                            }
                        }
                        catch { }
                    }

                    async Task<bool> SwitchToTabIfPresentAsync(InventoryTabType tabType)
                    {
                        var targetTab = topTabs.FirstOrDefault(t => t.TabType == tabType);
                        if (targetTab == null || !LokiPoe.InGameState.StashUi.IsOpened)
                            return false;

                        if (LokiPoe.InGameState.StashUi.StashTabInfo?.DisplayIndex != targetTab.DisplayIndex)
                        {
                            TownVendorAndStashTask.SwitchStashTabSafe(LokiPoe.InGameState.StashUi.TabControl, targetTab.DisplayIndex);
                            for (int sw = 0; sw < 5; sw++)
                            {
                                await Coroutine.Sleep(100);
                                if (LokiPoe.InGameState.StashUi.StashTabInfo?.DisplayIndex == targetTab.DisplayIndex)
                                    break;
                            }
                            await global::DPB2CoreBot.Humanizer.SleepRangeAsync(220, 420);
                        }
                        bool onTarget = LokiPoe.InGameState.StashUi.IsOpened &&
                                        LokiPoe.InGameState.StashUi.StashTabInfo?.DisplayIndex == targetTab.DisplayIndex;
                        if (onTarget)
                            InventoryLedgerGameAdapter.ReconcileOpenStashTab();
                        return onTarget;
                    }

                    if (await SwitchToTabIfPresentAsync(InventoryTabType.Essence))
                    {
                        try
                        {
                            var essControls = LokiPoe.InGameState.StashUi.EssenceTab.OnlyEssences;
                            if (essControls != null)
                            {
                                foreach (var ctrl in essControls)
                                    AccumulateWrapper(ctrl);
                            }
                        }
                        catch { }
                    }

                    if (await SwitchToTabIfPresentAsync(InventoryTabType.Delirium))
                    {
                        try
                        {
                            var delControls = LokiPoe.InGameState.StashUi.DeliriumTab.AllCurrency;
                            if (delControls != null)
                            {
                                foreach (var ctrl in delControls)
                                    AccumulateWrapper(ctrl, emotionsOnly: true);
                            }
                        }
                        catch { }
                    }

                    if (await SwitchToTabIfPresentAsync(InventoryTabType.SocketableStash))
                    {
                        try
                        {
                            var runeControls = LokiPoe.InGameState.StashUi.SocketableTab.Runes;
                            if (runeControls != null)
                            {
                                foreach (var ctrl in runeControls)
                                    AccumulateWrapper(ctrl, skipLesserRunes: true);
                            }
                        }
                        catch { }

                        try
                        {
                            var coreControls = LokiPoe.InGameState.StashUi.SocketableTab.SoulCores;
                            if (coreControls != null)
                            {
                                foreach (var ctrl in coreControls)
                                    AccumulateWrapper(ctrl);
                            }
                        }
                        catch { }
                    }

                    if (await SwitchToTabIfPresentAsync(InventoryTabType.BreachStash))
                    {
                        foreach (string baseCat in CatalystFamilyNames)
                        {
                            try { AccumulateWrapper(LokiPoe.InGameState.StashUi.BreachTab.GetByName(baseCat)); } catch { }
                            try { AccumulateWrapper(LokiPoe.InGameState.StashUi.BreachTab.GetByName("Refined " + baseCat)); } catch { }
                        }
                    }

                    if (stockByName.Count > 0)
                    {
                        int playerGold = 0;
                        try { playerGold = (int)Math.Min((uint)int.MaxValue, LokiPoe.InstanceInfo.PlayerGolds); } catch { }
                        int activeOrPendingNow = Poe2MarketAndMerchantEngine.LastKnownActiveExchangeOrderCount +
                                                 MarketBridgeService.GetPendingArbitrageCount();

                        if (EvaluateBulkCurrencySurplus(
                                stockByName,
                                name => Poe2AutoCraftingEngine.GetCurrencyExaltRate(name, 0.0),
                                playerGold,
                                settings.MinGoldReserveFloor,
                                activeOrPendingNow,
                                out var bulkOrders) > 0)
                        {
                            foreach (var bulkOrder in bulkOrders)
                            {
                                if (MarketBridgeService.TryQueueArbitrageOrder(bulkOrder, out string qReason))
                                {
                                    Log.InfoFormat("[Poe2BulkLiquidationService] Queued {0} (Reason={1}).",
                                        bulkOrder.StatusMessage, qReason);
                                }
                            }
                        }
                    }

                    // 3. Surplus Over-Cap Tablets (> 40) from FragmentTab.Tablets -> Ange MerchantUI
                    if (settings.AutoVendorOverlimitWaystonesAndTablets &&
                        await SwitchToTabIfPresentAsync(InventoryTabType.Fragment))
                    {
                        newlyTaggedTablets += await WithdrawSurplusTabletsForAngeAsync(settings);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.DebugFormat("[Poe2BulkLiquidationService] Hideout liquidation note: {0}", ex.Message);
            }

            return newlyTaggedTablets > 0;
        }

        private static async Task<int> WithdrawSurplusTabletsForAngeAsync(DPB2CoreSettings settings)
        {
            if (!LokiPoe.InGameState.StashUi.IsOpened)
                return 0;

            int taggedCount = 0;
            int maxCap = Math.Max(MaxTabletStockPerType, settings?.MaxTabletStockPerType ?? MaxTabletStockPerType);

            var tabletCategories = new[]
            {
                LokiPoe.InGameState.StashUi.FragmentTab.Tablets.TabletEnum.TabletsPrecursor,
                LokiPoe.InGameState.StashUi.FragmentTab.Tablets.TabletEnum.TabletsBreach,
                LokiPoe.InGameState.StashUi.FragmentTab.Tablets.TabletEnum.TabletsDelirium,
                LokiPoe.InGameState.StashUi.FragmentTab.Tablets.TabletEnum.TabletsExpedition,
                LokiPoe.InGameState.StashUi.FragmentTab.Tablets.TabletEnum.TabletsRitual,
                LokiPoe.InGameState.StashUi.FragmentTab.Tablets.TabletEnum.TabletsBoss,
                LokiPoe.InGameState.StashUi.FragmentTab.Tablets.TabletEnum.TabletsAbyss,
                LokiPoe.InGameState.StashUi.FragmentTab.Tablets.TabletEnum.TabletsIncursion
            };

            try
            {
                foreach (var cat in tabletCategories)
                {
                    if (taggedCount >= MaxSurplusTabletsPerVisit || !LokiPoe.InGameState.StashUi.IsOpened)
                        break;

                    int subCount = 0;
                    try { subCount = LokiPoe.InGameState.StashUi.FragmentTab.Tablets.GetCountPerSubCategory(cat); } catch { }
                    if (subCount <= maxCap)
                        continue;

                    bool selected = false;
                    try
                    {
                        selected = LokiPoe.InGameState.StashUi.FragmentTab.Tablets.SelectSubCategory(cat);
                        if (!selected && LokiPoe.InGameState.StashUi.FragmentTab.Tablets.SelectedSubCategory() != cat)
                        {
                            await Coroutine.Sleep(150);
                            selected = LokiPoe.InGameState.StashUi.FragmentTab.Tablets.SelectSubCategory(cat);
                        }
                    }
                    catch { continue; }

                    if (!selected && LokiPoe.InGameState.StashUi.FragmentTab.Tablets.SelectedSubCategory() != cat)
                        continue;

                    FragmentStashPage readyPage = null;
                    for (int p = 0; p < 6; p++)
                    {
                        await Coroutine.Sleep(100);
                        try
                        {
                            var pg = LokiPoe.InGameState.StashUi.FragmentTab.ReadCurrentPage();
                            if (pg != null && pg.State == FragmentStashPageState.Ready)
                            {
                                readyPage = pg;
                                break;
                            }
                        }
                        catch { }
                    }

                    var tabCtrl = readyPage?.InventoryControl ?? LokiPoe.InGameState.StashUi.FragmentTab.Tablets.InventoryControl;
                    var pageItems = (readyPage?.Items ?? tabCtrl?.Inventory?.Items)?
                        .Where(t => t != null && t.IsValid && TabletManager.IsTablet(t) && t.IsIdentified && !t.IsCorrupted)
                        .OrderBy(TabletManager.ScoreTablet)
                        .ToList();

                    if (tabCtrl == null || pageItems == null || pageItems.Count == 0)
                        continue;

                    int remainingOverCap = subCount - maxCap;
                    foreach (var tablet in pageItems)
                    {
                        if (taggedCount >= MaxSurplusTabletsPerVisit || remainingOverCap <= 0 || !LokiPoe.InGameState.StashUi.IsOpened)
                            break;

                        string typeKey = TabletManager.GetTabletTypeKey(tablet);
                        double estEx = Poe2MarketAndMerchantEngine.EstimateNonGearExaltValue(tablet, out _);
                        bool alreadyFailed = _failedBulkTabletStashIds.Contains(tablet.LocalId);

                        if (!ShouldRouteSurplusTabletToAnge(typeKey, subCount, estEx, alreadyFailed))
                            continue;

                        var mainInv = LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.Inventory;
                        if (mainInv == null || !mainInv.CanFitItem(tablet.Size, out _, out _))
                            break;

                        var beforeIds = mainInv.Items?
                            .Where(i => i != null && i.IsValid)
                            .Select(i => i.LocalId)
                            .ToHashSet() ?? new HashSet<int>();

                        int stashLocalId = tablet.LocalId;
                        string tabLabel = tablet.FullName ?? tablet.Name ?? typeKey;
                        var fmRes = tabCtrl.FastMove(stashLocalId);
                        await Coroutine.Sleep(240);

                        var afterItems = LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.Inventory?.Items
                            ?? LokiPoe.InstanceInfo.GetPlayerInventoryBySlot(InventorySlot.Main)?.Items;
                        var movedBpItem = afterItems?.FirstOrDefault(i =>
                            i != null && i.IsValid && TabletManager.IsTablet(i) && !beforeIds.Contains(i.LocalId));

                        if (fmRes == FastMoveResult.None && movedBpItem != null)
                        {
                            if (Poe2MarketAndMerchantEngine.MarkSurplusTabletForAnge(movedBpItem.LocalId))
                            {
                                taggedCount++;
                                remainingOverCap--;
                                subCount--;
                                Log.InfoFormat("[Poe2BulkLiquidationService] Withdrew surplus '{0}' ({1}, est ~{2:F1} Ex) from FragmentTab and tagged LocalId={3} for Ange MerchantUI.",
                                    tabLabel, cat, estEx, movedBpItem.LocalId);
                            }
                        }
                        else
                        {
                            _failedBulkTabletStashIds.Add(stashLocalId);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.DebugFormat("[Poe2BulkLiquidationService] FragmentTab tablet surplus scan note: {0}", ex.Message);
            }

            return taggedCount;
        }
    }
}
