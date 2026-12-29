using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DreamPoeBot.Loki.Common;
using DreamPoeBot.Loki.Coroutine;
using DreamPoeBot.Loki.Game;
using DreamPoeBot.Loki.Game.ETrade;
using DreamPoeBot.Loki.Game.GameData;
using log4net;

namespace ForbiddenRitesSuite.Bot
{
    /// <summary>
    /// Headless DPB2 0.4.6.24 MarketApi adapter for PoE2 Currency Exchange.
    /// Provides zero-UI-lag order placement, live orderbook ratio reads, exact owned/spendable balances,
    /// and partial/complete Wanted-side collection while strictly forbidding automatic retries on uncertain orders.
    /// </summary>
    public static class CurrencyExchangeMarketApiAdapter
    {
        private static readonly ILog Log = Logger.GetLoggerInstanceForType();
        private static readonly ConcurrentDictionary<string, uint> CurrencyHashCache = new(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, DateTime> UncertainOrderIds = new(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<uint, DateTime> UncertainCollectionIds = new();

        public const int DefaultTimeoutMs = 5000;
        public const int MaxRawQuantity = 999_999;
        public const int MaxReducedSideQuantity = 65_000;
        public const int HardMaxActiveOrders = 10;

        public static void ClearStateForTests()
        {
            CurrencyHashCache.Clear();
            UncertainOrderIds.Clear();
            UncertainCollectionIds.Clear();
        }

        public static bool IsOrderMarkedUncertain(string orderId)
            => !string.IsNullOrWhiteSpace(orderId) && UncertainOrderIds.ContainsKey(orderId);

        public static void MarkOrderUncertain(string orderId)
        {
            if (!string.IsNullOrWhiteSpace(orderId))
                UncertainOrderIds[orderId] = DateTime.UtcNow;
        }

        /// <summary>
        /// Pure validation helper matching DPB2 0.4.6.24 CurrencyExchangeOrderRequest limits:
        /// 1..999,999 raw quantity and &lt;= 65,000 per side after GCD reduction.
        /// </summary>
        public static bool ValidateOrderQuantities(int wantQty, int haveQty, out string reason)
        {
            reason = string.Empty;
            if (wantQty <= 0 || haveQty <= 0)
            {
                reason = $"Quantities must be positive (want={wantQty}, have={haveQty}).";
                return false;
            }
            if (wantQty > MaxRawQuantity || haveQty > MaxRawQuantity)
            {
                reason = $"Raw quantity exceeds {MaxRawQuantity} (want={wantQty}, have={haveQty}).";
                return false;
            }

            int g = GreatestCommonDivisor(wantQty, haveQty);
            int reducedWant = wantQty / g;
            int reducedHave = haveQty / g;
            if (reducedWant > MaxReducedSideQuantity || reducedHave > MaxReducedSideQuantity)
            {
                reason = $"Reduced ratio {reducedWant}:{reducedHave} exceeds {MaxReducedSideQuantity} limit.";
                return false;
            }

            return true;
        }

        /// <summary>
        /// Enforces the PoE2 Gold-fee rule: never place a Faustus order that receives more than 500 Exalted Orbs
        /// (~120 Gold per Exalted Orb received). Prefer Divine Orb quote currency instead to save ~99.7% Gold.
        /// </summary>
        public static bool ValidateGoldFeeQuoteCurrency(string wantCurrency, int wantQuantity, out string reason)
        {
            reason = string.Empty;
            if (Poe2RuneExtractionService.ShouldPreferDivineQuoteForGoldSavings(wantCurrency, wantQuantity))
            {
                double estGold = wantQuantity * Poe2RuneExtractionService.EstimatedGoldFeePerExaltedReceived;
                reason = $"Gold-fee guard: receiving {wantQuantity} Exalted Orb exceeds {Poe2RuneExtractionService.MaxExaltedReceiveBeforeDivineQuote} Ex cap (~{estGold:N0} Gold fee). Re-quote in Divine Orb.";
                return false;
            }
            return true;
        }

        /// <summary>
        /// Pure helper enforcing DPB2 0.4.6.24's rule: collection is only enabled when an order is
        /// no longer Listed (i.e. Complete, Partial, or Cancelled) and holds positive WantedQuantity.
        /// </summary>
        public static bool IsOrderCollectibleWantedSide(CurrencyExchangeOrderStatus status, int wantedQty)
        {
            if (wantedQty <= 0)
                return false;
            return status == CurrencyExchangeOrderStatus.Complete ||
                   status == CurrencyExchangeOrderStatus.Partial ||
                   status == CurrencyExchangeOrderStatus.Cancelled;
        }

        /// <summary>
        /// Pure helper interpreting CommandResult strictly: only ExpectedStateObserved is confirmed success;
        /// NotConfirmed or null WasDispatched MUST be treated as uncertain and never retried automatically.
        /// </summary>
        public static (bool IsSuccess, bool IsUncertain) ClassifyCommandOutcome(CurrencyExchangeCommandStatus status, bool? wasDispatched)
        {
            if (status == CurrencyExchangeCommandStatus.ExpectedStateObserved)
                return (true, false);
            if (status == CurrencyExchangeCommandStatus.NotDispatched && wasDispatched == false)
                return (false, false);
            return (false, true);
        }

        private static readonly Dictionary<string, string> CurrencySlugAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["exalted"] = "Exalted Orb",
            ["exalt"] = "Exalted Orb",
            ["ex"] = "Exalted Orb",
            ["divine"] = "Divine Orb",
            ["div"] = "Divine Orb",
            ["chaos"] = "Chaos Orb",
            ["c"] = "Chaos Orb",
            ["vaal"] = "Vaal Orb",
            ["regal"] = "Regal Orb",
            ["alch"] = "Orb of Alchemy",
            ["alchemy"] = "Orb of Alchemy",
            ["annul"] = "Orb of Annulment",
            ["chance"] = "Orb of Chance",
            ["aug"] = "Orb of Augmentation",
            ["transmute"] = "Orb of Transmutation",
            ["artificers"] = "Artificer's Orb",
            ["wisdom"] = "Scroll of Wisdom",
            ["mirror"] = "Mirror of Kalandra",
            ["fracturing"] = "Fracturing Orb",
            ["greater-regal-orb"] = "Greater Regal Orb",
            ["greater-orb-of-augmentation"] = "Greater Orb of Augmentation",
            ["greater-orb-of-transmutation"] = "Greater Orb of Transmutation",
            ["perfect-orb-of-augmentation"] = "Perfect Orb of Augmentation",
            ["perfect-orb-of-transmutation"] = "Perfect Orb of Transmutation",
            ["perfect-regal-orb"] = "Perfect Regal Orb"
        };

        /// <summary>
        /// Normalizes lowercase/hyphenated data.aurecueil.uk slugs (e.g. "vaal", "exalted", "greater-regal-orb")
        /// into canonical PoE2 Dat.BaseItemTypeDat names (e.g. "Vaal Orb", "Exalted Orb", "Greater Regal Orb").
        /// </summary>
        public static string NormalizeCurrencyName(string currencyName)
        {
            if (string.IsNullOrWhiteSpace(currencyName))
                return string.Empty;

            string trimmed = currencyName.Trim();
            if (CurrencySlugAliases.TryGetValue(trimmed, out string canonical))
                return canonical;

            if (trimmed.Contains('-'))
                return trimmed.Replace('-', ' ').Trim();

            return trimmed;
        }

        public static bool TryResolveCurrencyHash(string currencyName, out uint hash32)
        {
            hash32 = 0;
            if (string.IsNullOrWhiteSpace(currencyName))
                return false;

            string key = NormalizeCurrencyName(currencyName);
            if (CurrencyHashCache.TryGetValue(key, out hash32) && hash32 != 0)
                return true;

            try
            {
                if (Dat.BaseItemTypeDat?.RecordsByName != null &&
                    Dat.BaseItemTypeDat.RecordsByName.TryGetValue(key, out var rec) &&
                    rec != null && rec.Hash32 != 0)
                {
                    hash32 = rec.Hash32;
                    CurrencyHashCache[key] = hash32;
                    return true;
                }
            }
            catch { }

            return false;
        }

        /// <summary>
        /// Headlessly polls Faustus Currency Exchange orders via DPB2 0.4.6.24 MarketApi and collects
        /// any ready Wanted-side fills (Complete, Partial, or Cancelled with WantedQuantity &gt; 0).
        /// Strictly respects UncertainCollectionIds so unconfirmed takes are never auto-retried.
        /// </summary>
        public static async Task<int> TryCollectReadyOrdersHeadlessAsync(ForbiddenRitesSettings settings)
        {
            if (settings == null || !LokiPoe.IsInGame || LokiPoe.Me == null)
                return 0;

            try
            {
                if (!LokiPoe.InGameState.MarketApi.IsCurrencyExchangeAvailable)
                    return 0;
            }
            catch
            {
                return 0;
            }

            IReadOnlyList<CurrencyExchangeOrder> orders;
            try
            {
                var ordersTask = LokiPoe.InGameState.MarketApi.GetCurrencyExchangeOrdersAsync(DefaultTimeoutMs);
                for (int w = 0; w < 55 && !ordersTask.IsCompleted; w++)
                    await Coroutine.Sleep(100);
                if (!ordersTask.IsCompleted)
                    return 0;
                orders = ordersTask.Result;
            }
            catch (Exception ex)
            {
                Log.DebugFormat("[MarketApi] Auto-collect GetCurrencyExchangeOrdersAsync unavailable ({0}).", ex.Message);
                return 0;
            }

            int activeCount = orders?.Count(o => o != null && o.Status == CurrencyExchangeOrderStatus.Listed) ?? 0;
            Poe2MarketAndMerchantEngine.LastKnownActiveExchangeOrderCount = activeCount;
            if (orders == null || orders.Count == 0)
                return 0;

            int collectedCount = 0;
            foreach (var ord in orders)
            {
                if (ord == null || UncertainCollectionIds.ContainsKey(ord.OrderId))
                    continue;
                if (!IsOrderCollectibleWantedSide(ord.Status, ord.WantedQuantity))
                    continue;

                try
                {
                    var takeTask = LokiPoe.InGameState.MarketApi.TakeCurrencyExchangeOrderAsync(
                        ord.OrderId, CurrencyExchangeTakeSide.Wanted, takeAll: true, DefaultTimeoutMs);
                    for (int w = 0; w < 55 && !takeTask.IsCompleted; w++)
                        await Coroutine.Sleep(100);
                    if (!takeTask.IsCompleted)
                    {
                        UncertainCollectionIds[ord.OrderId] = DateTime.UtcNow;
                        continue;
                    }

                    var takeRes = takeTask.Result;
                    var (isSuccess, isUncertain) = ClassifyCommandOutcome(takeRes.Status, takeRes.WasDispatched);
                    if (isUncertain)
                    {
                        UncertainCollectionIds[ord.OrderId] = DateTime.UtcNow;
                        Log.WarnFormat("[MarketApi] Auto-collect for order {0} returned {1} (WasDispatched={2}); latching no-retry.",
                            ord.OrderId, takeRes.Status, takeRes.WasDispatched);
                    }
                    else if (isSuccess)
                    {
                        collectedCount++;
                        Log.InfoFormat("[MarketApi] Auto-collected Wanted side ({0}x) for order {1} (Status={2}).",
                            ord.WantedQuantity, ord.OrderId, ord.Status);
                    }
                }
                catch (Exception ex)
                {
                    UncertainCollectionIds[ord.OrderId] = DateTime.UtcNow;
                    Log.WarnFormat("[MarketApi] Auto-collect TakeCurrencyExchangeOrderAsync error for order {0}: {1}", ord.OrderId, ex.Message);
                    break;
                }
            }

            return collectedCount;
        }

        /// <summary>
        /// Attempts to execute a queued CurrencyArbitrageOrder (and collect any ready Wanted-side fills)
        /// headlessly via DPB2 0.4.6.24 MarketApi.
        /// Returns true if the order was handled (placed, collected, rejected, or latched Uncertain);
        /// returns false to allow clean fallback to CurrencyExchangeUi.
        /// </summary>
        public static async Task<bool> TryExecutePendingOrderHeadlessAsync(CurrencyArbitrageOrder nextOrder, ForbiddenRitesSettings settings)
        {
            if (nextOrder == null || settings == null)
                return false;

            if (IsOrderMarkedUncertain(nextOrder.OrderId))
            {
                MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Uncertain",
                    "Previously unconfirmed MarketApi order; manual check required (never auto-retried).");
                return true;
            }

            // Enforce Divine-Orb Gold-fee rule BEFORE any availability/hash/RPC/capacity checks
            // so >500 Exalted Orb orders never make unnecessary RPC calls or fall back to CurrencyExchangeUi.
            if (!ValidateGoldFeeQuoteCurrency(nextOrder.WantCurrency, nextOrder.WantQuantity, out string goldFeeReason))
            {
                Log.WarnFormat("[MarketApi] Rejected order {0}: {1}", nextOrder.OrderId, goldFeeReason);
                MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Rejected", goldFeeReason);
                return true;
            }

            try
            {
                if (!LokiPoe.InGameState.MarketApi.IsCurrencyExchangeAvailable)
                    return false;
            }
            catch
            {
                return false;
            }

            if (!TryResolveCurrencyHash(nextOrder.WantCurrency, out uint wantHash) ||
                !TryResolveCurrencyHash(nextOrder.HaveCurrency, out uint haveHash))
            {
                return false; // Fallback to UI picker
            }

            // Step 1: Observe current orders, update active count, and collect any ready Wanted-side fills
            IReadOnlyList<CurrencyExchangeOrder> orders;
            try
            {
                var ordersTask = LokiPoe.InGameState.MarketApi.GetCurrencyExchangeOrdersAsync(DefaultTimeoutMs);
                for (int w = 0; w < 55 && !ordersTask.IsCompleted; w++)
                    await Coroutine.Sleep(100);
                if (!ordersTask.IsCompleted)
                    return false;
                orders = ordersTask.Result;
            }
            catch (Exception ex)
            {
                Log.DebugFormat("[MarketApi] GetCurrencyExchangeOrdersAsync unavailable ({0}); falling back to UI.", ex.Message);
                return false;
            }

            int activeCount = orders?.Count(o => o != null && o.Status == CurrencyExchangeOrderStatus.Listed) ?? 0;
            Poe2MarketAndMerchantEngine.LastKnownActiveExchangeOrderCount = activeCount;

            if (orders != null)
            {
                foreach (var ord in orders)
                {
                    if (ord == null || UncertainCollectionIds.ContainsKey(ord.OrderId))
                        continue;
                    if (!IsOrderCollectibleWantedSide(ord.Status, ord.WantedQuantity))
                        continue;

                    try
                    {
                        var takeTask = LokiPoe.InGameState.MarketApi.TakeCurrencyExchangeOrderAsync(
                            ord.OrderId, CurrencyExchangeTakeSide.Wanted, takeAll: true, DefaultTimeoutMs);
                        for (int w = 0; w < 55 && !takeTask.IsCompleted; w++)
                            await Coroutine.Sleep(100);
                        if (!takeTask.IsCompleted)
                        {
                            UncertainCollectionIds[ord.OrderId] = DateTime.UtcNow;
                            continue;
                        }

                        var takeRes = takeTask.Result;
                        var (_, isUncertain) = ClassifyCommandOutcome(takeRes.Status, takeRes.WasDispatched);
                        if (isUncertain)
                        {
                            UncertainCollectionIds[ord.OrderId] = DateTime.UtcNow;
                            Log.WarnFormat("[MarketApi] Collection for order {0} returned {1} (WasDispatched={2}); latching no-retry.",
                                ord.OrderId, takeRes.Status, takeRes.WasDispatched);
                        }
                        else
                        {
                            Log.InfoFormat("[MarketApi] Collected Wanted side for order {0} (Status={1}, Result={2}).",
                                ord.OrderId, ord.Status, takeRes.Status);
                        }
                        return true;
                    }
                    catch (Exception ex)
                    {
                        UncertainCollectionIds[ord.OrderId] = DateTime.UtcNow;
                        Log.WarnFormat("[MarketApi] TakeCurrencyExchangeOrderAsync error for order {0}: {1}", ord.OrderId, ex.Message);
                        return false;
                    }
                }
            }

            // Step 2: Capacity check
            if (activeCount >= HardMaxActiveOrders)
            {
                Log.InfoFormat("[MarketApi] Currency Exchange active order cap reached ({0}/{1}); deferring order {2}.",
                    activeCount, HardMaxActiveOrders, nextOrder.OrderId);
                return false;
            }

            // Step 3: Quantity validation
            if (!ValidateOrderQuantities(nextOrder.WantQuantity, nextOrder.HaveQuantity, out string qtyReason))
            {
                Log.WarnFormat("[MarketApi] Rejected invalid order {0}: {1}", nextOrder.OrderId, qtyReason);
                MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Rejected", qtyReason);
                return true;
            }

            // Step 4: Check spendable balance (only when valid — false must never be treated as 0!)
            try
            {
                var balTask = LokiPoe.InGameState.MarketApi.GetCurrencyExchangeCurrencyAmountAsync(haveHash, DefaultTimeoutMs);
                for (int w = 0; w < 55 && !balTask.IsCompleted; w++)
                    await Coroutine.Sleep(100);
                if (balTask.IsCompleted && balTask.Result != null && balTask.Result.IsSpendableQuantityValid &&
                    balTask.Result.SpendableQuantity.HasValue && balTask.Result.SpendableQuantity.Value < (ulong)nextOrder.HaveQuantity)
                {
                    string err = $"Insufficient spendable '{nextOrder.HaveCurrency}': {balTask.Result.SpendableQuantity.Value} < {nextOrder.HaveQuantity}";
                    Log.WarnFormat("[MarketApi] Rejecting order {0}: {1}", nextOrder.OrderId, err);
                    MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Rejected", err);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Log.DebugFormat("[MarketApi] Spendable balance read skipped ({0}).", ex.Message);
            }

            // Step 5: Submit AT MOST ONE order headlessly — never auto-retry uncertain results!
            string pairDesc = $"{nextOrder.WantQuantity}x {nextOrder.WantCurrency} <- {nextOrder.HaveQuantity}x {nextOrder.HaveCurrency}";
            try
            {
                var request = new CurrencyExchangeOrderRequest(wantHash, nextOrder.WantQuantity, haveHash, nextOrder.HaveQuantity);
                var placeTask = LokiPoe.InGameState.MarketApi.PlaceCurrencyExchangeOrderAsync(request, DefaultTimeoutMs);
                for (int w = 0; w < 65 && !placeTask.IsCompleted; w++)
                    await Coroutine.Sleep(100);

                if (!placeTask.IsCompleted)
                {
                    MarkOrderUncertain(nextOrder.OrderId);
                    MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Uncertain",
                        $"PlaceCurrencyExchangeOrderAsync timed out for {pairDesc}; never auto-retrying.");
                    Log.WarnFormat("[MarketApi] Order {0} timed out in flight; latched Uncertain (no auto-retry).", nextOrder.OrderId);
                    return true;
                }

                var result = placeTask.Result;
                var (isSuccess, isUncertain) = ClassifyCommandOutcome(result.Status, result.WasDispatched);
                if (isSuccess)
                {
                    bool isTreasuryOrBulk =
                        string.Equals(nextOrder.OrderKind, "TreasuryRotation", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(nextOrder.OrderKind, "BulkLiquidation", StringComparison.OrdinalIgnoreCase);
                    string ledgerKind = string.IsNullOrWhiteSpace(nextOrder.OrderKind) ? "Arbitrage" : nextOrder.OrderKind;

                    MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Completed",
                        $"Placed headless MarketApi order ({pairDesc}, Status={result.Status})");
                    MarketBridgeService.RecordProfitLedgerEntry(new ProfitLedgerEntry
                    {
                        OrderId = nextOrder.OrderId,
                        Kind = ledgerKind,
                        ItemOrPair = pairDesc,
                        CostEx = 0,
                        ExpectedRevenueEx = isTreasuryOrBulk ? 0.0 : nextOrder.ExpectedProfitEx,
                        RealizedProfitEx = isTreasuryOrBulk ? 0.0 : nextOrder.ExpectedProfitEx,
                        GoldSpent = nextOrder.GoldFee,
                        Notes = $"Headless MarketApi Maker {ledgerKind} order ({result.Status})"
                    });
                    Log.InfoFormat("[MarketApi] Placed headless order {0}: {1} (Status={2})", nextOrder.OrderId, pairDesc, result.Status);
                    return true;
                }

                if (isUncertain)
                {
                    MarkOrderUncertain(nextOrder.OrderId);
                    MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Uncertain",
                        $"MarketApi returned {result.Status} (WasDispatched={result.WasDispatched}) for {pairDesc}; never auto-retrying. {result.Diagnostic}");
                    Log.WarnFormat("[MarketApi] Order {0} uncertain ({1}, WasDispatched={2}); latched no-retry.",
                        nextOrder.OrderId, result.Status, result.WasDispatched);
                    return true;
                }

                // Confirmed NotDispatched (never submitted)
                MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Failed",
                    $"NotDispatched for {pairDesc}: {result.Diagnostic}");
                Log.WarnFormat("[MarketApi] Order {0} NotDispatched: {1}", nextOrder.OrderId, result.Diagnostic);
                return true;
            }
            catch (Exception ex)
            {
                MarkOrderUncertain(nextOrder.OrderId);
                MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Uncertain",
                    $"Exception during MarketApi placement for {pairDesc}: {ex.Message} (never auto-retrying).");
                Log.WarnFormat("[MarketApi] Exception placing order {0}: {1}; latched Uncertain.", nextOrder.OrderId, ex.Message);
                return true;
            }
        }

        private static int GreatestCommonDivisor(int a, int b)
        {
            a = Math.Abs(a);
            b = Math.Abs(b);
            while (b != 0)
            {
                int t = a % b;
                a = b;
                b = t;
            }
            return a == 0 ? 1 : a;
        }
    }
}
