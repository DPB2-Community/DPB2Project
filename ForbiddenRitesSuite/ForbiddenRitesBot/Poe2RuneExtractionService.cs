using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DreamPoeBot.Loki.Common;
using DreamPoeBot.Loki.Game;
using ForbiddenRitesBot;
using log4net;

namespace ForbiddenRitesSuite.Bot
{
    /// <summary>
    /// Economics breakdown for a single deterministic 0-RNG PoE2 Rune Extraction run.
    /// </summary>
    public sealed class ExtractionRunEconomics
    {
        public int Sockets { get; init; }
        public double BasePriceEx { get; init; }
        public double GreaterRuneCostEx { get; init; }
        public double MasterworkRuneCostEx { get; init; }
        public double ExtractionOrbCostEx { get; init; }
        public double TotalCostEx { get; init; }
        public double SellRevenueDiv { get; init; }
        public double SellRevenueEx { get; init; }
        public double NetProfitEx { get; init; }
        public double NetProfitDiv { get; init; }
        public double RoiPct { get; init; }
        public bool IsProfitable { get; init; }
    }

    /// <summary>
    /// Pure economics/validation helpers and safe coroutine scaffolding for PoE2 4-socket Rune Extraction.
    /// Live proof (Conquerors of Wraeclast): Corrupted 4-socket bases DO work for socketing Greater Iron Runes,
    /// upgrading with Masterwork Runes, and extracting with Orb of Extraction; only adding new sockets is blocked.
    /// High-value sales MUST be quoted in Divine Orbs instead of &gt;500 Exalted Orbs to avoid ~120 Gold/Ex fees.
    /// </summary>
    public static class Poe2RuneExtractionService
    {
        private static readonly ILog Log = Logger.GetLoggerInstanceForType();

        public const int MinExtractionSockets = 4;
        public const int MaxExaltedReceiveBeforeDivineQuote = 500;
        public const double EstimatedGoldFeePerExaltedReceived = 120.0;
        public const double MinProfitableRunEx = 150.0;

        private static readonly string[] SocketBoundRuneTokens =
        {
            "Aldur's Legacy",
            "Aldurs Legacy",
            "Socket-Bound",
            "Socket Bound"
        };

        /// <summary>
        /// Validates whether an item is an eligible base for PoE2 Rune Extraction.
        /// Accepts corrupted items when socketCount &gt;= 4 (since PoE2 only blocks adding new sockets on corrupted items).
        /// Rejects bases containing Socket-Bound runes (e.g., Aldur's Legacy) or priced above maxBasePriceEx.
        /// </summary>
        public static bool IsValidExtractionBase(
            bool isCorrupted,
            int socketCount,
            IEnumerable<string> socketedRuneNames,
            double priceEx,
            double maxBasePriceEx)
        {
            // Corrupted items are explicitly allowed when they already have >= 4 sockets.
            _ = isCorrupted;

            if (socketCount < MinExtractionSockets)
                return false;

            if (double.IsNaN(priceEx) || double.IsInfinity(priceEx) ||
                double.IsNaN(maxBasePriceEx) || double.IsInfinity(maxBasePriceEx) ||
                priceEx < 0.0 || maxBasePriceEx <= 0.0 || priceEx > maxBasePriceEx)
            {
                return false;
            }

            if (socketedRuneNames != null)
            {
                foreach (string runeName in socketedRuneNames)
                {
                    if (string.IsNullOrWhiteSpace(runeName))
                        continue;

                    if (SocketBoundRuneTokens.Any(tok => runeName.Contains(tok, StringComparison.OrdinalIgnoreCase)))
                        return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Returns true when a Faustus Currency Exchange order would receive more than 500 Exalted Orbs.
        /// PoE2 charges ~120 Gold per Exalted Orb received, so high-value items (e.g., Perfect Iron Runes)
        /// MUST be quoted in Divine Orbs instead to save ~99.7% Gold.
        /// </summary>
        public static bool ShouldPreferDivineQuoteForGoldSavings(string wantCurrency, int wantQuantity)
        {
            if (string.IsNullOrWhiteSpace(wantCurrency) || wantQuantity <= MaxExaltedReceiveBeforeDivineQuote)
                return false;

            string normalized = CurrencyExchangeMarketApiAdapter.NormalizeCurrencyName(wantCurrency);
            return string.Equals(normalized, "Exalted Orb", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Computes exact cost, revenue, net profit (Ex &amp; Div), ROI %, and profitability guard (&gt;= 150 Ex)
        /// for a deterministic Rune Extraction run.
        /// Note: perfectRuneSellDiv is the total Divine Orb sale price for the recovered batch of Perfect Runes.
        /// </summary>
        public static ExtractionRunEconomics ComputeExtractionRunEconomics(
            double basePriceEx,
            double greaterRuneEx,
            double masterworkRuneEx,
            double extractionOrbEx,
            double perfectRuneSellDiv,
            double divToEx,
            int sockets = MinExtractionSockets)
        {
            if (sockets <= 0 ||
                !double.IsFinite(divToEx) || divToEx <= 0.0 ||
                !double.IsFinite(basePriceEx) ||
                !double.IsFinite(greaterRuneEx) ||
                !double.IsFinite(masterworkRuneEx) ||
                !double.IsFinite(extractionOrbEx) ||
                !double.IsFinite(perfectRuneSellDiv))
            {
                return new ExtractionRunEconomics
                {
                    Sockets = sockets,
                    IsProfitable = false
                };
            }

            double safeBase = Math.Max(0.0, basePriceEx);
            double greaterCost = sockets * Math.Max(0.0, greaterRuneEx);
            double masterworkCost = sockets * Math.Max(0.0, masterworkRuneEx);
            double extractionCost = Math.Max(0.0, extractionOrbEx);
            double totalCost = safeBase + greaterCost + masterworkCost + extractionCost;

            double revenueDiv = Math.Max(0.0, perfectRuneSellDiv);
            double revenueEx = revenueDiv * divToEx;
            double netProfitEx = revenueEx - totalCost;
            double netProfitDiv = netProfitEx / divToEx;
            double roiPct = totalCost > 0.0 ? (netProfitEx / totalCost) * 100.0 : 0.0;

            return new ExtractionRunEconomics
            {
                Sockets = sockets,
                BasePriceEx = Math.Round(safeBase, 2),
                GreaterRuneCostEx = Math.Round(greaterCost, 2),
                MasterworkRuneCostEx = Math.Round(masterworkCost, 2),
                ExtractionOrbCostEx = Math.Round(extractionCost, 2),
                TotalCostEx = Math.Round(totalCost, 2),
                SellRevenueDiv = Math.Round(revenueDiv, 4),
                SellRevenueEx = Math.Round(revenueEx, 2),
                NetProfitEx = Math.Round(netProfitEx, 2),
                NetProfitDiv = Math.Round(netProfitDiv, 4),
                RoiPct = Math.Round(roiPct, 2),
                IsProfitable = netProfitEx >= MinProfitableRunEx
            };
        }

        /// <summary>
        /// Safe coroutine-ready scaffolding to prepare and validate a 4-socket Rune Extraction run on an
        /// inventory item. Uses Humanizer.SleepRangeAsync (never Thread.Sleep or Task.Run) and strict
        /// LokiPoe.IsInGame / ProcessHookManager.IsEnabled guards.
        /// </summary>
        public static async Task<bool> TryExecuteExtractionOnItemAsync(
            int targetBaseLocalId,
            double maxBasePriceEx = 150.0,
            string greaterRuneName = "Greater Iron Rune",
            string masterworkRuneName = "Masterwork Rune",
            string extractionOrbName = "Orb of Extraction")
        {
            if (!LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead || !LokiPoe.ProcessHookManager.IsEnabled)
                return false;

            if (targetBaseLocalId <= 0)
                return false;

            await Humanizer.SleepRangeAsync(90, 180);

            if (!LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead || !LokiPoe.ProcessHookManager.IsEnabled)
                return false;

            var invControl = LokiPoe.InGameState.InventoryUi.InventoryControl_Main;
            var targetItem = invControl?.Inventory?.Items?.FirstOrDefault(i => i != null && i.LocalId == targetBaseLocalId);
            if (targetItem == null || !targetItem.IsValid)
            {
                Log.WarnFormat("[RuneExtraction] Target base item LocalId={0} not found in main inventory.", targetBaseLocalId);
                return false;
            }

            int socketCount = 0;
            bool isCorrupted = false;
            var socketedRunes = new List<string>();
            try
            {
                socketCount = targetItem.SocketCount;
                isCorrupted = targetItem.IsCorrupted;
                var gems = targetItem.SocketedGems;
                if (gems != null)
                {
                    foreach (var sg in gems)
                    {
                        if (sg == null)
                            continue;
                        if (!string.IsNullOrWhiteSpace(sg.Name))
                            socketedRunes.Add(sg.Name);
                        else if (!string.IsNullOrWhiteSpace(sg.FullName))
                            socketedRunes.Add(sg.FullName);
                    }
                }
            }
            catch (Exception ex)
            {
                Log.WarnFormat("[RuneExtraction] Failed reading socket metadata for '{0}': {1}", targetItem.Name, ex.Message);
                return false;
            }

            if (!IsValidExtractionBase(isCorrupted, socketCount, socketedRunes, priceEx: 0.0, maxBasePriceEx: maxBasePriceEx))
            {
                Log.WarnFormat("[RuneExtraction] Item '{0}' (sockets={1}, corrupted={2}) is not a valid extraction base.",
                    targetItem.Name, socketCount, isCorrupted);
                return false;
            }

            var inv = invControl.Inventory;
            bool hasGreater = inv.Items.Any(i => i != null && string.Equals(i.Name, greaterRuneName, StringComparison.OrdinalIgnoreCase));
            bool hasMasterwork = inv.Items.Any(i => i != null && string.Equals(i.Name, masterworkRuneName, StringComparison.OrdinalIgnoreCase));
            bool hasExtraction = inv.Items.Any(i => i != null && string.Equals(i.Name, extractionOrbName, StringComparison.OrdinalIgnoreCase));

            if (!hasGreater || !hasMasterwork || !hasExtraction)
            {
                Log.InfoFormat("[RuneExtraction] Scaffolding ready for '{0}' ({1} sockets, corrupted={2}), awaiting materials (Greater={3}, Masterwork={4}, Extraction={5}).",
                    targetItem.Name, socketCount, isCorrupted, hasGreater, hasMasterwork, hasExtraction);
                return false;
            }

            await Humanizer.SleepRangeAsync(110, 220);

            Log.InfoFormat("[RuneExtraction] Verified '{0}' (LocalId={1}, sockets={2}, corrupted={3}) with all materials present. Quote recovered Perfect Runes in Divine Orb (never >500 Exalted Orb).",
                targetItem.Name, targetBaseLocalId, socketCount, isCorrupted);
            return false;
        }
    }
}
