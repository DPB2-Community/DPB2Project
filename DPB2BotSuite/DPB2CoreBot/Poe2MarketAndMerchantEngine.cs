using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using DreamPoeBot.Common;
using DreamPoeBot.Loki.Bot;
using DreamPoeBot.Loki.Common;
using DreamPoeBot.Loki.Coroutine;
using DreamPoeBot.Loki.Game;
using DreamPoeBot.Loki.Game.GameData;
using DreamPoeBot.Loki.Game.Objects;
using log4net;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DPB2BotSuite.Bot
{
    public sealed class StashBankrollSnapshot
    {
        public int Gold { get; set; }
        public int ExaltedOrbs { get; set; }
        public int DivineOrbs { get; set; }
        public int ChaosOrbs { get; set; }
        public int RegalOrbs { get; set; }
        public int AlchemyOrbs { get; set; }
        public int AnnulmentOrbs { get; set; }
        public int TransmutationOrbs { get; set; }
        public int AugmentationOrbs { get; set; }
        public int VaalOrbs { get; set; }
        public bool StashScanned { get; set; }
        public int MaxSingleItemExaltBudget { get; set; }
        public bool MeetsGoldReserveFloor { get; set; }
        public DateTime LastUpdatedUtc { get; set; } = DateTime.UtcNow;
    }

    public sealed class MerchantPriceQuote
    {
        public bool ShouldListInMerchant { get; set; }
        public LokiPoe.InGameState.PriceCurrencyEnum Currency { get; set; } = LokiPoe.InGameState.PriceCurrencyEnum.ExaltedOrb;
        public int Quantity { get; set; }
        public string Reason { get; set; } = string.Empty;
        public bool IsJackpotHold { get; set; }
        public bool UsedTier3Proxy { get; set; }
        public double Tier3SecondFloorEx { get; set; }
        public double Tier3ThirdFloorEx { get; set; }
        public int DecayStage { get; set; }
        public string Category { get; set; } = string.Empty;
        public int UndercutPercent { get; set; } = 15;
        public double ListedPriceEx { get; set; }
    }

    public sealed class Tier3PriceCheckResult
    {
        public bool Success { get; set; }
        public bool FromProxy { get; set; }
        public double FirstFloorEx { get; set; }
        public double SecondFloorEx { get; set; }
        public double ThirdFloorEx { get; set; }
        public double MedianEx { get; set; }
        public int ListingCount { get; set; }
        public DateTime CheckedAtUtc { get; set; } = DateTime.UtcNow;
        public string Reason { get; set; } = string.Empty;
    }

    public sealed class TrimmedTrade2AffixFilter
    {
        public string StatId { get; set; } = string.Empty;
        public double MinValue { get; set; }
        public string Label { get; set; } = string.Empty;
        public double WeightedScore { get; set; }
    }

    public sealed class PendingFlipRelistEntry
    {
        public string OrderId { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string BaseType { get; set; } = string.Empty;
        public double BoughtPriceEx { get; set; }
        public double TargetRelistPriceEx { get; set; }
        public double MinProfitEx { get; set; }
        public int GoldSpent { get; set; }
        public string Status { get; set; } = "PendingRelist"; // PendingRelist, Listed
        public DateTime PurchasedAtUtc { get; set; } = DateTime.UtcNow;
    }

    public sealed class SlotBiSUpgradeQuery
    {
        public string SlotName { get; set; } = string.Empty;
        public string TradeCategory { get; set; } = string.Empty;
        public string EquippedItemName { get; set; } = string.Empty;
        public double EquippedScore { get; set; }
        public double TargetMinScore { get; set; }
        public int MaxLevelReq { get; set; }
        public int MaxStrReq { get; set; }
        public int MaxDexReq { get; set; }
        public int MaxIntReq { get; set; }
        public int RequiredMinSpirit { get; set; }
        public int RequiredMinTotalResist { get; set; }
        public int MaxExaltPrice { get; set; }
        public string League { get; set; } = string.Empty;
        public string StatelessSecurableUrl { get; set; } = string.Empty;
        public string RawQueryJson { get; set; } = string.Empty;
    }

    public sealed class MerchantListingCandidate
    {
        public int LocalId { get; set; }
        public string Key { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public double ListedPriceEx { get; set; }
        public int DecayStage { get; set; }
        public double MinutesUnsold { get; set; }
        public bool IsJackpotHold { get; set; }
    }

    /// <summary>
    /// End-to-end Path of Exile 2 Market ("/") & Ange MerchantUI ("Instant Buyout" / securable) Engine:
    /// 1. Audits Stash & Character Bankroll (Gold + Exalted/Divine/Chaos Orbs) with Bankroll Safety Guards.
    /// 2. Automates Ange's MerchantUI: collects Earnings (FastMoveAllEarnings) and auto-lists/prices Uniques & high-score Rares via DisplayNoteUi.
    /// 3. Generates Best-in-Slot (BiS) stateless GZIP-Base64 Trade2 'securable' (Instant Buyout Only) queries pre-filtered by Character Level, Str/Dex/Int ceilings, Spirit, and 75% Resistance Caps.
    /// 4. Executes Seller Hideout Instant Buyout pickup: detects NPCBuyWindowUi.HighlightedItems (violet blinking frame), verifies item requirements/upgrade math & Gold fee, calls FastMove, and calls LeaveHideout().
    /// </summary>
    public static class Poe2MarketAndMerchantEngine
    {
        private static readonly ILog Log = Logger.GetLoggerInstanceForType();
        private sealed class ActiveMerchantListingRecord
        {
            public string Category { get; set; } = "Rare_Gear";
            public int UndercutPercent { get; set; } = 15;
            public double ListedPriceEx { get; set; }
            public DateTime FirstListedUtc { get; set; } = DateTime.UtcNow;
        }

        private static readonly HashSet<int> PricedMerchantItemLocalIds = new HashSet<int>();
        private static readonly Dictionary<int, int> ItemRepriceStage = new Dictionary<int, int>();
        private static Dictionary<string, int> ItemRepriceStageByKey = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<int> PurchasedHighlightLocalIds = new HashSet<int>();
        private static Dictionary<string, DateTime> ListedItemTimestampsUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, ActiveMerchantListingRecord> ActiveMerchantListingMeta = new Dictionary<string, ActiveMerchantListingRecord>(StringComparer.OrdinalIgnoreCase);
        private static readonly ConcurrentDictionary<string, DateTime> FaustusOrderPlacedAtUtc = new ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static bool _listedMerchantItemsLoaded;
        private static readonly List<PendingFlipRelistEntry> FlipRelistEntries = new List<PendingFlipRelistEntry>();
        private static readonly object FlipLock = new object();
        private static bool _loadedFlipRelists;
        private static readonly Stopwatch LinkExportThrottleSw = Stopwatch.StartNew();
        private static readonly Stopwatch AutonomousTradeThrottleSw = Stopwatch.StartNew();
        private static readonly Stopwatch ProxyOfflineCooldownSw = new Stopwatch();
        private static readonly ConcurrentDictionary<string, Tier3PriceCheckResult> Tier3PriceCache = new ConcurrentDictionary<string, Tier3PriceCheckResult>(StringComparer.OrdinalIgnoreCase);
        private static DateTime _trade2BackoffUntilUtc = DateTime.MinValue;
        private static int _consecutive429Backoffs;
        private static readonly Stopwatch _tier3MinGapSw = new Stopwatch();
        private static int _tier3ChecksThisVisit;
        private static int _tier3PriorityChecksThisVisit;
        private const int MaxTier3ChecksPerVisit = 3;
        private const int MaxTier3PriorityReservePerVisit = 2;
        private static readonly object SurplusTabletLock = new object();
        private static readonly HashSet<int> TaggedSurplusTabletLocalIds = new HashSet<int>();
        private static readonly HashSet<string> _evictedDeadStockKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _evictedOnceForMoveKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static int LastKnownActiveExchangeOrderCount { get; internal set; }
        public static bool ListMidTierInChaosOverride { get; set; }
        private static readonly HttpClient Tier3ProxyHttpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(8.0) };
        private const string LocalTradeProxyBaseUrl = "http://127.0.0.1:17890";
        public const double OutlierJackpotThresholdDivines = 1.5;
        public const double OutlierJackpotFloorDivines = 1.0;
        private static bool _hasExportedLinksOnce;
        private static bool _loadedCachedBankroll;
        private static string BankrollCachePath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins", "DPB2CoreBot", "LastKnownBankroll.json");
        private static string FlipRelistCachePath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins", "DPB2CoreBot", "PendingFlipRelistItems.json");

        private static readonly object PricerExtractsLock = new object();
        private static bool _pricerExtractsLoaded;
        private static readonly HashSet<string> PricerRuneNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> PricerRareRuneNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> PricerTabletKindNames = new List<string>();
        private static readonly Dictionary<string, string> PricerTabletModNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> PricerWaystoneModNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private static string ResolvePricerExtractPath(string fileName)
        {
            string[] candidates =
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins", "DPB2CoreBot", "poe2pricer-extracts", fileName),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "tools", "poe2pricer-extracts", "data", fileName),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "tools", "poe2pricer-extracts", "data", fileName),
                WorkspacePathResolver.CombineWorkspace("tools", "poe2pricer-extracts", "data", fileName)
            };
            return candidates.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p));
        }

        public static void EnsurePoe2PricerExtractsLoaded()
        {
            if (_pricerExtractsLoaded) return;
            lock (PricerExtractsLock)
            {
                if (_pricerExtractsLoaded) return;
                _pricerExtractsLoaded = true;

                try
                {
                    string runesPath = ResolvePricerExtractPath("runes.json");
                    if (!string.IsNullOrEmpty(runesPath))
                    {
                        var root = JObject.Parse(File.ReadAllText(runesPath));
                        var arr = root["runes"] as JArray;
                        if (arr != null)
                        {
                            foreach (var r in arr)
                            {
                                string enName = r?["name"]?["en"]?.ToString();
                                if (!string.IsNullOrWhiteSpace(enName))
                                {
                                    PricerRuneNames.Add(enName.Trim());
                                    if (r?["rare"]?.Value<bool>() == true)
                                        PricerRareRuneNames.Add(enName.Trim());
                                }
                            }
                        }
                    }
                }
                catch { }

                try
                {
                    string tabletPath = ResolvePricerExtractPath("tablet_mods.json");
                    if (!string.IsNullOrEmpty(tabletPath))
                    {
                        var root = JObject.Parse(File.ReadAllText(tabletPath));
                        if (root["kinds"] is JArray kinds)
                        {
                            foreach (var k in kinds)
                            {
                                string name = k?["name"]?.ToString();
                                if (!string.IsNullOrWhiteSpace(name))
                                    PricerTabletKindNames.Add(name.Trim());
                            }
                        }
                        if (root["mods"] is JArray mods)
                        {
                            foreach (var m in mods)
                            {
                                string modName = m?["names"]?.FirstOrDefault()?.ToString();
                                if (m?["lines"] is JArray lines)
                                {
                                    foreach (var l in lines)
                                    {
                                        string stat = l?["stat"]?.ToString();
                                        if (!string.IsNullOrWhiteSpace(stat) && !string.IsNullOrWhiteSpace(modName))
                                            PricerTabletModNames[stat.Trim()] = modName.Trim();
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }

                try
                {
                    string waystonePath = ResolvePricerExtractPath("waystone_mods.json");
                    if (!string.IsNullOrEmpty(waystonePath))
                    {
                        var root = JObject.Parse(File.ReadAllText(waystonePath));
                        if (root["mods"] is JArray mods)
                        {
                            foreach (var m in mods)
                            {
                                string modName = m?["names"]?.FirstOrDefault()?.ToString();
                                if (m?["lines"] is JArray lines)
                                {
                                    foreach (var l in lines)
                                    {
                                        string stat = l?["stat"]?.ToString();
                                        if (!string.IsNullOrWhiteSpace(stat) && !string.IsNullOrWhiteSpace(modName))
                                            PricerWaystoneModNames[stat.Trim()] = modName.Trim();
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }
        }

        public static (int Runes, int TabletKinds, int TabletMods, int WaystoneMods) GetLoadedPricerExtractCounts()
        {
            EnsurePoe2PricerExtractsLoaded();
            lock (PricerExtractsLock)
            {
                return (PricerRuneNames.Count, PricerTabletKindNames.Count, PricerTabletModNames.Count, PricerWaystoneModNames.Count);
            }
        }

        public static double EstimateNonGearExaltValue(Item item, out string reason)
        {
            reason = string.Empty;
            if (item == null || !item.IsValid)
                return 0.0;

            EnsurePoe2PricerExtractsLoaded();

            string name = item.Name ?? string.Empty;
            string fullName = item.FullName ?? string.Empty;
            string cls = item.Class ?? string.Empty;
            string meta = item.Metadata ?? string.Empty;

            // 1. Inscribed Ultimatums (UltimatumKeyComponent)
            if (string.Equals(cls, "Inscribed Ultimatum", StringComparison.OrdinalIgnoreCase) ||
                meta.Contains("UltimatumKey", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Inscribed Ultimatum", StringComparison.OrdinalIgnoreCase))
            {
                int areaLv = 0;
                int trials = 0;
                string hint = string.Empty;
                try
                {
                    var uk = item.Components?.UltimatumKeyComponent;
                    if (uk != null)
                    {
                        areaLv = uk.AreaLevel;
                        trials = uk.NumberOfTrials;
                        hint = uk.TrialHint.ToString();
                    }
                }
                catch { }

                double est = areaLv >= 75 && trials >= 10 ? 35.0 :
                             areaLv >= 75 ? 18.0 :
                             trials >= 7 ? 8.0 : 4.0;
                if (hint.Contains("Trialmaster", StringComparison.OrdinalIgnoreCase) ||
                    hint.Contains("Fate", StringComparison.OrdinalIgnoreCase))
                    est = Math.Max(est, 45.0);

                reason = $"Inscribed Ultimatum (Lv{areaLv}, Trials={trials})";
                return est;
            }

            // 2. Waystones (T15-T16)
            if (string.Equals(cls, "Waystone", StringComparison.OrdinalIgnoreCase) ||
                meta.Contains("Waystone", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Waystone", StringComparison.OrdinalIgnoreCase))
            {
                int tier = item.MapTier;
                if (tier < 15)
                    return 0.0;

                double est = tier >= 16 ? 25.0 : 8.0;
                int statCount = 0;
                try { statCount = item.Stats?.Count ?? 0; } catch { }
                if (statCount >= 6) est += 10.0;
                else if (statCount >= 4) est += 4.0;
                if (item.IsCorrupted && tier >= 16) est += 10.0;

                reason = $"Waystone T{tier} (Stats={statCount}, PricerMods={PricerWaystoneModNames.Count})";
                return est;
            }

            // 3. Tablets (matched against tablet_mods.json kinds & mods)
            if (string.Equals(cls, "Tablet", StringComparison.OrdinalIgnoreCase) ||
                meta.Contains("TowerAugment", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Tablet", StringComparison.OrdinalIgnoreCase) ||
                fullName.Contains("Tablet", StringComparison.OrdinalIgnoreCase))
            {
                string combined = $"{fullName} {name}";
                string matchedKind = PricerTabletKindNames.FirstOrDefault(k => combined.Contains(k, StringComparison.OrdinalIgnoreCase)) ?? "Precursor Tablet";
                double est =
                    matchedKind.Contains("Overseer", StringComparison.OrdinalIgnoreCase) ? 25.0 :
                    matchedKind.Contains("Breach", StringComparison.OrdinalIgnoreCase) ? 18.0 :
                    matchedKind.Contains("Ritual", StringComparison.OrdinalIgnoreCase) ? 18.0 :
                    matchedKind.Contains("Delirium", StringComparison.OrdinalIgnoreCase) ? 16.0 :
                    matchedKind.Contains("Abyss", StringComparison.OrdinalIgnoreCase) ? 15.0 :
                    matchedKind.Contains("Expedition", StringComparison.OrdinalIgnoreCase) ? 12.0 : 10.0;

                int statCount = 0;
                try { statCount = item.Stats?.Count ?? 0; } catch { }
                if (statCount >= 2) est += 5.0;

                reason = $"Tablet '{matchedKind}' (Stats={statCount})";
                return est;
            }

            // 4. Runes & Soul Cores (matched against runes.json & Soul Core names; consult live currency rates with conservative floors)
            if (meta.Contains("SoulCore", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Soul Core", StringComparison.OrdinalIgnoreCase) ||
                fullName.Contains("Soul Core", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(cls, "Rune", StringComparison.OrdinalIgnoreCase) ||
                meta.Contains("Rune", StringComparison.OrdinalIgnoreCase) ||
                PricerRuneNames.Contains(name))
            {
                if (name.Contains("Lesser", StringComparison.OrdinalIgnoreCase) ||
                    fullName.Contains("Lesser", StringComparison.OrdinalIgnoreCase))
                {
                    // Bulk/campaign Lesser Runes clutter Ange Merchant tabs and waste Tier-3 checks.
                    return 0.0;
                }

                string displayName = !string.IsNullOrEmpty(fullName) ? fullName : name;
                double liveRate = Poe2AutoCraftingEngine.GetCurrencyExaltRate(displayName, 0.0);
                if (liveRate <= 0.0 && !string.Equals(displayName, name, StringComparison.OrdinalIgnoreCase))
                    liveRate = Poe2AutoCraftingEngine.GetCurrencyExaltRate(name, 0.0);

                double est;
                if (liveRate > 0.0)
                {
                    est = liveRate;
                }
                else if (name.Contains("Soul Core", StringComparison.OrdinalIgnoreCase) || fullName.Contains("Soul Core", StringComparison.OrdinalIgnoreCase))
                {
                    est = name.Contains("Azcapa", StringComparison.OrdinalIgnoreCase) ? 120.0 :
                          (name.Contains("Zalatl", StringComparison.OrdinalIgnoreCase) ||
                           name.Contains("Citaqualotl", StringComparison.OrdinalIgnoreCase) ||
                           name.Contains("Tacati", StringComparison.OrdinalIgnoreCase)) ? 30.0 : 12.0;
                }
                else if (PricerRareRuneNames.Contains(name))
                {
                    est = 15.0;
                }
                else if (name.Contains("Greater", StringComparison.OrdinalIgnoreCase))
                {
                    est = 10.0;
                }
                else
                {
                    est = 5.0;
                }

                reason = $"Rune/SoulCore '{displayName}'";
                return est;
            }

            // 5. Jewels (Magic / Rare)
            if (string.Equals(cls, "Jewel", StringComparison.OrdinalIgnoreCase) ||
                meta.Contains("Jewel", StringComparison.OrdinalIgnoreCase))
            {
                if (!item.IsIdentified)
                    return 0.0;

                int statCount = 0;
                try { statCount = item.Stats?.Count ?? 0; } catch { }
                double score = 0.0;
                try { score = Poe2LootTriageEngine.ComputeWitchWeightedScore(item); } catch { }

                if (statCount < 2 && score < 40.0)
                    return 0.0;

                double est = Math.Max(statCount >= 3 ? 12.0 : 6.0, score * 0.25);
                reason = $"Jewel '{(!string.IsNullOrEmpty(fullName) ? fullName : name)}' (Stats={statCount}, Score={score:F1})";
                return est;
            }

            return 0.0;
        }

        public static StashBankrollSnapshot CurrentBankroll { get; private set; } = new StashBankrollSnapshot();

        private static void EnsureCachedBankrollLoaded()
        {
            if (_loadedCachedBankroll) return;
            _loadedCachedBankroll = true;
            try
            {
                if (!CurrentBankroll.StashScanned && File.Exists(BankrollCachePath))
                {
                    var cached = JsonConvert.DeserializeObject<StashBankrollSnapshot>(File.ReadAllText(BankrollCachePath));
                    if (cached != null && cached.StashScanned)
                        CurrentBankroll = cached;
                }
            }
            catch { }
        }

        private static void SaveCachedBankroll(StashBankrollSnapshot snap)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(BankrollCachePath));
                File.WriteAllText(BankrollCachePath, JsonConvert.SerializeObject(snap, Formatting.Indented));
            }
            catch { }
        }

        private static void EnsureFlipRelistsLoaded()
        {
            if (_loadedFlipRelists) return;
            lock (FlipLock)
            {
                if (_loadedFlipRelists) return;
                _loadedFlipRelists = true;
                try
                {
                    if (File.Exists(FlipRelistCachePath))
                    {
                        var loaded = JsonConvert.DeserializeObject<List<PendingFlipRelistEntry>>(File.ReadAllText(FlipRelistCachePath));
                        if (loaded != null)
                            FlipRelistEntries.AddRange(loaded);
                    }
                }
                catch { }
            }
        }

        private static void SaveFlipRelistsLocked()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FlipRelistCachePath));
                File.WriteAllText(FlipRelistCachePath, JsonConvert.SerializeObject(FlipRelistEntries, Formatting.Indented));
            }
            catch { }
        }

        public static void RecordFlipPurchaseForRelist(
            string itemName,
            string baseType,
            double boughtPriceEx,
            double targetRelistPriceEx,
            double minProfitEx,
            int goldSpent,
            string orderId)
        {
            EnsureFlipRelistsLoaded();
            lock (FlipLock)
            {
                var existing = FlipRelistEntries.FirstOrDefault(e =>
                    string.Equals(e.Status, "PendingRelist", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(e.ItemName, itemName ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(e.BaseType, baseType ?? string.Empty, StringComparison.OrdinalIgnoreCase));
                if (existing != null)
                {
                    existing.TargetRelistPriceEx = Math.Max(existing.TargetRelistPriceEx, targetRelistPriceEx);
                    existing.MinProfitEx = Math.Max(existing.MinProfitEx, minProfitEx);
                    existing.PurchasedAtUtc = DateTime.UtcNow;
                    if (!string.IsNullOrEmpty(orderId))
                        existing.OrderId = orderId;
                }
                else
                {
                    FlipRelistEntries.Add(new PendingFlipRelistEntry
                    {
                        OrderId = orderId ?? string.Empty,
                        ItemName = itemName ?? string.Empty,
                        BaseType = baseType ?? string.Empty,
                        BoughtPriceEx = boughtPriceEx,
                        TargetRelistPriceEx = targetRelistPriceEx,
                        MinProfitEx = minProfitEx,
                        GoldSpent = goldSpent,
                        Status = "PendingRelist",
                        PurchasedAtUtc = DateTime.UtcNow
                    });
                }
                SaveFlipRelistsLocked();
            }
        }

        private static bool TryGetFlipRelistEntry(Item item, out PendingFlipRelistEntry entry)
        {
            entry = null;
            if (item == null || !item.IsValid)
                return false;

            // Never hijack Normal or Magic items via FlipRelist entries (prevents stale ghost entries from matching random bases)
            if (item.Rarity == Rarity.Normal || item.Rarity == Rarity.Magic)
                return false;

            EnsureFlipRelistsLoaded();
            string fullName = item.FullName ?? string.Empty;
            string baseName = item.Name ?? string.Empty;
            bool allowBaseAsItemName = item.Rarity == Rarity.Unique ||
                                       item.Rarity == Rarity.Currency ||
                                       EstimateNonGearExaltValue(item, out _) > 0.0;

            lock (FlipLock)
            {
                entry = FlipRelistEntries.FirstOrDefault(e =>
                    string.Equals(e.Status, "PendingRelist", StringComparison.OrdinalIgnoreCase) &&
                    ((!string.IsNullOrWhiteSpace(fullName) && string.Equals(e.ItemName, fullName, StringComparison.OrdinalIgnoreCase)) ||
                     (allowBaseAsItemName && !string.IsNullOrWhiteSpace(baseName) && string.Equals(e.ItemName, baseName, StringComparison.OrdinalIgnoreCase))));
                return entry != null;
            }
        }

        private static void MarkFlipRelistListed(PendingFlipRelistEntry entry)
        {
            if (entry == null) return;
            lock (FlipLock)
            {
                entry.Status = "Listed";
                SaveFlipRelistsLocked();
            }
        }

        /// <summary>
        /// Updates the live bankroll snapshot using current character Gold and Main Inventory + open Stash tabs.
        /// </summary>
        public static StashBankrollSnapshot AuditBankroll(DPB2CoreSettings settings)
        {
            try
            {
                EnsureCachedBankrollLoaded();
                if (!LokiPoe.IsInGame || LokiPoe.Me == null)
                    return CurrentBankroll;

                int gold = 0;
                try { gold = (int)Math.Min((uint)int.MaxValue, LokiPoe.InstanceInfo.PlayerGolds); } catch { }

                int invExalt = CountCurrencyInMainInventory("Exalted Orb");
                int invDivine = CountCurrencyInMainInventory("Divine Orb");
                int invChaos = CountCurrencyInMainInventory("Chaos Orb");
                int invRegal = CountCurrencyInMainInventory("Regal Orb");
                int invAlch = CountCurrencyInMainInventory("Orb of Alchemy");
                int invAnnul = CountCurrencyInMainInventory("Orb of Annulment");
                int invTransmute = CountCurrencyInMainInventory("Orb of Transmutation");
                int invAug = CountCurrencyInMainInventory("Orb of Augmentation");
                int invVaal = CountCurrencyInMainInventory("Vaal Orb");

                int stashExalt = 0, stashDivine = 0, stashChaos = 0, stashRegal = 0, stashAlch = 0, stashAnnul = 0;
                int stashTransmute = 0, stashAug = 0, stashVaal = 0;
                bool stashScanned = CurrentBankroll.StashScanned;

                bool isCurrencyTabActive = LokiPoe.InGameState.StashUi.IsOpened &&
                                           LokiPoe.InGameState.StashUi.StashTabInfo?.TabType == InventoryTabType.Currency;

                if (isCurrencyTabActive)
                {
                    stashScanned = true;
                    stashExalt = CountCurrencyInOpenStash("Exalted Orb");
                    stashDivine = CountCurrencyInOpenStash("Divine Orb");
                    stashChaos = CountCurrencyInOpenStash("Chaos Orb");
                    stashRegal = CountCurrencyInOpenStash("Regal Orb");
                    stashAlch = CountCurrencyInOpenStash("Orb of Alchemy");
                    stashAnnul = CountCurrencyInOpenStash("Orb of Annulment");
                    stashTransmute = CountCurrencyInOpenStash("Orb of Transmutation");
                    stashAug = CountCurrencyInOpenStash("Orb of Augmentation");
                    stashVaal = CountCurrencyInOpenStash("Vaal Orb");
                }
                else
                {
                    // Preserve last known CurrencyTab counts when StashUi is closed OR open on a non-Currency tab (e.g. DUMP / CRAFT)
                    stashExalt = Math.Max(0, CurrentBankroll.ExaltedOrbs - invExalt);
                    stashDivine = Math.Max(0, CurrentBankroll.DivineOrbs - invDivine);
                    stashChaos = Math.Max(0, CurrentBankroll.ChaosOrbs - invChaos);
                    stashRegal = Math.Max(0, CurrentBankroll.RegalOrbs - invRegal);
                    stashAlch = Math.Max(0, CurrentBankroll.AlchemyOrbs - invAlch);
                    stashAnnul = Math.Max(0, CurrentBankroll.AnnulmentOrbs - invAnnul);
                    stashTransmute = Math.Max(0, CurrentBankroll.TransmutationOrbs - invTransmute);
                    stashAug = Math.Max(0, CurrentBankroll.AugmentationOrbs - invAug);
                    stashVaal = Math.Max(0, CurrentBankroll.VaalOrbs - invVaal);
                }

                int totalExalts = invExalt + stashExalt;
                bool meetsGoldFloor = gold >= settings.MinGoldReserveFloor;

                int maxBudget = 0;
                if (meetsGoldFloor && totalExalts >= 2)
                {
                    int pctCap = Math.Max(1, (int)Math.Floor(totalExalts * (settings.MaxSingleItemExaltPercent / 100.0)));
                    maxBudget = Math.Min(settings.MaxSingleItemExaltHardCap, pctCap);
                }

                CurrentBankroll = new StashBankrollSnapshot
                {
                    Gold = gold,
                    ExaltedOrbs = totalExalts,
                    DivineOrbs = invDivine + stashDivine,
                    ChaosOrbs = invChaos + stashChaos,
                    RegalOrbs = invRegal + stashRegal,
                    AlchemyOrbs = invAlch + stashAlch,
                    AnnulmentOrbs = invAnnul + stashAnnul,
                    TransmutationOrbs = invTransmute + stashTransmute,
                    AugmentationOrbs = invAug + stashAug,
                    VaalOrbs = invVaal + stashVaal,
                    StashScanned = stashScanned,
                    MaxSingleItemExaltBudget = maxBudget,
                    MeetsGoldReserveFloor = meetsGoldFloor,
                    LastUpdatedUtc = DateTime.UtcNow
                };

                if (isCurrencyTabActive)
                    SaveCachedBankroll(CurrentBankroll);
            }
            catch (Exception ex)
            {
                Log.DebugFormat("[Poe2MarketAndMerchantEngine] AuditBankroll error: {0}", ex.Message);
            }

            return CurrentBankroll;
        }

        /// <summary>
        /// EODdb 5-League Treasury Rule: Exalted Orbs consistently decay after early-league peak.
        /// Keeps a working Exalt liquidity reserve for trades/fees and recommends rotating surplus into Divine Orbs.
        /// </summary>
        public static (bool ShouldRotate, int SurplusExalts, int TargetDivines) EvaluateExaltedTreasuryRotation(
            StashBankrollSnapshot bankroll,
            double divineInExalt,
            int workingExaltReserve = 250)
        {
            if (bankroll == null || divineInExalt <= 1.0)
                return (false, 0, 0);

            int surplus = bankroll.ExaltedOrbs - Math.Max(50, workingExaltReserve);
            if (surplus < divineInExalt)
                return (false, 0, 0);

            int targetDivines = (int)Math.Floor(surplus / divineInExalt);
            return targetDivines > 0 ? (true, surplus, targetDivines) : (false, 0, 0);
        }

        private static int CountCurrencyInMainInventory(string currencyName)
        {
            try
            {
                var items = LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.Inventory?.Items;
                if (items == null) return 0;
                return items
                    .Where(i => i != null && i.IsValid && string.Equals(i.Name, currencyName, StringComparison.OrdinalIgnoreCase))
                    .Sum(i => Math.Max(1, i.StackCount));
            }
            catch
            {
                return 0;
            }
        }

        private static int CountCurrencyInOpenStash(string currencyName)
        {
            int count = 0;
            try
            {
                var currCtrl = LokiPoe.InGameState.StashUi.CurrencyTab.GetByName(currencyName);
                var currItem = currCtrl?.CustomTabItem;
                if (currItem != null && currItem.IsValid)
                {
                    count += Math.Max(1, currItem.StackCount);
                }
            }
            catch { }

            try
            {
                var tabItems = LokiPoe.InGameState.StashUi.InventoryControl?.Inventory?.Items;
                if (tabItems != null)
                {
                    count += tabItems
                        .Where(i => i != null && i.IsValid && string.Equals(i.Name, currencyName, StringComparison.OrdinalIgnoreCase))
                        .Sum(i => Math.Max(1, i.StackCount));
                }
            }
            catch { }

            return count;
        }

        /// <summary>
        /// Builds a deterministic cache key for Tier 3 price checks and Decay-Ladder tracking.
        /// </summary>
        public static string GetTier3ItemFingerprint(Item item)
        {
            if (item == null || !item.IsValid)
                return string.Empty;

            if (item.Rarity == Rarity.Unique)
                return $"U|{item.FullName ?? item.Name}|{item.RequiredLevel}";

            string topMods = string.Empty;
            try
            {
                var trimmed = ExtractTopValueDrivingAffixes(item, 3);
                if (trimmed.Count > 0)
                    topMods = string.Join(";", trimmed.Select(t => $"{t.StatId}>={Math.Floor(t.MinValue)}"));
            }
            catch { }

            return $"R|{item.Class}|{item.Name}|{item.ItemLevel}|{item.RequiredLevel}|{topMods}";
        }

        public static void SetCachedTier3Price(string fingerprint, Tier3PriceCheckResult result)
        {
            if (!string.IsNullOrWhiteSpace(fingerprint) && result != null)
                Tier3PriceCache[fingerprint] = result;
        }

        public static double GetTier3CacheTtlMinutes(Tier3PriceCheckResult cached)
        {
            if (cached == null || !cached.Success)
                return 5.0;
            return cached.ListingCount > 0 ? 30.0 : 15.0;
        }

        public static bool TryConsumeTier3VisitBudget(
            bool isPriorityProfitStopOrHighValue,
            ref int generalUsed,
            ref int priorityReserveUsed)
        {
            if (generalUsed < MaxTier3ChecksPerVisit)
            {
                generalUsed++;
                return true;
            }
            if (isPriorityProfitStopOrHighValue && priorityReserveUsed < MaxTier3PriorityReservePerVisit)
            {
                priorityReserveUsed++;
                return true;
            }
            return false;
        }

        public static bool TryGetCachedTier3Price(string fingerprint, out Tier3PriceCheckResult result)
        {
            result = null;
            if (string.IsNullOrWhiteSpace(fingerprint))
                return false;

            if (Tier3PriceCache.TryGetValue(fingerprint, out var cached))
            {
                double ttlMinutes = GetTier3CacheTtlMinutes(cached);
                if ((DateTime.UtcNow - cached.CheckedAtUtc).TotalMinutes < ttlMinutes)
                {
                    result = cached;
                    return true;
                }
            }
            return false;
        }

        public static void ClearTier3PriceCache()
        {
            Tier3PriceCache.Clear();
            _trade2BackoffUntilUtc = DateTime.MinValue;
            _consecutive429Backoffs = 0;
            ProxyOfflineCooldownSw.Reset();
        }

        /// <summary>
        /// Trims normalized item stats to the top 2-3 highest-value Trade2 stat filters
        /// so /api/trade2/search stays under GGG complexity caps and avoids over-constraining.
        /// </summary>
        public static List<TrimmedTrade2AffixFilter> TrimToTopValueDrivingAffixes(
            IReadOnlyDictionary<string, double> normalizedStats,
            int maxAffixes = 3)
        {
            var candidates = new List<TrimmedTrade2AffixFilter>();
            if (normalizedStats == null || normalizedStats.Count == 0)
                return candidates;

            int cap = Math.Clamp(maxAffixes, 2, 3);

            double sumEleRes = 0.0;
            double sumLife = 0.0;
            double sumEs = 0.0;
            double sumChaosRes = 0.0;
            double sumAllSpell = 0.0;
            double sumChaosSpell = 0.0;
            double sumProjSkill = 0.0;
            double sumMoveSpeed = 0.0;
            double sumSpirit = 0.0;
            double sumSpellDmg = 0.0;
            double sumChaosDmg = 0.0;
            double sumCastSpeed = 0.0;

            foreach (var kvp in normalizedStats)
            {
                string k = kvp.Key ?? string.Empty;
                double v = kvp.Value;
                if (v <= 0 || double.IsNaN(v) || double.IsInfinity(v)) continue;

                if (k.Contains("ChaosSpell", StringComparison.OrdinalIgnoreCase))
                    sumChaosSpell += v;
                else if (k.Contains("AllSpell", StringComparison.OrdinalIgnoreCase) || k.Contains("GemLevel", StringComparison.OrdinalIgnoreCase))
                    sumAllSpell += v;
                else if (k.Contains("ProjectileSkill", StringComparison.OrdinalIgnoreCase))
                    sumProjSkill += v;
                else if (k.Contains("MovementVelocity", StringComparison.OrdinalIgnoreCase) ||
                         k.Contains("MovementSpeed", StringComparison.OrdinalIgnoreCase) ||
                         k.Contains("MoveSpeed", StringComparison.OrdinalIgnoreCase))
                    sumMoveSpeed += v;
                else if (k.Contains("Spirit", StringComparison.OrdinalIgnoreCase))
                    sumSpirit += v;
                else if (k.Contains("ResistAllElements", StringComparison.OrdinalIgnoreCase) ||
                         k.Contains("AllElementalResist", StringComparison.OrdinalIgnoreCase))
                    sumEleRes += v * 3.0;
                else if (k.Contains("FireResistance", StringComparison.OrdinalIgnoreCase) ||
                         k.Contains("ColdResistance", StringComparison.OrdinalIgnoreCase) ||
                         k.Contains("LightningResistance", StringComparison.OrdinalIgnoreCase))
                    sumEleRes += v;
                else if (k.Contains("ChaosResistance", StringComparison.OrdinalIgnoreCase))
                    sumChaosRes += v;
                else if (k.Contains("MaximumLife", StringComparison.OrdinalIgnoreCase) || k.Contains("BaseLife", StringComparison.OrdinalIgnoreCase))
                    sumLife += v;
                else if (k.Contains("EnergyShield", StringComparison.OrdinalIgnoreCase))
                    sumEs += v;
                else if (k.Contains("SpellDamage", StringComparison.OrdinalIgnoreCase))
                    sumSpellDmg += v;
                else if (k.Contains("ChaosDamage", StringComparison.OrdinalIgnoreCase))
                    sumChaosDmg += v;
                else if (k.Contains("CastSpeed", StringComparison.OrdinalIgnoreCase))
                    sumCastSpeed += v;
            }

            void TryAdd(string statId, string label, double val, double weight)
            {
                if (val <= 0) return;
                candidates.Add(new TrimmedTrade2AffixFilter
                {
                    StatId = statId,
                    Label = label,
                    MinValue = Math.Max(1.0, Math.Floor(val * 0.85)),
                    WeightedScore = val * weight
                });
            }

            TryAdd("explicit.stat_4226189338", "+Chaos Spell", sumChaosSpell, 45.0);
            TryAdd("explicit.stat_124131830", "+All Spell", sumAllSpell, 45.0);
            TryAdd("explicit.stat_1202301673", "+Projectile", sumProjSkill, 40.0);
            TryAdd("explicit.stat_3981240776", "Spirit", sumSpirit, 4.5);
            TryAdd("explicit.stat_2250533757", "Move Speed", sumMoveSpeed, 3.5);
            TryAdd("pseudo.pseudo_total_elemental_resistance", "Ele Res", sumEleRes, 2.5);
            TryAdd("pseudo.pseudo_total_chaos_resistance", "Chaos Res", sumChaosRes, 2.5);
            TryAdd("explicit.stat_2891184298", "Cast Speed", sumCastSpeed, 1.8);
            TryAdd("pseudo.pseudo_total_energy_shield", "Energy Shield", sumEs, 1.8);
            TryAdd("explicit.stat_2974417149", "Spell Dmg", sumSpellDmg, 1.5);
            TryAdd("explicit.stat_736967255", "Chaos Dmg", sumChaosDmg, 1.5);
            TryAdd("pseudo.pseudo_total_life", "Max Life", sumLife, 1.4);

            return candidates
                .OrderByDescending(c => c.WeightedScore)
                .Take(cap)
                .ToList();
        }

        public static List<TrimmedTrade2AffixFilter> ExtractTopValueDrivingAffixes(Item item, int maxAffixes = 3)
        {
            var dict = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            if (item == null || !item.IsValid)
                return new List<TrimmedTrade2AffixFilter>();

            try
            {
                var stats = item.Stats;
                if (stats != null)
                {
                    foreach (var kvp in stats)
                    {
                        if (kvp.Value <= 0) continue;
                        string key = kvp.Key.ToString();
                        double norm = Poe2LootTriageEngine.NormalizeStatValue(key, kvp.Value);
                        if (norm > 0)
                            dict[key] = dict.TryGetValue(key, out double cur) ? cur + norm : norm;
                    }
                }
            }
            catch { }

            return TrimToTopValueDrivingAffixes(dict, maxAffixes);
        }

        public static string MapItemClassToTrade2Category(string itemClass)
        {
            if (string.IsNullOrWhiteSpace(itemClass)) return string.Empty;
            string c = itemClass.Trim();
            if (c.Contains("Wand", StringComparison.OrdinalIgnoreCase)) return "weapon.wand";
            if (c.Contains("Sceptre", StringComparison.OrdinalIgnoreCase)) return "weapon.sceptre";
            if (c.Contains("Staff", StringComparison.OrdinalIgnoreCase) && !c.Contains("Quarterstaff", StringComparison.OrdinalIgnoreCase)) return "weapon.staff";
            if (c.Contains("Quarterstaff", StringComparison.OrdinalIgnoreCase)) return "weapon.warstaff";
            if (c.Contains("Bow", StringComparison.OrdinalIgnoreCase) && !c.Contains("Crossbow", StringComparison.OrdinalIgnoreCase)) return "weapon.bow";
            if (c.Contains("Crossbow", StringComparison.OrdinalIgnoreCase)) return "weapon.crossbow";
            if (c.Contains("Focus", StringComparison.OrdinalIgnoreCase)) return "armour.focus";
            if (c.Contains("Shield", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("Targe", StringComparison.OrdinalIgnoreCase)) return "armour.shield";
            if (c.Contains("Quiver", StringComparison.OrdinalIgnoreCase)) return "armour.quiver";
            if (c.Contains("Helmet", StringComparison.OrdinalIgnoreCase)) return "armour.helmet";
            if (c.Contains("Body Armour", StringComparison.OrdinalIgnoreCase)) return "armour.chest";
            if (c.Contains("Gloves", StringComparison.OrdinalIgnoreCase)) return "armour.gloves";
            if (c.Contains("Boots", StringComparison.OrdinalIgnoreCase)) return "armour.boots";
            if (c.Contains("Belt", StringComparison.OrdinalIgnoreCase)) return "accessory.belt";
            if (c.Contains("Amulet", StringComparison.OrdinalIgnoreCase)) return "accessory.amulet";
            if (c.Contains("Ring", StringComparison.OrdinalIgnoreCase)) return "accessory.ring";
            if (c.Contains("Jewel", StringComparison.OrdinalIgnoreCase)) return "jewel";
            return string.Empty;
        }

        /// <summary>
        /// Selects a conservative 2nd/3rd-floor price from Trade2 results, rejecting 1st/2nd-floor bait outliers.
        /// </summary>
        public static double SelectConservativeFloorPriceEx(double firstFloorEx, double secondFloorEx, double thirdFloorEx)
        {
            if (secondFloorEx <= 0 && thirdFloorEx <= 0)
                return Math.Max(0.0, firstFloorEx);

            if (secondFloorEx > 0 && thirdFloorEx > 0)
            {
                // Guard against 2nd-floor bait listing that is <40% of the 3rd-floor listing
                if (secondFloorEx < thirdFloorEx * 0.40)
                    return Math.Round(thirdFloorEx, 2);

                return Math.Round((secondFloorEx + thirdFloorEx) * 0.5, 2);
            }

            return Math.Round(thirdFloorEx > 0 ? thirdFloorEx : secondFloorEx, 2);
        }

        /// <summary>
        /// Async background Tier 3 /api/trade2 2nd/3rd-floor price check via DPB2MarketApp (:17890).
        /// Enforces 429 exponential backoff and 60s offline circuit-breaker (falling back cleanly to local weighted-sum).
        /// </summary>
        public static async Task<bool> TryQueryTier3Trade2PriceCheckAsync(Item item, DPB2CoreSettings settings)
        {
            if (item == null || !item.IsValid || settings == null)
                return false;

            string fp = GetTier3ItemFingerprint(item);
            if (string.IsNullOrWhiteSpace(fp) || TryGetCachedTier3Price(fp, out _))
                return false;

            if (DateTime.UtcNow < _trade2BackoffUntilUtc)
                return false;

            if (ProxyOfflineCooldownSw.IsRunning && ProxyOfflineCooldownSw.ElapsedMilliseconds < 60000)
                return false;

            if (_tier3MinGapSw.IsRunning && _tier3MinGapSw.ElapsedMilliseconds < 2000)
                return false;
            _tier3MinGapSw.Restart();

            try
            {
                var trimmed = item.Rarity == Rarity.Unique
                    ? new List<TrimmedTrade2AffixFilter>()
                    : ExtractTopValueDrivingAffixes(item, 3);

            if (item.Rarity != Rarity.Unique && trimmed.Count == 0)
                return false;

            // Never send uncrafted Normal/Magic gear or Jewel bases to Tier-3 Trade2 price-check
            // (prevents wasting rate-limit budget or falsely matching Rare comps on crafting bases).
            if ((item.Rarity == Rarity.Normal || item.Rarity == Rarity.Magic) &&
                !string.Equals(item.Class, "Inscribed Ultimatum", StringComparison.OrdinalIgnoreCase) &&
                !TabletManager.IsTablet(item) &&
                !WaystoneManager.IsWaystone(item))
            {
                return false;
            }

                var payload = new JObject
                {
                    ["league"] = string.IsNullOrWhiteSpace(settings.ActiveTrade2League) ? "Conquerors of Wraeclast" : settings.ActiveTrade2League,
                    ["itemName"] = item.Rarity == Rarity.Unique ? (item.FullName ?? item.Name ?? string.Empty) : string.Empty,
                    ["baseType"] = item.Name ?? string.Empty,
                    ["rarity"] = item.Rarity.ToString(),
                    ["category"] = MapItemClassToTrade2Category(item.Class),
                    ["itemLevel"] = item.ItemLevel,
                    ["limit"] = 6,
                    ["statFilters"] = new JArray(trimmed.Select(t => new JObject
                    {
                        ["id"] = t.StatId,
                        ["min"] = t.MinValue
                    }))
                };

                using var content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
                using var resp = await Tier3ProxyHttpClient.PostAsync($"{LocalTradeProxyBaseUrl}/api/trade2/price-check", content);
                string respBody = await resp.Content.ReadAsStringAsync();

                if ((int)resp.StatusCode == 429)
                {
                    _consecutive429Backoffs++;
                    double retrySec = 15.0 * Math.Pow(2, Math.Min(3, _consecutive429Backoffs - 1));
                    try
                    {
                        var errJson = JObject.Parse(respBody);
                        double srvRetry = errJson["retryAfterSeconds"]?.Value<double>() ?? 0.0;
                        if (srvRetry > retrySec) retrySec = srvRetry;
                    }
                    catch { }

                    retrySec = Math.Min(120.0, retrySec);
                    _trade2BackoffUntilUtc = DateTime.UtcNow.AddSeconds(retrySec);
                    Log.WarnFormat("[Poe2MarketAndMerchantEngine] Tier 3 Trade2 429 backoff for {0:F0}s; using local weighted-sum fallback.", retrySec);
                    SetCachedTier3Price(fp, new Tier3PriceCheckResult
                    {
                        Success = false,
                        FromProxy = true,
                        CheckedAtUtc = DateTime.UtcNow,
                        Reason = "Tier3 429 backoff (fallback)"
                    });
                    return false;
                }

                if (!resp.IsSuccessStatusCode)
                {
                    SetCachedTier3Price(fp, new Tier3PriceCheckResult
                    {
                        Success = false,
                        FromProxy = true,
                        CheckedAtUtc = DateTime.UtcNow,
                        Reason = $"Tier3 HTTP {(int)resp.StatusCode} (fallback)"
                    });
                    return false;
                }

                ProxyOfflineCooldownSw.Reset();
                _consecutive429Backoffs = 0;

                var json = JObject.Parse(respBody);
                bool ok = json["Success"]?.Value<bool>() ?? json["success"]?.Value<bool>() ?? false;
                if (!ok)
                {
                    SetCachedTier3Price(fp, new Tier3PriceCheckResult
                    {
                        Success = false,
                        FromProxy = true,
                        CheckedAtUtc = DateTime.UtcNow,
                        Reason = "Tier3 ok=false (fallback)"
                    });
                    return false;
                }

                double firstEx = json["FirstFloorEx"]?.Value<double>() ?? json["firstFloorEx"]?.Value<double>() ?? 0.0;
                double secondEx = json["SecondFloorEx"]?.Value<double>() ?? json["secondFloorEx"]?.Value<double>() ?? 0.0;
                double thirdEx = json["ThirdFloorEx"]?.Value<double>() ?? json["thirdFloorEx"]?.Value<double>() ?? 0.0;
                double medianEx = json["MedianEx"]?.Value<double>() ?? json["medianEx"]?.Value<double>() ?? 0.0;
                int count = json["ListingCount"]?.Value<int>() ?? json["listingCount"]?.Value<int>() ?? 0;

                var cached = new Tier3PriceCheckResult
                {
                    Success = true,
                    FromProxy = true,
                    FirstFloorEx = firstEx,
                    SecondFloorEx = secondEx,
                    ThirdFloorEx = thirdEx,
                    MedianEx = medianEx,
                    ListingCount = count,
                    CheckedAtUtc = DateTime.UtcNow,
                    Reason = $"Tier3 Trade2 ({count} listings: 2nd={secondEx:F1} Ex, 3rd={thirdEx:F1} Ex)"
                };
                SetCachedTier3Price(fp, cached);

                if (item.Rarity == Rarity.Rare && item.IsIdentified && count > 0)
                {
                    double floorEx = SelectConservativeFloorPriceEx(firstEx, secondEx, thirdEx);
                    if (floorEx > 0.0)
                    {
                        double score = Poe2LootTriageEngine.ComputeWitchWeightedScore(item);
                        var (scoreBucket, baseHeuristicEx) = GetRareScoreBucketAndBaseEx(score);
                        BotLearnerService.RecordRareValuationSample(item.Class ?? "Unknown", scoreBucket, floorEx, baseHeuristicEx);
                    }
                }

                Log.InfoFormat("[Poe2MarketAndMerchantEngine] {0} for '{1}' (Affixes={2})",
                    cached.Reason, item.FullName ?? item.Name, trimmed.Count);
                return true;
            }
            catch (HttpRequestException)
            {
                // MarketApp (:17890) is closed -> open 60s circuit-breaker and use local weighted-sum fallback
                ProxyOfflineCooldownSw.Restart();
                return false;
            }
            catch (TaskCanceledException)
            {
                ProxyOfflineCooldownSw.Restart();
                return false;
            }
            catch (Exception ex)
            {
                Log.DebugFormat("[Poe2MarketAndMerchantEngine] Tier 3 price check error: {0}", ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Applies the Ange/Stash Decay-Ladder (10 Div -> 6 Div -> 3 Div -> 1 Div -> Exalt tiers)
        /// and Outlier Jackpot Hold (>= 1.5 Div floored at >= 1 Divine so multi-Divine items are never underpriced).
        /// </summary>
        public static (bool ShouldList, LokiPoe.InGameState.PriceCurrencyEnum Currency, int Quantity, int DecayStage, bool IsJackpotHold, string Notes)
            ApplyDecayLadderAndJackpotHold(
                double initialTargetEx,
                double exaltsPerDivine,
                double chaosToExalt,
                double minutesUnsold,
                bool isFlipItem,
                double flipBoughtPriceEx,
                double flipMinProfitEx,
                bool enableDecayLadder,
                int repriceIntervalMinutes)
        {
            return ApplyDecayLadderAndJackpotHold(
                initialTargetEx,
                exaltsPerDivine,
                chaosToExalt,
                minutesUnsold,
                isFlipItem,
                flipBoughtPriceEx,
                flipMinProfitEx,
                enableDecayLadder,
                repriceIntervalMinutes,
                listMidTierInChaos: false,
                listInChaosThreshold: 2);
        }

        public static (bool ShouldList, LokiPoe.InGameState.PriceCurrencyEnum Currency, int Quantity, int DecayStage, bool IsJackpotHold, string Notes)
            ApplyDecayLadderAndJackpotHold(
                double initialTargetEx,
                double exaltsPerDivine,
                double chaosToExalt,
                double minutesUnsold,
                bool isFlipItem,
                double flipBoughtPriceEx,
                double flipMinProfitEx,
                bool enableDecayLadder,
                int repriceIntervalMinutes,
                bool listMidTierInChaos,
                int listInChaosThreshold)
        {
            double divRate = exaltsPerDivine > 0 ? exaltsPerDivine : 375.0;
            bool isJackpotHold = initialTargetEx >= (OutlierJackpotThresholdDivines * divRate);
            double jackpotFloorEx = OutlierJackpotFloorDivines * divRate;

            int interval = Math.Max(5, repriceIntervalMinutes);
            int stage = 0;
            double factor = 1.0;

            if (enableDecayLadder && minutesUnsold >= interval)
            {
                if (minutesUnsold >= interval * 8.0) { stage = 4; factor = 0.05; }
                else if (minutesUnsold >= interval * 4.0) { stage = 3; factor = 0.10; }
                else if (minutesUnsold >= interval * 2.0) { stage = 2; factor = 0.30; }
                else { stage = 1; factor = 0.60; }
            }

            double targetEx = initialTargetEx * factor;

            if (isFlipItem && flipBoughtPriceEx > 0)
            {
                double flipFloor = stage >= 4 ? flipBoughtPriceEx : (flipBoughtPriceEx + Math.Max(0.0, flipMinProfitEx));
                targetEx = Math.Max(flipFloor, targetEx);
            }

            if (isJackpotHold)
            {
                // Multi-Divine Outlier Jackpot Hold: never decay below 1 Divine into Exalt/vendor tiers
                targetEx = Math.Max(jackpotFloorEx, targetEx);
            }

            string notes = stage > 0 ? $" [Decay S{stage}: {targetEx:F1} Ex]" : string.Empty;
            if (isJackpotHold)
                notes += " [JACKPOT HOLD >=1 Div]";

            if (targetEx >= divRate)
            {
                int divQty = Math.Max(1, (int)Math.Round(targetEx / divRate));
                return (true, LokiPoe.InGameState.PriceCurrencyEnum.DivineOrb, divQty, stage, isJackpotHold, notes);
            }

            int chaosThreshold = Math.Max(1, listInChaosThreshold);
            if (listMidTierInChaos && chaosToExalt > 1.0 && (targetEx / chaosToExalt) >= chaosThreshold)
            {
                int midChaosQty = Math.Max(1, (int)Math.Round(targetEx / chaosToExalt));
                return (true, LokiPoe.InGameState.PriceCurrencyEnum.ChaosOrb, midChaosQty, stage, isJackpotHold, notes);
            }

            if (targetEx >= 1.0)
            {
                int exQty = Math.Max(1, (int)Math.Round(targetEx));
                return (true, LokiPoe.InGameState.PriceCurrencyEnum.ExaltedOrb, exQty, stage, isJackpotHold, notes);
            }

            if (chaosToExalt > 0.0)
            {
                int subExChaosQty = (int)Math.Round(targetEx / chaosToExalt);
                if (subExChaosQty >= Math.Max(2, chaosThreshold))
                    return (true, LokiPoe.InGameState.PriceCurrencyEnum.ChaosOrb, subExChaosQty, stage, isJackpotHold, notes);
            }

            return (false, LokiPoe.InGameState.PriceCurrencyEnum.ExaltedOrb, 0, stage, isJackpotHold, notes);
        }

        /// <summary>
        /// Computes effective minutes unsold for Decay-Ladder evaluation.
        /// Brand-new pending listings (e.g. crafted ProfitStops or newly purchased flips still in backpack)
        /// MUST always evaluate at 0.0 minutes unsold so they never inherit stale timestamps from prior items.
        /// </summary>
        public static double ComputeEffectiveMinutesUnsoldForListing(
            bool isNewPendingListing,
            bool enableDecayLadder,
            DateTime? firstListedUtc,
            DateTime nowUtc)
        {
            if (isNewPendingListing || !enableDecayLadder || !firstListedUtc.HasValue)
                return 0.0;
            return Math.Max(0.0, (nowUtc - firstListedUtc.Value).TotalMinutes);
        }

        /// <summary>
        /// Computes the Hybrid Instant-Buyout Price Quote for an item to be sold in Ange's MerchantUI:
        /// - Tier 3 Proxy (/api/trade2 2nd/3rd floor) when available, with local weighted-sum / catalog fallback.
        /// - Decay-Ladder repricing (10 Div -> 6 Div -> 3 Div -> 1 Div -> Exalt tiers).
        /// - Outlier Jackpot Hold (>= 1.5 Div floored at >= 1 Divine).
        /// </summary>
        public static MerchantPriceQuote ComputeMerchantPrice(Item item, DPB2CoreSettings settings)
            => ComputeMerchantPrice(item, settings, forceFreshListing: false);

        public static MerchantPriceQuote ComputeMerchantPrice(Item item, DPB2CoreSettings settings, bool forceFreshListing)
        {
            var quote = new MerchantPriceQuote();
            if (item == null || !item.IsValid)
                return quote;

            try
            {
                double exaltsPerDivine = Poe2AutoCraftingEngine.GetCurrencyExaltRate("Divine Orb", 375.0);
                double chaosToExalt = Poe2AutoCraftingEngine.GetCurrencyExaltRate("Chaos Orb", 16.5);

                double localEstimateEx = 0.0;
                string reasonPrefix = string.Empty;
                string learnerCategory = "Rare_Gear";
                int selectedUndercutPct = Math.Clamp(BotLearnerService.SelectUndercutPercent(learnerCategory), 5, 25);
                bool isFlipItem = TryGetFlipRelistEntry(item, out var flipEntry) && flipEntry.TargetRelistPriceEx > 0;
                double flipBoughtEx = flipEntry?.BoughtPriceEx ?? 0.0;
                double flipMinProfitEx = flipEntry?.MinProfitEx ?? 0.0;

                if (isFlipItem)
                {
                    bool isCraftProfitStop = flipEntry.OrderId != null && flipEntry.OrderId.StartsWith("CRAFT-", StringComparison.OrdinalIgnoreCase);
                    learnerCategory = isCraftProfitStop ? "ProfitStop" : "FlipRelist";
                    selectedUndercutPct = Math.Clamp(BotLearnerService.SelectUndercutPercent(learnerCategory), 5, 25);
                    localEstimateEx = flipEntry.TargetRelistPriceEx;
                    reasonPrefix = $"FlipOrder '{flipEntry.ItemName}' (Bought={flipBoughtEx:F1} Ex, Target={localEstimateEx:F1} Ex)";
                }
                else if (item.Rarity == Rarity.Unique)
                {
                    learnerCategory = "Unique";
                    var entry = Poe2LootTriageEngine.ResolveUniqueByRenderArt(item);
                    double rawEx = entry?.CurrentPriceEx ?? 0.0;
                    if (rawEx < settings.MinUniqueExaltValue)
                        return quote;

                    selectedUndercutPct = Math.Clamp(BotLearnerService.SelectUndercutPercent(learnerCategory), 5, 25);
                    double undercutFactor = 1.0 - (selectedUndercutPct / 100.0);
                    localEstimateEx = Math.Max(1.0, rawEx * undercutFactor);
                    reasonPrefix = $"Unique '{entry?.Name ?? item.FullName}' (Catalog={rawEx:F1} Ex, Undercut={selectedUndercutPct}%)";
                }
                else
                {
                    double nonGearEx = EstimateNonGearExaltValue(item, out string nonGearReason);
                    if (nonGearEx > 0.0)
                    {
                        learnerCategory = "NonGear";
                        localEstimateEx = nonGearEx;
                        reasonPrefix = nonGearReason;
                    }
                    else if (item.Rarity == Rarity.Rare && item.IsIdentified)
                    {
                        int playerLvl = 1;
                        try { if (LokiPoe.IsInGame && LokiPoe.Me != null) playerLvl = LokiPoe.Me.Level; } catch { }
                        double dynamicFloorEx = GetDynamicMerchantMinExFloor(playerLvl);

                        // Evaluate BOTH cross-build meta value AND Witch weighted score; take whichever is higher!
                        double metaEx = Poe2AutoCraftingEngine.EvaluateProfitStopMetaValueEx(item, settings, out string metaReason);
                        double score = Poe2LootTriageEngine.IsWitchEquipCandidate(item)
                            ? Poe2LootTriageEngine.ComputeWitchWeightedScore(item)
                            : 0.0;
                        double witchEstEx = 0.0;
                        string scoreBucket = "Meta";
                        if (score >= settings.MinKeepRareScore)
                        {
                            var (bucket, baseHeuristicEx) = GetRareScoreBucketAndBaseEx(score);
                            scoreBucket = bucket;
                            double calMult = Math.Clamp(BotLearnerService.GetRareCalibrationMultiplier(item.Class ?? "Unknown", bucket), 0.1, 1.8);
                            witchEstEx = baseHeuristicEx * calMult;
                        }

                        double bestRawEx = Math.Max(metaEx, witchEstEx);
                        double rareMerchantFloorEx = Math.Max(dynamicFloorEx, 5.0);
                        if (bestRawEx < rareMerchantFloorEx)
                            return quote;

                        learnerCategory = metaEx >= witchEstEx ? "CrossBuildMeta" : "Rare_Gear";
                        selectedUndercutPct = Math.Clamp(BotLearnerService.SelectUndercutPercent(learnerCategory), 5, 25);
                        double undercutFactor = 1.0 - (selectedUndercutPct / 100.0);
                        localEstimateEx = Math.Max(dynamicFloorEx, Math.Round(bestRawEx * undercutFactor, 1));
                        reasonPrefix = metaEx >= witchEstEx
                            ? $"Cross-Build Meta '{item.FullName ?? item.Name}' [{metaReason}] (~{metaEx:F1} Ex, Undercut={selectedUndercutPct}%)"
                            : $"High-Score Rare '{item.FullName ?? item.Name}' (Score={score:F1}, Bucket={scoreBucket}, Undercut={selectedUndercutPct}%)";
                    }
                    else
                    {
                        return quote;
                    }
                }

                double targetEx = localEstimateEx;
                string fp = GetTier3ItemFingerprint(item);
                bool isPurchasedFlip = isFlipItem && flipBoughtEx > 0.0;
                if (!isPurchasedFlip && TryGetCachedTier3Price(fp, out var tier3) && tier3.Success && tier3.ListingCount > 0)
                {
                    double floorEx = SelectConservativeFloorPriceEx(tier3.FirstFloorEx, tier3.SecondFloorEx, tier3.ThirdFloorEx);
                    // Cluster / Median sanity guard: ignore lone low outliers (<50% of median cluster across >=3 securable listings)
                    if (tier3.ListingCount >= 3 && tier3.MedianEx > 0 && floorEx < tier3.MedianEx * 0.50)
                    {
                        floorEx = Math.Round(tier3.MedianEx * 0.85, 2);
                        reasonPrefix += $" [Cluster Guard: lifted to {floorEx:F1} Ex vs Median={tier3.MedianEx:F1} Ex]";
                    }

                    if (floorEx > 0)
                    {
                        // Low-sample caution: with <3 securable listings, do not undercut below local heuristic floor
                        if (tier3.ListingCount < 3)
                        {
                            targetEx = Math.Max(localEstimateEx, Math.Max(1.0, Math.Round(floorEx * 0.90, 0)));
                            quote.UsedTier3Proxy = true;
                            quote.Tier3SecondFloorEx = tier3.SecondFloorEx;
                            quote.Tier3ThirdFloorEx = tier3.ThirdFloorEx;
                            reasonPrefix += $" [Tier3 LowSample n={tier3.ListingCount}: floor={floorEx:F1} Ex]";
                        }
                        else
                        {
                            // Target closest whole orb to 10% below the conservative securable floor
                            double tier3Target = Math.Max(1.0, Math.Round(floorEx * 0.90, 0));

                            // Outlier Jackpot protection: if local catalog/score says >= 1.5 Div and Tier 3 returned < 50% of local, hold higher
                            if (localEstimateEx >= OutlierJackpotThresholdDivines * exaltsPerDivine && tier3Target < localEstimateEx * 0.5)
                            {
                                targetEx = localEstimateEx;
                                reasonPrefix += $" [Tier3 Outlier Guard: Proxy={tier3Target:F1} Ex < Local={localEstimateEx:F1} Ex]";
                            }
                            else
                            {
                                targetEx = tier3Target;
                                quote.UsedTier3Proxy = true;
                                quote.Tier3SecondFloorEx = tier3.SecondFloorEx;
                                quote.Tier3ThirdFloorEx = tier3.ThirdFloorEx;
                                reasonPrefix += $" [Tier3 10% off floor={floorEx:F1} Ex (n={tier3.ListingCount}, med={tier3.MedianEx:F1})]";
                            }
                        }
                    }
                }

                EnsureListedMerchantItemsLoaded();
                string canonicalKey = GetCanonicalMerchantItemKey(item);
                bool isNewPendingListing = forceFreshListing ||
                    (isFlipItem && string.Equals(flipEntry?.Status, "PendingRelist", StringComparison.OrdinalIgnoreCase));
                DateTime? firstListedUtcOpt = null;
                if (!isNewPendingListing && !string.IsNullOrWhiteSpace(canonicalKey) &&
                    ListedItemTimestampsUtc.TryGetValue(canonicalKey, out DateTime firstListedUtc))
                {
                    firstListedUtcOpt = firstListedUtc;
                }
                else if (!isNewPendingListing && settings.EnableShopRepricingLadder && !string.IsNullOrWhiteSpace(canonicalKey))
                {
                    var nowUtc = DateTime.UtcNow;
                    ListedItemTimestampsUtc[canonicalKey] = nowUtc;
                    firstListedUtcOpt = nowUtc;
                    SaveListedMerchantItemsSnapshot();
                }

                double minutesUnsold = ComputeEffectiveMinutesUnsoldForListing(
                    isNewPendingListing,
                    settings.EnableShopRepricingLadder,
                    firstListedUtcOpt,
                    DateTime.UtcNow);

                var ladder = ApplyDecayLadderAndJackpotHold(
                    targetEx,
                    exaltsPerDivine,
                    chaosToExalt,
                    minutesUnsold,
                    isFlipItem,
                    flipBoughtEx,
                    flipMinProfitEx,
                    settings.EnableShopRepricingLadder,
                    settings.RepriceIntervalMinutes,
                    ListMidTierInChaosOverride,
                    settings.ListInChaosThreshold);

                quote.ShouldListInMerchant = ladder.ShouldList;
                quote.Currency = ladder.Currency;
                quote.Quantity = ladder.Quantity;
                quote.DecayStage = ladder.DecayStage;
                quote.IsJackpotHold = ladder.IsJackpotHold;
                quote.Category = learnerCategory;
                quote.UndercutPercent = selectedUndercutPct;
                quote.ListedPriceEx = GetQuoteExaltValue(quote.Currency, quote.Quantity, exaltsPerDivine, chaosToExalt);
                quote.Reason = ladder.ShouldList
                    ? $"{reasonPrefix}{ladder.Notes} -> {quote.Quantity} {quote.Currency}"
                    : $"{reasonPrefix}{ladder.Notes} -> Below listing floor; vendor/disenchant floor.";
                return quote;
            }
            catch (Exception ex)
            {
                Log.DebugFormat("[Poe2MarketAndMerchantEngine] ComputeMerchantPrice error: {0}", ex.Message);
            }

            return quote;
        }

        public static double GetDynamicMerchantMinExFloor(int playerLevel)
        {
            return (playerLevel > 0 && playerLevel < 80) ? 3.0 : 10.0;
        }

        private static readonly HashSet<string> _overflowPublicTabKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static bool IsOverflowPublicTabItem(Item item)
        {
            if (item == null || !item.IsValid)
                return false;
            return _overflowPublicTabKeys.Contains(GetStableMerchantMoveKey(item));
        }

        public static DreamPoeBot.Loki.Game.NativeWrappers.StashTabInfo ResolveBestPublicPriceTab(IEnumerable<DreamPoeBot.Loki.Game.NativeWrappers.StashTabInfo> tabs, double listedPriceEx)
        {
            if (tabs == null || listedPriceEx <= 0)
                return null;
            var candidates = new List<(DreamPoeBot.Loki.Game.NativeWrappers.StashTabInfo Tab, double PriceEx)>();
            foreach (var t in Poe2AutoCraftingEngine.GetTopLevelStashTabs(tabs))
            {
                if (t == null || string.IsNullOrWhiteSpace(t.DisplayName))
                    continue;
                string name = t.DisplayName.Trim();
                if (!name.StartsWith("~price ", StringComparison.OrdinalIgnoreCase) &&
                    !name.StartsWith("~b/o ", StringComparison.OrdinalIgnoreCase))
                    continue;
                var m = System.Text.RegularExpressions.Regex.Match(name, @"~(?:price|b/o)\s+(\d+(?:\.\d+)?)\s*(ex|exalted|chaos|div|divine)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (!m.Success) continue;
                if (!double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double amt))
                    continue;
                string unit = m.Groups[2].Value.ToLowerInvariant();
                double exVal = unit.StartsWith("div") ? amt * Poe2AutoCraftingEngine.GetCurrencyExaltRate("Divine Orb", 380.0)
                    : (unit.StartsWith("chaos") ? amt * Poe2AutoCraftingEngine.GetCurrencyExaltRate("Chaos Orb", 33.5) : amt);
                candidates.Add((t, exVal));
            }
            if (candidates.Count == 0)
                return null;
            // Pick highest tab price <= listedPriceEx, or lowest tab if all are higher
            var underOrEqual = candidates.Where(c => c.PriceEx <= listedPriceEx * 1.15).OrderByDescending(c => c.PriceEx).FirstOrDefault();
            return underOrEqual.Tab ?? candidates.OrderBy(c => Math.Abs(c.PriceEx - listedPriceEx)).First().Tab;
        }

        public static bool MarkSurplusTabletForAnge(int localId)
        {
            if (localId <= 0)
                return false;
            lock (SurplusTabletLock)
            {
                return TaggedSurplusTabletLocalIds.Add(localId);
            }
        }

        public static bool IsSurplusTabletForAnge(Item item)
        {
            if (item == null || !item.IsValid)
                return false;

            lock (SurplusTabletLock)
            {
                if (TaggedSurplusTabletLocalIds.Count == 0)
                    return false;
            }

            if (!TabletManager.IsTablet(item))
                return false;

            int localId;
            try
            {
                localId = item.LocalId;
            }
            catch
            {
                return false;
            }

            if (localId <= 0)
                return false;

            lock (SurplusTabletLock)
            {
                return TaggedSurplusTabletLocalIds.Contains(localId);
            }
        }

        public static void ClearSurplusTabletsForAnge()
        {
            lock (SurplusTabletLock)
            {
                TaggedSurplusTabletLocalIds.Clear();
            }
        }

        public static bool ShouldMarkEarningsCheckedAfterClaim(
            double collectedEx,
            int zeroDeltaAttemptCount,
            int maxZeroDeltaAttempts = 1)
        {
            if (collectedEx > 0.0)
                return false;

            return zeroDeltaAttemptCount >= Math.Max(1, maxZeroDeltaAttempts);
        }

        public static double ComputeEarningsCollectionDeltaEx(
            IReadOnlyDictionary<string, int> beforeByName,
            IReadOnlyDictionary<string, int> afterByName,
            Func<string, double> rateLookup = null)
        {
            if (beforeByName == null || beforeByName.Count == 0)
                return 0.0;

            double totalEx = 0.0;
            foreach (var kvp in beforeByName)
            {
                if (string.IsNullOrWhiteSpace(kvp.Key) || kvp.Value <= 0)
                    continue;

                int afterQty = 0;
                if (afterByName != null && afterByName.TryGetValue(kvp.Key, out int aq) && aq > 0)
                    afterQty = aq;

                int deltaQty = kvp.Value - afterQty;
                if (deltaQty <= 0)
                    continue;

                double unitRateEx = rateLookup != null
                    ? rateLookup(kvp.Key)
                    : Poe2AutoCraftingEngine.GetCurrencyExaltRate(kvp.Key, 0.0);

                if (double.IsFinite(unitRateEx) && unitRateEx > 0.0)
                    totalEx += deltaQty * unitRateEx;
            }

            return Math.Round(totalEx, 4);
        }

        public static MerchantListingCandidate SelectDeadStockItemForEviction(
            IEnumerable<MerchantListingCandidate> activeListings,
            double incomingItemPriceEx,
            bool requireSpaceForIncoming)
        {
            if (activeListings == null)
                return null;

            return activeListings
                .Where(c =>
                {
                    if (c == null || c.IsJackpotHold || c.ListedPriceEx >= 30.0)
                        return false;

                    if (requireSpaceForIncoming)
                    {
                        return c.DecayStage >= 2 &&
                               incomingItemPriceEx > 0.0 &&
                               c.ListedPriceEx < incomingItemPriceEx * 0.5;
                    }

                    return (c.DecayStage >= 4 && c.ListedPriceEx <= 5.0) ||
                           c.MinutesUnsold >= 1440.0;
                })
                .OrderByDescending(c => c.DecayStage)
                .ThenByDescending(c => c.MinutesUnsold)
                .ThenBy(c => c.ListedPriceEx)
                .FirstOrDefault();
        }

        /// <summary>
        /// Returns true if an item in the player's Main Inventory is a valuable trade item that should be listed in Ange's MerchantUI.
        /// Never lists an item that is an immediate constrained upgrade for our own character.
        /// </summary>
        public static bool IsMerchantSellableItem(Item item, DPB2CoreSettings settings)
        {
            if (item == null || !item.IsValid)
                return false;

            if (TryGetFlipRelistEntry(item, out var flipEntry) && string.Equals(flipEntry.Status, "PendingRelist", StringComparison.OrdinalIgnoreCase))
                return true;

            bool isTaggedSurplusTablet = IsSurplusTabletForAnge(item);

            // Never treat active map-running supplies (Waystones T1-T15, untagged Precursor Tablets) in backpack as Ange shop stock.
            if (WaystoneManager.IsWaystone(item) && WaystoneManager.GetWaystoneTier(item) < 16)
                return false;
            if (TabletManager.IsTablet(item) && !isTaggedSurplusTablet)
                return false;

            // Never sell an immediate constrained upgrade for our own character!
            if (item.IsIdentified && Poe2LootTriageEngine.IsWitchEquipCandidate(item) && item.FitsEquipRequirements)
            {
                try
                {
                    var ctrl = AutoIdentifyAndEquipTask.GetTargetEquipmentControl(item, out string slotName);
                    var eq = ctrl?.Inventory?.Items?.FirstOrDefault();
                    var upg = Poe2LootTriageEngine.EvaluateUpgradeWithConstraints(item, eq, slotName);
                    if (upg.IsValidUpgrade && upg.PassedAttributeFloor && upg.PassedSpiritConstraint && upg.PassedResistanceCapFloor)
                        return false;
                }
                catch { }
            }

            if (isTaggedSurplusTablet)
            {
                if (EstimateNonGearExaltValue(item, out _) < 5.0)
                    return false;
                return ComputeMerchantPrice(item, settings).ShouldListInMerchant;
            }

            // Protect uncrafted Normal/Magic crafting bases (including Jewels, Wands, Staves) from being dumped
            // onto Ange before crafting into Rares.
            if ((item.Rarity == Rarity.Normal || item.Rarity == Rarity.Magic) &&
                !WaystoneManager.IsWaystone(item) &&
                !string.Equals(item.Class, "Inscribed Ultimatum", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var disp = Poe2LootTriageEngine.ClassifyBackpackItem(item, settings);
            if (disp != ItemTriageDisposition.KeepValuableGearOrUnique && EstimateNonGearExaltValue(item, out _) <= 0.0)
                return false;

            return ComputeMerchantPrice(item, settings).ShouldListInMerchant;
        }

        /// <summary>
        /// Interacts with Ange in Hideout/Kingsmarch to:
        /// 1. Collect completed sales currency from MerchantUI.Earnings (FastMoveAllEarnings), and
        /// 2. Move sellable items into MerchantUI.MerchantInventoryControl and price them via DisplayNoteUi.
        /// </summary>
        private static uint _angeUnavailableAreaHash;
        private static uint _angeAttemptAreaHash;
        private static int _angeOpenShopAttempts;
        private static bool _earningsCheckedThisVisit;
        private static int _earningsZeroDeltaAttemptsThisVisit;
        private static readonly Stopwatch _periodicAngeMaintenanceSw = new Stopwatch();
        private static readonly Dictionary<string, int> _merchantMoveAttempts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _failedMerchantMoveKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public const int MaxAngeTabsToScan = 7;
        public const double SafePilotMaxAutoSpendDivines = 5.0;
        public const long SafePilotMinGoldFloor = 30_000;
        public static readonly TimeSpan WorkingOrbRestockCooldown = TimeSpan.FromMinutes(15);

        private static readonly HashSet<string> EligibleWorkingRestockOrbs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Exalted Orb",
            "Orb of Alchemy",
            "Regal Orb",
            "Orb of Augmentation",
            "Orb of Transmutation"
        };

        private static readonly object RestockLock = new object();
        private static readonly Dictionary<string, DateTime> RestockCooldownUntilUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> DepletedWorkingOrbsPendingRestock = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static double _autoRestockSpentDivines;

        private static readonly HashSet<int> _fullAngeTabsThisVisit = new HashSet<int>();
        private static readonly HashSet<int> _repriceCheckedAngeTabsThisVisit = new HashSet<int>();
        private static readonly HashSet<int> _failedAngeTabsThisVisit = new HashSet<int>();
        private static readonly Dictionary<int, int> _failedAngeTabSwitchesThisVisit = new Dictionary<int, int>();
        private static readonly Dictionary<int, int> _openPricingUiAttemptsThisVisit = new Dictionary<int, int>();
        private static readonly HashSet<int> _deferredPricingLocalIdsThisVisit = new HashSet<int>();
        private static readonly HashSet<string> _seenMerchantKeysThisVisit = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static int _activeAngePlacementTabOverride = -1;
        public const int MaxAngeTabSwitchAttempts = 2;
        public const int MaxOpenPricingUiAttempts = 2;

        public static void ResetAngeVisitTabState()
        {
            _fullAngeTabsThisVisit.Clear();
            _repriceCheckedAngeTabsThisVisit.Clear();
            _failedAngeTabsThisVisit.Clear();
            _failedAngeTabSwitchesThisVisit.Clear();
            _openPricingUiAttemptsThisVisit.Clear();
            _deferredPricingLocalIdsThisVisit.Clear();
            _seenMerchantKeysThisVisit.Clear();
            _activeAngePlacementTabOverride = -1;
        }

        /// <summary>
        /// Pure guard: only reconcile removed/sold ActiveMerchantListingMeta entries when every
        /// expected Ange tab in the scan order was actually visited with zero tab-switch failures.
        /// Prevents falsely wiping listings on tabs that failed to switch.
        /// </summary>
        public static bool CanReconcileMerchantListings(int expectedTabCount, int visitedTabCount, int failedTabCount)
            => expectedTabCount > 0 && failedTabCount == 0 && visitedTabCount >= expectedTabCount;

        /// <summary>
        /// Pure helper selecting the next Ange tab from scanOrder that is neither already handled nor failed.
        /// </summary>
        public static bool TryPickNextAngeTab(
            IReadOnlyList<int> scanOrder,
            ISet<int> handledTabs,
            ISet<int> failedTabs,
            out int nextTab)
        {
            nextTab = -1;
            if (scanOrder == null || scanOrder.Count == 0)
                return false;

            for (int i = 0; i < scanOrder.Count; i++)
            {
                int idx = scanOrder[i];
                if (handledTabs != null && handledTabs.Contains(idx))
                    continue;
                if (failedTabs != null && failedTabs.Contains(idx))
                    continue;
                nextTab = idx;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Pure helper deciding whether OpenDisplayNote attempts are exhausted for the current visit.
        /// </summary>
        public static bool ShouldMarkPricingAttemptExhausted(int attempts, int maxAttempts = MaxOpenPricingUiAttempts)
            => attempts >= Math.Max(1, maxAttempts);

        public static void RequestAngeHeartbeatSweep()
        {
            _earningsCheckedThisVisit = false;
            _earningsZeroDeltaAttemptsThisVisit = 0;
            ResetAngeVisitTabState();
        }

        /// <summary>
        /// Returns an ordered, deduplicated list of Ange Merchant tab indices to try (preferred first, then Tab 1..maxTabs).
        /// </summary>
        public static List<int> GetAngeTabScanOrder(int tabCount, int preferredTabIndex, int maxTabs = MaxAngeTabsToScan)
        {
            var result = new List<int>();
            int limit = Math.Min(Math.Max(0, tabCount), Math.Max(1, maxTabs));
            if (limit == 0)
                return result;

            if (preferredTabIndex >= 0 && preferredTabIndex < limit)
                result.Add(preferredTabIndex);

            for (int i = 0; i < limit; i++)
            {
                if (!result.Contains(i))
                    result.Add(i);
            }

            return result;
        }

        public static bool IsWorkingOrbEligibleForRestock(string orbName)
            => !string.IsNullOrWhiteSpace(orbName) && EligibleWorkingRestockOrbs.Contains(orbName);

        public static bool CanSpendWithinSafePilotCap(double spentDivinesSoFar, double orderCostDivines, long playerGold, long minGoldFloor)
        {
            long effectiveGoldFloor = Math.Max(SafePilotMinGoldFloor, minGoldFloor);
            if (playerGold < effectiveGoldFloor)
                return false;
            if (orderCostDivines <= 0.0)
                return false;
            return (spentDivinesSoFar + orderCostDivines) <= SafePilotMaxAutoSpendDivines + 1e-6;
        }

        public static void NotifyWorkingOrbDepleted(string orbName)
        {
            if (!IsWorkingOrbEligibleForRestock(orbName))
                return;
            lock (RestockLock)
            {
                DepletedWorkingOrbsPendingRestock.Add(orbName);
            }
        }

        public static void ResetRestockStateForTests()
        {
            lock (RestockLock)
            {
                RestockCooldownUntilUtc.Clear();
                DepletedWorkingOrbsPendingRestock.Clear();
                _autoRestockSpentDivines = 0.0;
            }
        }

        public static bool TryBuildWorkingOrbRestockOrder(
            string orbName,
            DPB2CoreSettings settings,
            double exaltsPerDivine,
            long playerGold,
            DateTime nowUtc,
            out CurrencyArbitrageOrder order,
            out double costDivines,
            out string skipReason)
        {
            order = null;
            costDivines = 0.0;
            skipReason = string.Empty;

            if (!IsWorkingOrbEligibleForRestock(orbName))
            {
                skipReason = $"'{orbName}' is not an eligible Normal/Greater working orb.";
                return false;
            }

            lock (RestockLock)
            {
                if (RestockCooldownUntilUtc.TryGetValue(orbName, out DateTime untilUtc) && nowUtc < untilUtc)
                {
                    skipReason = $"'{orbName}' restock on cooldown until {untilUtc:HH:mm:ss} UTC.";
                    return false;
                }

                double divRate = exaltsPerDivine > 0 ? exaltsPerDivine : 375.0;
                int wantQty = 20;
                string haveCurr = string.Equals(orbName, "Exalted Orb", StringComparison.OrdinalIgnoreCase)
                    ? "Chaos Orb"
                    : "Exalted Orb";
                double orbEx = Math.Max(0.05, Poe2AutoCraftingEngine.GetCurrencyExaltRate(orbName, 1.0));
                double haveEx = Math.Max(1.0, Poe2AutoCraftingEngine.GetCurrencyExaltRate(haveCurr, string.Equals(haveCurr, "Chaos Orb", StringComparison.OrdinalIgnoreCase) ? 16.5 : 1.0));
                int haveQty = Math.Max(1, (int)Math.Ceiling((wantQty * orbEx) / haveEx));
                double estCostEx = haveQty * haveEx;
                costDivines = estCostEx / divRate;

                long goldFloor = Math.Max(SafePilotMinGoldFloor, settings?.MinGoldReserveFloor ?? SafePilotMinGoldFloor);
                if (!CanSpendWithinSafePilotCap(_autoRestockSpentDivines, costDivines, playerGold, goldFloor))
                {
                    skipReason = $"Safe Pilot Cap guard blocked restock for '{orbName}' (spent={_autoRestockSpentDivines:F2}/{SafePilotMaxAutoSpendDivines:F2} Div, cost={costDivines:F3} Div, gold={playerGold}/{goldFloor}).";
                    return false;
                }

                order = new CurrencyArbitrageOrder
                {
                    OrderId = $"RESTOCK-{Guid.NewGuid():N}",
                    WantCurrency = orbName,
                    WantQuantity = wantQty,
                    HaveCurrency = haveCurr,
                    HaveQuantity = haveQty,
                    Status = "Pending"
                };
                return true;
            }
        }

        public static bool TryQueueNextDepletedWorkingOrbRestock(DPB2CoreSettings settings, out string statusLog)
        {
            statusLog = string.Empty;
            if (settings == null || !LokiPoe.IsInGame || LokiPoe.Me == null)
                return false;

            string orbToRestock = null;
            lock (RestockLock)
            {
                orbToRestock = DepletedWorkingOrbsPendingRestock.FirstOrDefault();
                if (orbToRestock != null)
                    DepletedWorkingOrbsPendingRestock.Remove(orbToRestock);
            }
            if (orbToRestock == null)
                return false;

            long playerGold = 0;
            try { playerGold = (long)LokiPoe.InstanceInfo.PlayerGolds; } catch { }
            double exPerDiv = Poe2AutoCraftingEngine.GetCurrencyExaltRate("Divine Orb", 375.0);
            var nowUtc = DateTime.UtcNow;

            if (!TryBuildWorkingOrbRestockOrder(orbToRestock, settings, exPerDiv, playerGold, nowUtc, out var order, out double costDiv, out string skipReason))
            {
                if (!string.IsNullOrWhiteSpace(skipReason))
                    Log.InfoFormat("[Poe2MarketAndMerchantEngine] Skipping working-orb restock: {0}", skipReason);
                statusLog = skipReason;
                return false;
            }

            if (MarketBridgeService.TryQueueArbitrageOrder(order, out string qReason))
            {
                lock (RestockLock)
                {
                    RestockCooldownUntilUtc[orbToRestock] = nowUtc.Add(WorkingOrbRestockCooldown);
                    _autoRestockSpentDivines += costDiv;
                }
                statusLog = $"Queued working-orb restock {order.WantQuantity}x {order.WantCurrency} for {order.HaveQuantity}x {order.HaveCurrency} (~{costDiv:F3} Div; total={_autoRestockSpentDivines:F2}/{SafePilotMaxAutoSpendDivines:F2} Div).";
                Log.InfoFormat("[Poe2MarketAndMerchantEngine] {0}", statusLog);
                return true;
            }

            statusLog = $"Failed to queue restock for '{orbToRestock}': {qReason}";
            Log.WarnFormat("[Poe2MarketAndMerchantEngine] {0}", statusLog);
            return false;
        }

        private static string GetStableMerchantMoveKey(Item item)
        {
            if (item == null) return string.Empty;
            var pos = item.LocationTopLeft;
            return $"{pos.X},{pos.Y}:{item.FullName ?? item.Name}";
        }

        private static string GetCanonicalMerchantItemKey(Item item)
        {
            if (item == null || !item.IsValid) return string.Empty;
            string fp = GetTier3ItemFingerprint(item);
            if (!string.IsNullOrWhiteSpace(fp))
            {
                // Disambiguate rare items sharing identical (Class, Name, ItemLevel, RequiredLevel, "")
                // so a freshly crafted jewel like 'Cataclysm Dew' never inherits another jewel's decay history.
                if (item.Rarity == Rarity.Rare &&
                    !string.IsNullOrWhiteSpace(item.FullName) &&
                    !string.Equals(item.FullName, item.Name, StringComparison.OrdinalIgnoreCase))
                {
                    return $"{fp}|N:{item.FullName}";
                }
                return fp;
            }
            return $"{item.FullName}_{item.Name}_{item.RequiredLevel}";
        }

        public static async Task<bool> ProcessAngeMerchantUiAsync(DPB2CoreSettings settings)
        {
            if (!LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead || !LokiPoe.ProcessHookManager.IsEnabled)
                return false;

            uint curHash = LokiPoe.LocalData.AreaHash;
            if (_angeUnavailableAreaHash == curHash)
                return false;

            if (_angeAttemptAreaHash != curHash)
            {
                _angeAttemptAreaHash = curHash;
                _angeOpenShopAttempts = 0;
                _earningsCheckedThisVisit = false;
                _earningsZeroDeltaAttemptsThisVisit = 0;
                _tier3ChecksThisVisit = 0;
                _tier3PriorityChecksThisVisit = 0;
                _merchantMoveAttempts.Clear();
                _evictedOnceForMoveKeys.Clear();
                _overflowPublicTabKeys.Clear();
                ResetAngeVisitTabState();
            }

            // Do not open our own MerchantUI when visiting another player's Hideout to buy an item!
            if (IsInSellerHideoutForInstantBuyout())
                return false;

            // In PartyFollowLeader mode, defer Ange/MerchantUI while in the Leader's Hideout so sellable items
            // wait in inventory/stash until the follower is naturally back in its own Hideout.
            var curAreaForAnge = LokiPoe.CurrentWorldArea;
            bool inForeignHoForAnge = (curAreaForAnge != null && curAreaForAnge.IsHideoutArea && !curAreaForAnge.IsMyHideoutArea) ||
                                      LokiPoe.InGameState.IsLeaveHideoutButtonShowing;
            if (settings != null &&
                settings.BotOperatingMode == BotOperatingMode.PartyFollowLeader &&
                inForeignHoForAnge)
            {
                return false;
            }

            var mainItems = LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.Inventory?.Items
                ?? LokiPoe.InstanceInfo.GetPlayerInventoryBySlot(InventorySlot.Main)?.Items;
            var sellableInBackpack = mainItems?
                .Where(i => i != null &&
                            !_failedMerchantMoveKeys.Contains(GetStableMerchantMoveKey(i)) &&
                            !_evictedDeadStockKeys.Contains(GetCanonicalMerchantItemKey(i)) &&
                            IsMerchantSellableItem(i, settings))
                .OrderByDescending(i => ComputeMerchantPrice(i, settings)?.ListedPriceEx ?? 0.0)
                .ToList() ?? new List<Item>();

            // Periodic Ange visit for earnings collection & decay-ladder repricing (first visit of session OR every RepriceIntervalMinutes)
            int maintenanceMins = Math.Max(15, settings.RepriceIntervalMinutes);
            bool dueForMaintenance = !_earningsCheckedThisVisit &&
                (!_periodicAngeMaintenanceSw.IsRunning || _periodicAngeMaintenanceSw.Elapsed.TotalMinutes >= maintenanceMins);

            // If MerchantUI is not open yet, approach Ange if we have sellable items OR periodic earnings/repricing maintenance is due
            if (!LokiPoe.InGameState.MerchantUI.IsOpened)
            {
                if (sellableInBackpack.Count == 0 && !dueForMaintenance)
                    return false;

                var angeNpc = LokiPoe.ObjectManager.Objects
                    .FirstOrDefault(o => o is Npc npc && npc.IsValid && npc.IsTargetable &&
                                         (npc.Name.Contains("Ange", StringComparison.OrdinalIgnoreCase) ||
                                          (npc.Metadata != null && npc.Metadata.Contains("Ange", StringComparison.OrdinalIgnoreCase))));

                if (angeNpc == null)
                    return false;

                if (angeNpc.Distance > 16f)
                {
                    bool moved = PlayerMoverManager.Current?.MoveTowards(angeNpc.Position) ?? false;
                    if (!moved)
                    {
                        Log.WarnFormat("[Poe2MarketAndMerchantEngine] Cannot path to Ange @ {0} (dist={1:F1}); deferring Ange maintenance for this visit.", angeNpc.Position, angeNpc.Distance);
                        _periodicAngeMaintenanceSw.Restart();
                        return false;
                    }
                    await Coroutine.Sleep(60);
                    return true;
                }

                _periodicAngeMaintenanceSw.Restart();
                _angeOpenShopAttempts++;
                Log.InfoFormat("[Poe2MarketAndMerchantEngine] Interacting with Ange ('{0}', dist={1:F1}, attempt={2}) to manage Instant Buyout Merchant Tab...",
                    angeNpc.Name, angeNpc.Distance, _angeOpenShopAttempts);
                await Coroutines.InteractWith(angeNpc, false);
                await Coroutine.Sleep(500);

                if (LokiPoe.InGameState.MerchantUI.IsOpened)
                {
                    _angeOpenShopAttempts = 0;
                }
                else if (LokiPoe.InGameState.NpcDialogUi.IsOpened)
                {
                    var dialogEntries = LokiPoe.InGameState.NpcDialogUi.DialogEntries;
                    var manageShopEntry = dialogEntries?.FirstOrDefault(d =>
                        d != null && d.IsDialogChoice && d.Text != null &&
                        (d.Text.Contains("Manage Shop", StringComparison.OrdinalIgnoreCase) ||
                         d.Text.Contains("Merchant", StringComparison.OrdinalIgnoreCase) ||
                         d.Text.Contains("Shop", StringComparison.OrdinalIgnoreCase)));

                    if (manageShopEntry != null && !string.IsNullOrWhiteSpace(manageShopEntry.Text))
                    {
                        LokiPoe.InGameState.NpcDialogUi.Converse(manageShopEntry.Text, true);
                        for (int w = 0; w < 8 && !LokiPoe.InGameState.MerchantUI.IsOpened; w++)
                            await Coroutine.Sleep(100);

                        if (LokiPoe.InGameState.MerchantUI.IsOpened)
                        {
                            _angeOpenShopAttempts = 0;
                            return true;
                        }

                        Log.WarnFormat("[Poe2MarketAndMerchantEngine] Ange option '{0}' did not open MerchantUI (attempt {1}); closing dialog.",
                            manageShopEntry.Text, _angeOpenShopAttempts);
                        await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.NpcDialogUi.IsOpened, 250, 1, "Poe2MarketAndMerchantEngine.ShopDidNotOpen");
                        if (_angeOpenShopAttempts >= 2)
                        {
                            _angeUnavailableAreaHash = curHash;
                            Log.Info("[Poe2MarketAndMerchantEngine] Ange MerchantUI unavailable in this area; latching skip for this instance.");
                        }
                        return false;
                    }

                    _angeUnavailableAreaHash = curHash;
                    Log.Info("[Poe2MarketAndMerchantEngine] Ange has no Merchant Shop option in this area; skipping MerchantUI for this instance.");
                    await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.NpcDialogUi.IsOpened, 250, 1, "Poe2MarketAndMerchantEngine.NoShop");
                    return false;
                }
                else
                {
                    if (_angeOpenShopAttempts >= 2)
                    {
                        _angeUnavailableAreaHash = curHash;
                        Log.Info("[Poe2MarketAndMerchantEngine] Ange interaction did not open dialog or MerchantUI after 2 attempts; skipping for this instance.");
                        return false;
                    }
                    return true;
                }
            }

            // MerchantUI is open! Never close or switch tabs while an item is stuck on the cursor.
            if (LokiPoe.InGameState.CursorItemOverlay.Item != null)
            {
                var curMainCtrl = LokiPoe.InGameState.InventoryUi.InventoryControl_Main;
                var curItem = LokiPoe.InGameState.CursorItemOverlay.Item;
                if (curMainCtrl?.Inventory != null && curItem != null &&
                    curMainCtrl.Inventory.CanFitItem(curItem.Size, out int freeCol, out int freeRow))
                {
                    Log.WarnFormat("[Poe2MarketAndMerchantEngine] Returning stray cursor item '{0}' to main inventory at ({1},{2}) before MerchantUI actions.",
                        curItem.FullName ?? curItem.Name, freeCol, freeRow);
                    curMainCtrl.PlaceCursorInto(freeCol, freeRow, allowOverlap: false, actuallyPlace: true);
                    await Coroutine.Sleep(220);
                }
                return true;
            }

            var upperTabs = LokiPoe.InGameState.MerchantUI.UpperTabControl;

            // Step 1: Switch to 'Earnings (Remove-only)' (index 1) before reading MerchantUI.Earnings
            if (!_earningsCheckedThisVisit)
            {
                try
                {
                    if (upperTabs?.TabNames != null && upperTabs.TabNames.Count > 1 && upperTabs.CurrentTabIndex != 1)
                    {
                        upperTabs.SwitchToTabMouse(1);
                        await Coroutine.Sleep(300);
                    }

                    var earnings = LokiPoe.InGameState.MerchantUI.Earnings;
                    if (earnings != null && earnings.Count > 0)
                    {
                        var beforeByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        Item firstEarning = null;
                        foreach (var e in earnings)
                        {
                            if (e == null || !e.IsValid) continue;
                            firstEarning ??= e;
                            if (!string.IsNullOrWhiteSpace(e.Name))
                            {
                                int stack = e.StackCount > 0 ? e.StackCount : 1;
                                beforeByName[e.Name] = beforeByName.TryGetValue(e.Name, out int cur) ? cur + stack : stack;
                            }
                        }

                        if (firstEarning != null)
                        {
                            Log.InfoFormat("[Poe2MarketAndMerchantEngine] Collecting sales earnings '{0}' (x{1}) from Ange's Earnings Tab!",
                                firstEarning.Name, firstEarning.StackCount);
                            LokiPoe.InGameState.MerchantUI.FastMoveAllEarnings(firstEarning.LocalId);
                            await Coroutine.Sleep(250);

                            var afterByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                            var afterEarnings = LokiPoe.InGameState.MerchantUI.Earnings;
                            if (afterEarnings != null)
                            {
                                foreach (var ae in afterEarnings)
                                {
                                    if (ae == null || !ae.IsValid || string.IsNullOrWhiteSpace(ae.Name)) continue;
                                    int stack = ae.StackCount > 0 ? ae.StackCount : 1;
                                    afterByName[ae.Name] = afterByName.TryGetValue(ae.Name, out int cur) ? cur + stack : stack;
                                }
                            }

                            double collectedEx = ComputeEarningsCollectionDeltaEx(beforeByName, afterByName, null);
                            if (collectedEx > 0.0)
                            {
                                _earningsZeroDeltaAttemptsThisVisit = 0;
                                var deltaParts = new List<string>();
                                foreach (var kvp in beforeByName)
                                {
                                    int aq = afterByName.TryGetValue(kvp.Key, out int rem) ? rem : 0;
                                    int dq = kvp.Value - aq;
                                    if (dq > 0)
                                        deltaParts.Add($"{dq}x {kvp.Key}");
                                }
                                string summary = deltaParts.Count > 0 ? string.Join(", ", deltaParts) : firstEarning.Name;
                                MarketBridgeService.RecordProfitLedgerEntry(new ProfitLedgerEntry
                                {
                                    Kind = "AngeEarnings",
                                    ItemOrPair = summary,
                                    CostEx = 0.0,
                                    ExpectedRevenueEx = 0.0,
                                    RealizedProfitEx = collectedEx,
                                    GoldSpent = 0,
                                    Notes = $"Collected from Ange MerchantUI.Earnings ({summary})"
                                });
                                BotLearnerService.RecordAngeEarningsCollected(collectedEx);
                                Log.InfoFormat("[Poe2MarketAndMerchantEngine] Recorded true Ange Earnings delta: +{0:F2} Ex ({1}).",
                                    collectedEx, summary);
                                return true;
                            }

                            _earningsZeroDeltaAttemptsThisVisit++;
                            if (ShouldMarkEarningsCheckedAfterClaim(collectedEx, _earningsZeroDeltaAttemptsThisVisit))
                            {
                                _earningsCheckedThisVisit = true;
                                Log.WarnFormat("[Poe2MarketAndMerchantEngine] Ange Earnings claim for '{0}' produced 0.00 Ex delta (attempt {1}; backpack full or unvalued currency); proceeding to Shop tab.",
                                    firstEarning.Name, _earningsZeroDeltaAttemptsThisVisit);
                            }
                            else
                            {
                                return true;
                            }
                        }
                    }

                    _earningsCheckedThisVisit = true;
                }
                catch (Exception ex)
                {
                    _earningsCheckedThisVisit = true;
                    Log.DebugFormat("[Poe2MarketAndMerchantEngine] Earnings collection check error: {0}", ex.Message);
                }
            }

            // Step 2: Ensure UpperTabControl is on 'Shop' (index 0), switch to target Merchant Tab, and place sellable items
            try
            {
                if (upperTabs?.TabNames != null && upperTabs.TabNames.Count > 0 && upperTabs.CurrentTabIndex != 0)
                {
                    try
                    {
                        upperTabs.SwitchToTabMouse(0);
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                        await Coroutine.Sleep(250);
                        upperTabs = LokiPoe.InGameState.MerchantUI.UpperTabControl;
                        if (upperTabs?.TabNames != null && upperTabs.TabNames.Count > 0 && upperTabs.CurrentTabIndex != 0)
                            upperTabs.SwitchToTabMouse(0);
                    }
                    await Coroutine.Sleep(250);
                }

                var lowerTabs = LokiPoe.InGameState.MerchantUI.LowerTabControl;
                int tabCount = lowerTabs?.TabNames?.Count ?? 0;
                int targetPlacementTab = _activeAngePlacementTabOverride >= 0 && _activeAngePlacementTabOverride < tabCount
                    ? _activeAngePlacementTabOverride
                    : settings.MerchantTabIndex;
                if (lowerTabs?.TabNames != null && targetPlacementTab >= 0 &&
                    targetPlacementTab < tabCount &&
                    lowerTabs.CurrentTabIndex != targetPlacementTab &&
                    sellableInBackpack.Count > 0)
                {
                    try
                    {
                        lowerTabs.SwitchToTabMouse(targetPlacementTab);
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                        await Coroutine.Sleep(250);
                        lowerTabs = LokiPoe.InGameState.MerchantUI.LowerTabControl;
                        if (lowerTabs?.TabNames != null && settings.MerchantTabIndex >= 0 &&
                            settings.MerchantTabIndex < lowerTabs.TabNames.Count &&
                            targetPlacementTab >= 0 && targetPlacementTab < lowerTabs.TabNames.Count &&
                            lowerTabs.CurrentTabIndex != targetPlacementTab)
                            lowerTabs.SwitchToTabMouse(targetPlacementTab);
                    }
                    await global::DPB2CoreBot.Humanizer.SleepRangeAsync(220, 380);
                }

                int activeTabIdx = lowerTabs?.CurrentTabIndex ?? targetPlacementTab;
                var mainCtrl = LokiPoe.InGameState.InventoryUi.InventoryControl_Main;
                var merchCtrlMove = LokiPoe.InGameState.MerchantUI.MerchantInventoryControl;
                bool anyPriceUiOpen = LokiPoe.InGameState.DisplayNoteUi.IsOpened || LokiPoe.InGameState.TradePriceItemDialogUi.IsOpened;
                if (sellableInBackpack.Count > 0 && mainCtrl != null && merchCtrlMove?.Inventory != null && !anyPriceUiOpen)
                {
                    var itemToMove = sellableInBackpack[0];
                    int moveLocalId = itemToMove.LocalId;
                    var origPos = itemToMove.LocationTopLeft;
                    var origSize = itemToMove.Size;
                    string moveKey = GetStableMerchantMoveKey(itemToMove);
                    string fpKey = GetCanonicalMerchantItemKey(itemToMove);
                    string moveName = itemToMove.FullName ?? itemToMove.Name;
                    var preMoveQuote = ComputeMerchantPrice(itemToMove, settings, forceFreshListing: true);
                    _merchantMoveAttempts.TryGetValue(moveKey, out int attempts);
                    _merchantMoveAttempts[moveKey] = attempts + 1;

                    if (!merchCtrlMove.Inventory.CanFitItem(origSize, out int targetCol, out int targetRow))
                    {
                        _fullAngeTabsThisVisit.Add(activeTabIdx);
                        var scanOrder = GetAngeTabScanOrder(tabCount, settings.MerchantTabIndex, MaxAngeTabsToScan);
                        if (lowerTabs != null &&
                            TryPickNextAngeTab(scanOrder, _fullAngeTabsThisVisit, _failedAngeTabsThisVisit, out int nextFreeCandidateTab) &&
                            nextFreeCandidateTab != activeTabIdx)
                        {
                            _activeAngePlacementTabOverride = nextFreeCandidateTab;
                            Log.InfoFormat("[Poe2MarketAndMerchantEngine] Ange Merchant Tab {0} is full for '{1}' ({2}x{3}); spilling over to Merchant Tab {4}.",
                                activeTabIdx + 1, moveName, origSize.X, origSize.Y, nextFreeCandidateTab + 1);
                            lowerTabs.SwitchToTabMouse(nextFreeCandidateTab);
                            await global::DPB2CoreBot.Humanizer.SleepRangeAsync(240, 400);
                            if (lowerTabs.CurrentTabIndex != nextFreeCandidateTab)
                            {
                                _failedAngeTabSwitchesThisVisit.TryGetValue(nextFreeCandidateTab, out int swAttempts);
                                swAttempts++;
                                _failedAngeTabSwitchesThisVisit[nextFreeCandidateTab] = swAttempts;
                                if (swAttempts >= MaxAngeTabSwitchAttempts)
                                {
                                    _failedAngeTabsThisVisit.Add(nextFreeCandidateTab);
                                    _activeAngePlacementTabOverride = -1;
                                    Log.WarnFormat("[Poe2MarketAndMerchantEngine] Failed to switch to Ange Merchant Tab {0} after {1} attempts; skipping tab this visit.",
                                        nextFreeCandidateTab + 1, swAttempts);
                                }
                            }
                            return true;
                        }

                        bool isProfitStopOrFlip = TryGetFlipRelistEntry(itemToMove, out _);
                        bool isHighPriorityIncoming = (preMoveQuote != null && preMoveQuote.ListedPriceEx >= 15.0) || isProfitStopOrFlip;
                        if (isHighPriorityIncoming && !_evictedOnceForMoveKeys.Contains(moveKey))
                        {
                            _evictedOnceForMoveKeys.Add(moveKey);
                            EnsureListedMerchantItemsLoaded();
                            var shopCandidates = BuildMerchantListingCandidates(merchCtrlMove.Inventory.Items, settings);
                            var evictTarget = SelectDeadStockItemForEviction(
                                shopCandidates,
                                preMoveQuote?.ListedPriceEx ?? 0.0,
                                requireSpaceForIncoming: true);

                            if (evictTarget != null)
                            {
                                var evictItem = merchCtrlMove.Inventory.Items?.FirstOrDefault(x => x != null && x.IsValid && x.LocalId == evictTarget.LocalId);
                                if (evictItem != null && mainCtrl.Inventory != null && mainCtrl.Inventory.CanFitItem(evictItem.Size, out _, out _))
                                {
                                    Log.InfoFormat("[Poe2MarketAndMerchantEngine] Evicting decayed non-jackpot dead stock '{0}' ({1:F1} Ex, Stage={2}, {3:F0}m unsold) to make space for high-priority '{4}' ({5:F1} Ex).",
                                        evictTarget.Name, evictTarget.ListedPriceEx, evictTarget.DecayStage, evictTarget.MinutesUnsold,
                                        moveName, preMoveQuote?.ListedPriceEx ?? 0.0);
                                    merchCtrlMove.FastMove(evictItem.LocalId);
                                    await Coroutine.Sleep(250);
                                    RemoveEvictedListingState(evictItem.LocalId, evictTarget.Key);
                                    MarkWithdrawnItemInBackpackBlocked(evictTarget.Name, evictTarget.Key);
                                    return true;
                                }
                            }
                        }

                        _failedMerchantMoveKeys.Add(moveKey);
                        _overflowPublicTabKeys.Add(moveKey);
                        Log.WarnFormat("[Poe2MarketAndMerchantEngine] All checked Ange Merchant Tabs (1..{0}) have no space for '{1}' ({2}x{3}); queuing overflow for public ~price stash tab.",
                            Math.Min(Math.Max(1, tabCount), MaxAngeTabsToScan), moveName, origSize.X, origSize.Y);
                        return true;
                    }

                    Log.InfoFormat("[Poe2MarketAndMerchantEngine] Placing sellable item '{0}' into Ange's Merchant Tab {1} at ({2},{3}) (attempt {4}/2)...",
                        moveName, activeTabIdx + 1, targetCol, targetRow, attempts + 1);

                    // Primary: Ctrl+Click FastMove (native PoE2 move into open Ange Merchant Tab; opens TradePriceItemDialogUi 'SET ITEM PRICE')
                    string moveStatus = "None";
                    var fmRes = mainCtrl.FastMove(moveLocalId);
                    moveStatus = fmRes.ToString();
                    await global::DPB2CoreBot.Humanizer.GaussianSleepAsync(420.0, 90.0, 280, 650);

                    // Handle PoE2 Ange native 'SET ITEM PRICE' dialog (TradePriceItemDialogUi)
                    if (LokiPoe.InGameState.TradePriceItemDialogUi.IsOpened)
                    {
                        // Pre-list live Tier 3 securable price check (coroutine-safe poll so we never resume off the DPB2 coroutine thread)
                        bool isPriorityItem = IsPriorityTier3Item(itemToMove, preMoveQuote);
                        if (preMoveQuote != null && preMoveQuote.ListedPriceEx >= 5.0 &&
                            !TryGetCachedTier3Price(fpKey, out _) &&
                            TryConsumeTier3VisitBudget(isPriorityItem, ref _tier3ChecksThisVisit, ref _tier3PriorityChecksThisVisit))
                        {
                            var t3Task = TryQueryTier3Trade2PriceCheckAsync(itemToMove, settings);
                            for (int tw = 0; tw < 35 && !t3Task.IsCompleted; tw++)
                                await Coroutine.Sleep(100);
                            preMoveQuote = ComputeMerchantPrice(itemToMove, settings, forceFreshListing: true);
                        }

                        if (preMoveQuote != null && preMoveQuote.ShouldListInMerchant && preMoveQuote.Quantity > 0)
                        {
                            string currName = preMoveQuote.Currency == LokiPoe.InGameState.PriceCurrencyEnum.DivineOrb
                                ? "Divine Orb"
                                : (preMoveQuote.Currency == LokiPoe.InGameState.PriceCurrencyEnum.ChaosOrb
                                    ? "Chaos Orb"
                                    : (preMoveQuote.Currency == LokiPoe.InGameState.PriceCurrencyEnum.RegalOrb
                                        ? "Regal Orb"
                                        : "Exalted Orb"));

                            string curType = LokiPoe.InGameState.TradePriceItemDialogUi.SelectedPriceType ?? string.Empty;
                            if (!string.Equals(curType, currName, StringComparison.OrdinalIgnoreCase))
                            {
                                LokiPoe.InGameState.TradePriceItemDialogUi.SelectPriceCurrency(currName);
                                await global::DPB2CoreBot.Humanizer.SleepRangeAsync(160, 290);
                            }

                            LokiPoe.InGameState.TradePriceItemDialogUi.Price = preMoveQuote.Quantity.ToString();
                            await global::DPB2CoreBot.Humanizer.SleepRangeAsync(150, 280);
                            LokiPoe.InGameState.TradePriceItemDialogUi.ListItem();
                            await global::DPB2CoreBot.Humanizer.GaussianSleepAsync(420.0, 95.0, 280, 680);

                            if (!LokiPoe.InGameState.TradePriceItemDialogUi.IsOpened)
                            {
                                EnsureListedMerchantItemsLoaded();
                                ListedItemTimestampsUtc[fpKey] = DateTime.UtcNow;
                                ItemRepriceStageByKey[fpKey] = 0;
                                _seenMerchantKeysThisVisit.Add(fpKey);
                                ActiveMerchantListingMeta[fpKey] = new ActiveMerchantListingRecord
                                {
                                    Category = string.IsNullOrWhiteSpace(preMoveQuote.Category) ? "Rare_Gear" : preMoveQuote.Category,
                                    UndercutPercent = preMoveQuote.UndercutPercent,
                                    ListedPriceEx = preMoveQuote.ListedPriceEx,
                                    FirstListedUtc = ListedItemTimestampsUtc[fpKey]
                                };
                                if (TryGetFlipRelistEntry(itemToMove, out var listedFlip))
                                    MarkFlipRelistListed(listedFlip);
                                SaveListedMerchantItemsSnapshot();
                                Log.InfoFormat("[Poe2MarketAndMerchantEngine] Listed '{0}' in Ange's Merchant Tab {1} via TradePriceItemDialogUi at {2} {3}!",
                                    moveName, activeTabIdx + 1, preMoveQuote.Quantity, currName);
                                return true;
                            }
                            else
                            {
                                Log.WarnFormat("[Poe2MarketAndMerchantEngine] TradePriceItemDialogUi remained open after ListItem() for '{0}'; closing safely.", moveName);
                                await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.TradePriceItemDialogUi.IsOpened, 200, 1, "MarketEngine.TradePriceItemDialogUi");
                                _failedMerchantMoveKeys.Add(moveKey);
                                _overflowPublicTabKeys.Add(moveKey);
                                return true;
                            }
                        }
                        else
                        {
                            Log.InfoFormat("[Poe2MarketAndMerchantEngine] TradePriceItemDialogUi opened for '{0}' but quote invalid/unlisted; closing dialog.", moveName);
                            await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.TradePriceItemDialogUi.IsOpened, 200, 1, "MarketEngine.TradePriceItemDialogUi");
                            _failedMerchantMoveKeys.Add(moveKey);
                            return true;
                        }
                    }

                    bool stillInBackpack = LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.Inventory?.Items
                        ?.Any(i => i != null && i.IsValid && i.LocalId == moveLocalId) ?? false;

                    // Fallback: Pickup + PlaceCursorInto ONLY if FastMove left item in backpack and neither pricing dialog opened
                    if (stillInBackpack && !LokiPoe.InGameState.DisplayNoteUi.IsOpened && !LokiPoe.InGameState.TradePriceItemDialogUi.IsOpened && attempts == 0)
                    {
                        if (LokiPoe.InGameState.CursorItemOverlay.Item == null)
                        {
                            var pickRes = mainCtrl.Pickup(moveLocalId);
                            moveStatus = pickRes.ToString();
                            await Coroutine.Sleep(200);
                        }

                        if (LokiPoe.InGameState.CursorItemOverlay.Item != null)
                        {
                            var placeRes = merchCtrlMove.PlaceCursorInto(targetCol, targetRow, allowOverlap: false, actuallyPlace: true);
                            moveStatus = placeRes.ToString();
                            await Coroutine.Sleep(350);
                        }
                    }

                    // Safety: always return any item still stuck on cursor to origPos (or first free slot)
                    if (LokiPoe.InGameState.CursorItemOverlay.Item != null)
                    {
                        var retRes = mainCtrl.PlaceCursorInto(origPos.X, origPos.Y, allowOverlap: false, actuallyPlace: true);
                        await Coroutine.Sleep(200);
                        if (LokiPoe.InGameState.CursorItemOverlay.Item != null &&
                            mainCtrl.Inventory != null &&
                            mainCtrl.Inventory.CanFitItem(origSize, out int freeX, out int freeY))
                        {
                            mainCtrl.PlaceCursorInto(freeX, freeY, allowOverlap: false, actuallyPlace: true);
                            await Coroutine.Sleep(200);
                        }
                        if (_merchantMoveAttempts[moveKey] >= 2 || !string.Equals(moveStatus, "None", StringComparison.Ordinal))
                        {
                            _failedMerchantMoveKeys.Add(moveKey);
                            _overflowPublicTabKeys.Add(moveKey);
                            Log.WarnFormat("[Poe2MarketAndMerchantEngine] Merchant transfer for '{0}' returned {1} (ret={2}); returned to backpack and queued overflow for public ~price stash tab.",
                                moveName, moveStatus, retRes);
                        }
                    }
                    else
                    {
                        stillInBackpack = LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.Inventory?.Items
                            ?.Any(i => i != null && i.IsValid && i.LocalId == moveLocalId) ?? false;
                        if (stillInBackpack && !LokiPoe.InGameState.DisplayNoteUi.IsOpened && !LokiPoe.InGameState.TradePriceItemDialogUi.IsOpened &&
                            (_merchantMoveAttempts[moveKey] >= 2 || !string.Equals(moveStatus, "None", StringComparison.Ordinal)))
                        {
                            _failedMerchantMoveKeys.Add(moveKey);
                            _overflowPublicTabKeys.Add(moveKey);
                            Log.WarnFormat("[Poe2MarketAndMerchantEngine] Move('{0}') returned {1} without placing into Ange's Merchant Tab; queuing overflow for public ~price stash tab.",
                                moveName, moveStatus);
                        }
                    }

                    if (!LokiPoe.InGameState.DisplayNoteUi.IsOpened && !LokiPoe.InGameState.TradePriceItemDialogUi.IsOpened)
                        return true;
                }

                // Step 3: Price unpriced items and apply step-down decay markdowns across ALL occupied Ange tabs (Tab 1..7)
                EnsureListedMerchantItemsLoaded();
                var merchCtrl = LokiPoe.InGameState.MerchantUI.MerchantInventoryControl;
                var merchItems = merchCtrl?.Inventory?.Items;
                if (merchCtrl != null && merchItems != null)
                {
                    foreach (var cur in merchItems)
                    {
                        if (cur == null || !cur.IsValid) continue;
                        _seenMerchantKeysThisVisit.Add(GetCanonicalMerchantItemKey(cur));
                    }

                    // Proactive dead-stock eviction when backpack has >= 8 free cells
                    var mainInvForEvict = LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.Inventory;
                    int freeCellsForEvict = 60 - Poe2LootTriageEngine.ComputeBackpackUsedCells(mainInvForEvict?.Items);
                    if (freeCellsForEvict >= 8 && mainInvForEvict != null)
                    {
                        var proactiveCandidates = BuildMerchantListingCandidates(merchItems, settings);
                        var proactiveEvict = SelectDeadStockItemForEviction(proactiveCandidates, 0.0, requireSpaceForIncoming: false);
                        if (proactiveEvict != null)
                        {
                            var evictItem = merchItems.FirstOrDefault(m => m != null && m.IsValid && m.LocalId == proactiveEvict.LocalId);
                            if (evictItem != null && mainInvForEvict.CanFitItem(evictItem.Size, out _, out _))
                            {
                                Log.InfoFormat("[Poe2MarketAndMerchantEngine] Proactively withdrawing dead non-jackpot stock '{0}' ({1:F1} Ex, Stage={2}, {3:F0}m unsold; {4} free backpack cells).",
                                    proactiveEvict.Name, proactiveEvict.ListedPriceEx, proactiveEvict.DecayStage, proactiveEvict.MinutesUnsold, freeCellsForEvict);
                                merchCtrl.FastMove(evictItem.LocalId);
                                await Coroutine.Sleep(250);
                                RemoveEvictedListingState(evictItem.LocalId, proactiveEvict.Key);
                                MarkWithdrawnItemInBackpackBlocked(proactiveEvict.Name, proactiveEvict.Key);
                                RecordWithdrawnDeadStockForCleanup();
                                return true;
                            }
                        }
                    }

                    int intervalMins = Math.Max(5, settings.RepriceIntervalMinutes);
                    var prioritizedMerchItems = merchItems
                        .Where(m => m != null && m.IsValid)
                        .OrderByDescending(m => ComputeMerchantPrice(m, settings)?.ListedPriceEx ?? 0.0)
                        .ToList();
                    foreach (var mItem in prioritizedMerchItems)
                    {
                        if (_deferredPricingLocalIdsThisVisit.Contains(mItem.LocalId))
                            continue;
                        string mKey = GetCanonicalMerchantItemKey(mItem);

                        bool stateDirty = false;
                        if (!ListedItemTimestampsUtc.ContainsKey(mKey))
                        {
                            ListedItemTimestampsUtc[mKey] = DateTime.UtcNow;
                            stateDirty = true;
                        }

                        double minsUnsold = (DateTime.UtcNow - ListedItemTimestampsUtc[mKey]).TotalMinutes;
                        int currentStage = minsUnsold >= intervalMins * 8.0 ? 4
                            : (minsUnsold >= intervalMins * 4.0 ? 3
                            : (minsUnsold >= intervalMins * 2.0 ? 2
                            : (minsUnsold >= intervalMins ? 1 : 0)));
                        int lastStage = ItemRepriceStage.TryGetValue(mItem.LocalId, out int s)
                            ? s
                            : (ItemRepriceStageByKey.TryGetValue(mKey, out int sk) ? sk : 0);

                        if (stateDirty)
                            SaveListedMerchantItemsSnapshot();

                        bool matchedByLocalId = PricedMerchantItemLocalIds.Contains(mItem.LocalId);
                        bool matchedByKey = ItemRepriceStageByKey.ContainsKey(mKey);
                        if (matchedByKey && !matchedByLocalId)
                            PricedMerchantItemLocalIds.Add(mItem.LocalId);

                        bool isAlreadyPriced = matchedByLocalId || matchedByKey;
                        if (isAlreadyPriced)
                        {
                            // If shop repricing ladder is disabled, or item has already reached current decay stage, skip
                            if (!settings.EnableShopRepricingLadder || currentStage <= lastStage)
                                continue;
                        }

                        // Tier 3 live /api/trade2 price check via :17890 (coroutine-safe poll so we never resume on a threadpool thread)
                        var preQuote = ComputeMerchantPrice(mItem, settings);
                        bool isPriorityMerchItem = IsPriorityTier3Item(mItem, preQuote);
                        if (preQuote.ListedPriceEx >= 5.0 &&
                            !TryGetCachedTier3Price(mKey, out _) &&
                            TryConsumeTier3VisitBudget(isPriorityMerchItem, ref _tier3ChecksThisVisit, ref _tier3PriorityChecksThisVisit))
                        {
                            var t3Task = TryQueryTier3Trade2PriceCheckAsync(mItem, settings);
                            for (int tw = 0; tw < 35 && !t3Task.IsCompleted; tw++)
                                await Coroutine.Sleep(100);
                        }

                        var quote = ComputeMerchantPrice(mItem, settings);
                        if (!quote.ShouldListInMerchant || quote.Quantity <= 0)
                        {
                            if (currentStage >= 4)
                            {
                                var mainInv = LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.Inventory;
                                if (mainInv != null && mainInv.CanFitItem(mItem.Size))
                                {
                                    Log.InfoFormat("[Poe2MarketAndMerchantEngine] Withdrawing decayed below-floor item '{0}' (Stage {1}, {2:F0}m unsold) for vendor/disenchant.",
                                        mItem.FullName ?? mItem.Name, currentStage, minsUnsold);
                                    merchCtrl.FastMove(mItem.LocalId);
                                    await Coroutine.Sleep(250);
                                    PricedMerchantItemLocalIds.Remove(mItem.LocalId);
                                    ItemRepriceStage.Remove(mItem.LocalId);
                                    ListedItemTimestampsUtc.Remove(mKey);
                                    ItemRepriceStageByKey.Remove(mKey);
                                    ActiveMerchantListingMeta.Remove(mKey);
                                    SaveListedMerchantItemsSnapshot();
                                    continue;
                                }
                            }

                            PricedMerchantItemLocalIds.Add(mItem.LocalId);
                            ItemRepriceStage[mItem.LocalId] = currentStage;
                            ItemRepriceStageByKey[mKey] = currentStage;
                            SaveListedMerchantItemsSnapshot();
                            continue;
                        }

                        if (!LokiPoe.InGameState.DisplayNoteUi.IsOpened && !LokiPoe.InGameState.TradePriceItemDialogUi.IsOpened)
                        {
                            Log.InfoFormat("[Poe2MarketAndMerchantEngine] Opening pricing UI for '{0}' (Stage {1}, {2:F0}m unsold) -> {3}...",
                                mItem.FullName ?? mItem.Name, currentStage, minsUnsold, quote.Reason);
                            await global::DPB2CoreBot.Humanizer.GaussianSleepAsync(340.0, 90.0, 200, 580);
                            merchCtrl.OpenDisplayNote(mItem.LocalId, true);
                            await global::DPB2CoreBot.Humanizer.GaussianSleepAsync(420.0, 95.0, 280, 680);

                            if (!LokiPoe.InGameState.DisplayNoteUi.IsOpened && !LokiPoe.InGameState.TradePriceItemDialogUi.IsOpened)
                            {
                                await global::DPB2CoreBot.Humanizer.SleepRangeAsync(280, 460);
                                merchCtrl.OpenDisplayNote(mItem.LocalId, true);
                                await global::DPB2CoreBot.Humanizer.GaussianSleepAsync(420.0, 95.0, 280, 680);
                            }
                        }

                        if (LokiPoe.InGameState.TradePriceItemDialogUi.IsOpened)
                        {
                            string currName = quote.Currency == LokiPoe.InGameState.PriceCurrencyEnum.DivineOrb
                                ? "Divine Orb"
                                : (quote.Currency == LokiPoe.InGameState.PriceCurrencyEnum.ChaosOrb
                                    ? "Chaos Orb"
                                    : (quote.Currency == LokiPoe.InGameState.PriceCurrencyEnum.RegalOrb
                                        ? "Regal Orb"
                                        : "Exalted Orb"));

                            string curType = LokiPoe.InGameState.TradePriceItemDialogUi.SelectedPriceType ?? string.Empty;
                            if (!string.Equals(curType, currName, StringComparison.OrdinalIgnoreCase))
                            {
                                LokiPoe.InGameState.TradePriceItemDialogUi.SelectPriceCurrency(currName);
                                await global::DPB2CoreBot.Humanizer.SleepRangeAsync(160, 290);
                            }

                            LokiPoe.InGameState.TradePriceItemDialogUi.Price = quote.Quantity.ToString();
                            await global::DPB2CoreBot.Humanizer.SleepRangeAsync(150, 280);
                            LokiPoe.InGameState.TradePriceItemDialogUi.ListItem();
                            await global::DPB2CoreBot.Humanizer.GaussianSleepAsync(420.0, 95.0, 280, 680);

                            if (!LokiPoe.InGameState.TradePriceItemDialogUi.IsOpened)
                            {
                                if (currentStage >= 4 && lastStage < 4 && ActiveMerchantListingMeta.TryGetValue(mKey, out var prevMeta))
                                {
                                    BotLearnerService.RecordMerchantSaleOrExpiry(prevMeta.Category, prevMeta.UndercutPercent, 0.0, sold: false);
                                }

                                PricedMerchantItemLocalIds.Add(mItem.LocalId);
                                ItemRepriceStage[mItem.LocalId] = currentStage;
                                ItemRepriceStageByKey[mKey] = currentStage;
                                ActiveMerchantListingMeta[mKey] = new ActiveMerchantListingRecord
                                {
                                    Category = string.IsNullOrWhiteSpace(quote.Category) ? "Rare_Gear" : quote.Category,
                                    UndercutPercent = quote.UndercutPercent,
                                    ListedPriceEx = quote.ListedPriceEx,
                                    FirstListedUtc = ListedItemTimestampsUtc[mKey]
                                };
                                SaveListedMerchantItemsSnapshot();
                                if (TryGetFlipRelistEntry(mItem, out var flipEntry))
                                {
                                    MarkFlipRelistListed(flipEntry);
                                    MarketBridgeService.RecordProfitLedgerEntry(new ProfitLedgerEntry
                                    {
                                        OrderId = flipEntry.OrderId,
                                        Kind = "FlipRelist",
                                        ItemOrPair = mItem.FullName ?? mItem.Name,
                                        CostEx = flipEntry.BoughtPriceEx,
                                        ExpectedRevenueEx = quote.Currency == LokiPoe.InGameState.PriceCurrencyEnum.DivineOrb
                                            ? quote.Quantity * Poe2AutoCraftingEngine.GetCurrencyExaltRate("Divine Orb", 380.0)
                                            : (quote.Currency == LokiPoe.InGameState.PriceCurrencyEnum.ChaosOrb
                                                ? quote.Quantity * Poe2AutoCraftingEngine.GetCurrencyExaltRate("Chaos Orb", 33.5)
                                                : quote.Quantity),
                                        RealizedProfitEx = 0,
                                        GoldSpent = 0,
                                        Notes = $"Listed Stage {currentStage} via TradePriceItemDialogUi at {quote.Quantity} {currName}"
                                    });
                                }
                                Log.InfoFormat("[Poe2MarketAndMerchantEngine] Listed/Repriced '{0}' (Stage {1}) via TradePriceItemDialogUi at {2} {3}!",
                                    mItem.FullName ?? mItem.Name, currentStage, quote.Quantity, currName);
                                return true;
                            }
                            else
                            {
                                Log.WarnFormat("[Poe2MarketAndMerchantEngine] TradePriceItemDialogUi remained open after ListItem() for '{0}' (Stage {1}); closing safely without marking repriced.",
                                    mItem.FullName ?? mItem.Name, currentStage);
                                await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.TradePriceItemDialogUi.IsOpened, 220, 1, "MarketEngine.TradePriceItemDialogUi");
                                continue;
                            }
                        }
                        else if (LokiPoe.InGameState.DisplayNoteUi.IsOpened)
                        {
                            LokiPoe.InGameState.DisplayNoteUi.SelectPriceType(LokiPoe.InGameState.ItemPriceTypeEnum.ExactPrice);
                            await global::DPB2CoreBot.Humanizer.SleepRangeAsync(110, 210);
                            LokiPoe.InGameState.DisplayNoteUi.SelectPriceCurrency(quote.Currency);
                            await global::DPB2CoreBot.Humanizer.SleepRangeAsync(110, 210);
                            LokiPoe.InGameState.DisplayNoteUi.SetPriceCurrencyQuantity(quote.Quantity.ToString());
                            await global::DPB2CoreBot.Humanizer.SleepRangeAsync(120, 230);
                            LokiPoe.InGameState.DisplayNoteUi.Accept();
                            await global::DPB2CoreBot.Humanizer.GaussianSleepAsync(340.0, 80.0, 220, 560);

                            if (currentStage >= 4 && lastStage < 4 && ActiveMerchantListingMeta.TryGetValue(mKey, out var prevMeta))
                            {
                                BotLearnerService.RecordMerchantSaleOrExpiry(prevMeta.Category, prevMeta.UndercutPercent, 0.0, sold: false);
                            }

                            PricedMerchantItemLocalIds.Add(mItem.LocalId);
                            ItemRepriceStage[mItem.LocalId] = currentStage;
                            ItemRepriceStageByKey[mKey] = currentStage;
                            ActiveMerchantListingMeta[mKey] = new ActiveMerchantListingRecord
                            {
                                Category = string.IsNullOrWhiteSpace(quote.Category) ? "Rare_Gear" : quote.Category,
                                UndercutPercent = quote.UndercutPercent,
                                ListedPriceEx = quote.ListedPriceEx,
                                FirstListedUtc = ListedItemTimestampsUtc[mKey]
                            };
                            SaveListedMerchantItemsSnapshot();
                            if (TryGetFlipRelistEntry(mItem, out var flipEntry))
                            {
                                MarkFlipRelistListed(flipEntry);
                                MarketBridgeService.RecordProfitLedgerEntry(new ProfitLedgerEntry
                                {
                                    OrderId = flipEntry.OrderId,
                                    Kind = "FlipRelist",
                                    ItemOrPair = mItem.FullName ?? mItem.Name,
                                    CostEx = flipEntry.BoughtPriceEx,
                                    ExpectedRevenueEx = quote.Currency == LokiPoe.InGameState.PriceCurrencyEnum.DivineOrb
                                        ? quote.Quantity * Poe2AutoCraftingEngine.GetCurrencyExaltRate("Divine Orb", 380.0)
                                        : (quote.Currency == LokiPoe.InGameState.PriceCurrencyEnum.ChaosOrb
                                            ? quote.Quantity * Poe2AutoCraftingEngine.GetCurrencyExaltRate("Chaos Orb", 33.5)
                                            : quote.Quantity),
                                    RealizedProfitEx = 0,
                                    GoldSpent = 0,
                                    Notes = $"Listed Stage {currentStage} at {quote.Quantity} {quote.Currency}"
                                });
                            }
                            Log.InfoFormat("[Poe2MarketAndMerchantEngine] Listed/Repriced '{0}' (Stage {1}) for Instant Buyout at {2} {3}!",
                                mItem.FullName ?? mItem.Name, currentStage, quote.Quantity, quote.Currency);
                            return true;
                        }
                        else
                        {
                            // Neither pricing dialog opened; do NOT falsely mark the decay stage complete in persistent state.
                            // Defer for this visit so the next Ange visit/heartbeat can retry repricing (e.g., Cataclysm Dew).
                            _openPricingUiAttemptsThisVisit.TryGetValue(mItem.LocalId, out int openAttempts);
                            openAttempts++;
                            _openPricingUiAttemptsThisVisit[mItem.LocalId] = openAttempts;
                            if (ShouldMarkPricingAttemptExhausted(openAttempts))
                            {
                                _deferredPricingLocalIdsThisVisit.Add(mItem.LocalId);
                            }
                            Log.WarnFormat(
                                "[Poe2MarketAndMerchantEngine] Pricing UI did not open for '{0}' (LocalId={1}, Stage={2}, attempt={3}/{4}); deferring retry to next Ange visit instead of marking stage complete.",
                                mItem.FullName ?? mItem.Name, mItem.LocalId, currentStage, openAttempts, MaxOpenPricingUiAttempts);
                        }
                    }
                }
                // Advance to the next unvisited Ange Merchant Tab (Tab 1..7) for Decay-Ladder repricing
                _repriceCheckedAngeTabsThisVisit.Add(activeTabIdx);
                var repriceScanOrder = GetAngeTabScanOrder(tabCount, settings.MerchantTabIndex, MaxAngeTabsToScan);
                if (lowerTabs != null &&
                    TryPickNextAngeTab(repriceScanOrder, _repriceCheckedAngeTabsThisVisit, _failedAngeTabsThisVisit, out int nextRepriceTab))
                {
                    lowerTabs.SwitchToTabMouse(nextRepriceTab);
                    await global::DPB2CoreBot.Humanizer.SleepRangeAsync(240, 400);
                    if (lowerTabs.CurrentTabIndex != nextRepriceTab)
                    {
                        _failedAngeTabSwitchesThisVisit.TryGetValue(nextRepriceTab, out int swAttempts);
                        swAttempts++;
                        _failedAngeTabSwitchesThisVisit[nextRepriceTab] = swAttempts;
                        if (swAttempts >= MaxAngeTabSwitchAttempts)
                        {
                            _failedAngeTabsThisVisit.Add(nextRepriceTab);
                            Log.WarnFormat("[Poe2MarketAndMerchantEngine] Failed to switch to Ange Merchant Tab {0} during decay sweep after {1} attempts; skipping reconciliation for this visit.",
                                nextRepriceTab + 1, swAttempts);
                        }
                    }
                    return true;
                }

                // Only reconcile removed/sold listings when EVERY expected Ange tab was genuinely visited without switch failures.
                if (CanReconcileMerchantListings(repriceScanOrder.Count, _repriceCheckedAngeTabsThisVisit.Count, _failedAngeTabsThisVisit.Count))
                {
                    var removedKeys = ActiveMerchantListingMeta.Keys.Where(k => !_seenMerchantKeysThisVisit.Contains(k)).ToList();
                    if (removedKeys.Count > 0)
                    {
                        foreach (string rk in removedKeys)
                        {
                            var meta = ActiveMerchantListingMeta[rk];
                            double hoursListed = Math.Max(0.05, (DateTime.UtcNow - meta.FirstListedUtc).TotalHours);
                            double exPerHour = meta.ListedPriceEx / hoursListed;
                            BotLearnerService.RecordMerchantSaleOrExpiry(meta.Category, meta.UndercutPercent, exPerHour, sold: true);
                            ActiveMerchantListingMeta.Remove(rk);
                            ListedItemTimestampsUtc.Remove(rk);
                            ItemRepriceStageByKey.Remove(rk);
                        }
                        SaveListedMerchantItemsSnapshot();
                    }
                }
                else if (repriceScanOrder.Count > 0)
                {
                    Log.WarnFormat(
                        "[Poe2MarketAndMerchantEngine] Skipping ActiveMerchantListingMeta reconciliation (visited={0}/{1}, failedTabs={2}) to avoid falsely removing live listings.",
                        _repriceCheckedAngeTabsThisVisit.Count, repriceScanOrder.Count, _failedAngeTabsThisVisit.Count);
                }
            }
            catch (Exception ex)
            {
                Log.WarnFormat("[Poe2MarketAndMerchantEngine] MerchantUI listing/pricing error: {0}", ex.Message);
            }

            // Close MerchantUI once all earnings, placements, and multi-tab repricing sweeps are complete
            ResetAngeVisitTabState();
            _periodicAngeMaintenanceSw.Restart();
            Log.Info("[Poe2MarketAndMerchantEngine] Ange MerchantUI tasks complete. Closing MerchantUI.");
            await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.TradePriceItemDialogUi.IsOpened, 200, 1, "MarketEngine.TradePriceItemDialogUi");
            await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.DisplayNoteUi.IsOpened, 200, 1, "MarketEngine.DisplayNoteUi");
            await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.MerchantUI.IsOpened, 250, 1, "MarketEngine.MerchantUI");
            return true;
        }

        /// <summary>
        /// Configures an open Premium Stash Tab as Public with an Exact Price on All Items using PremiumStashSettingsUi.
        /// </summary>
        public static async Task<bool> ConfigurePublicStashTabAsync(
            LokiPoe.InGameState.PriceCurrencyEnum currency,
            int exactPriceQuantity)
        {
            if (!LokiPoe.InGameState.PremiumStashSettingsUi.IsOpened)
                return false;

            if (!LokiPoe.InGameState.PremiumStashSettingsUi.IsPublic)
            {
                LokiPoe.InGameState.PremiumStashSettingsUi.ClickPublicButton();
                await Coroutine.Sleep(150);
            }

            LokiPoe.InGameState.PremiumStashSettingsUi.SelectPriceType(
                LokiPoe.InGameState.PremiumPriceTypeEnum.SetExactPriceOnAllItems);
            await Coroutine.Sleep(120);

            LokiPoe.InGameState.PremiumStashSettingsUi.SelectPriceCurrency(currency);
            await Coroutine.Sleep(120);

            LokiPoe.InGameState.PremiumStashSettingsUi.SetPriceCurrencyQuantity(exactPriceQuantity.ToString());
            await Coroutine.Sleep(120);

            LokiPoe.InGameState.PremiumStashSettingsUi.Close();
            await Coroutine.Sleep(200);
            return true;
        }

        /// <summary>
        /// Strict safety guard: Returns true if the player is currently inside another player's hideout
        /// (indicated by the Leave Hideout button or Hideout area with IsMyHideoutArea == false).
        /// All vendor selling operations MUST be blocked when in a seller's hideout.
        /// </summary>
        private static readonly Stopwatch _staleSellerHideoutSw = new Stopwatch();
        private static uint _staleSellerHideoutAreaHash;

        /// <summary>
        /// Pure guard deciding whether the bot should leave a foreign Hideout when NPCBuyWindowUi is closed.
        /// Never ejects PartyFollowLeader from a party leader's hideout.
        /// </summary>
        public static bool ShouldLeaveStaleSellerHideout(
            bool inSellerHideout,
            bool npcBuyOpen,
            bool hasActiveBuyOrder,
            BotOperatingMode operatingMode,
            long elapsedInHideoutWithoutWindowMs)
        {
            if (!inSellerHideout || npcBuyOpen)
                return false;
            if (operatingMode == BotOperatingMode.PartyFollowLeader)
                return false;
            long graceMs = hasActiveBuyOrder ? 6000 : 1800;
            return elapsedInHideoutWithoutWindowMs >= graceMs;
        }

        public static bool IsInSellerHideout()
        {
            return LokiPoe.IsInGame && IsInSellerHideoutForInstantBuyout();
        }

        public static bool IsInstantBuyoutFastMoveConfirmed(FastMoveResult moveRes, bool stillHighlighted)
            => moveRes == FastMoveResult.None && !stillHighlighted;

        /// <summary>
        /// Executes the Seller Hideout Instant-Buyout Pickup Sequence whenever:
        /// - The user clicks "Travel to Hideout" in the browser or in-game '/' Market UI, OR
        /// - The bot triggers a teleport via POST /api/trade2/whisper { token: hideout_token }.
        /// Detects IsLeaveHideoutButtonShowing + NPCBuyWindowUi.IsOpened, inspects NPCBuyWindowUi.HighlightedItems
        /// (the violet blinking canvas), verifies equip requirements + BiS upgrade math + Gold/Orb budget,
        /// executes FastMove(localId) to purchase, and calls LeaveHideout().
        /// Enforces strict safeguards so that visiting a seller's hideout NEVER allows accidental vendoring
        /// of player inventory items to the remote player's vendor NPC.
        /// </summary>
        public static async Task<bool> HandleSellerHideoutInstantBuyoutAsync(DPB2CoreSettings settings)
        {
            if (!LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead || !LokiPoe.ProcessHookManager.IsEnabled)
                return false;

            // Strict Seller Hideout Safety Guard:
            // Check if we are visiting another player's Hideout (IsLeaveHideoutButtonShowing == true)
            bool inSellerHideout = IsInSellerHideout();
            if (!inSellerHideout)
            {
                _staleSellerHideoutSw.Reset();
                _staleSellerHideoutAreaHash = 0;
                return false;
            }

            // In another player's hideout: strictly prevent falling through to vendor sell logic!
            if (!settings.AutoPickupHighlightedInSellerHideout || !LokiPoe.InGameState.NPCBuyWindowUi.IsOpened)
            {
                if (LokiPoe.InGameState.NPCBuyWindowUi.IsOpened)
                {
                    _staleSellerHideoutSw.Reset();
                    Log.Warn("[Poe2MarketAndMerchantEngine] Seller hideout detected with NPCBuyWindowUi open but AutoPickup disabled. Closing window and leaving hideout to prevent accidental vendoring!");
                    await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.NPCBuyWindowUi.IsOpened, 250, 1, "MarketEngine.SellerHideoutClose");
                    if (LokiPoe.IsInGame && LokiPoe.Me != null && !LokiPoe.Me.IsDead && LokiPoe.ProcessHookManager.IsEnabled)
                    {
                        await global::DPB2CoreBot.Humanizer.SleepRangeAsync(480, 860);
                        await LeaveSellerHideoutHumanizedAsync("MarketEngine.LeaveAutoPickupDisabled");
                    }
                    return true;
                }

                uint areaHash = LokiPoe.LocalData.AreaHash;
                if (!_staleSellerHideoutSw.IsRunning || _staleSellerHideoutAreaHash != areaHash)
                {
                    _staleSellerHideoutAreaHash = areaHash;
                    _staleSellerHideoutSw.Restart();
                }

                var active = MarketBridgeService.GetActiveBuyOrder();
                bool hasActive = active != null &&
                                 (string.Equals(active.Status, "Teleporting", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(active.Status, "Purchasing", StringComparison.OrdinalIgnoreCase));
                if (ShouldLeaveStaleSellerHideout(true, false, hasActive, settings.BotOperatingMode, _staleSellerHideoutSw.ElapsedMilliseconds))
                {
                    Log.WarnFormat("[Poe2MarketAndMerchantEngine] Stale seller hideout detected (NPCBuyWindowUi closed for {0}ms, ActiveOrder={1}). Leaving hideout to return home.",
                        _staleSellerHideoutSw.ElapsedMilliseconds, hasActive ? active.OrderId : "none");
                    if (hasActive)
                        MarketBridgeService.MarkActiveOrderOutcome("Failed", "NPCBuyWindowUi closed before purchase completed.");
                    _staleSellerHideoutSw.Reset();
                    await global::DPB2CoreBot.Humanizer.SleepRangeAsync(450, 850);
                    await LeaveSellerHideoutHumanizedAsync("MarketEngine.LeaveStaleSellerHideout");
                }
                else
                {
                    await global::DPB2CoreBot.Humanizer.SleepRangeAsync(220, 380);
                }
                return true; // We are in seller hideout; return true so caller does NOT fall through to vendor selling!
            }

            _staleSellerHideoutSw.Reset();

            try
            {
                var buyCtrl = LokiPoe.InGameState.NPCBuyWindowUi.InventoryControl;
                var highlightedItems = LokiPoe.InGameState.NPCBuyWindowUi.HighlightedItems;

                if (buyCtrl == null || highlightedItems == null || highlightedItems.Count == 0)
                {
                    Log.Warn("[Poe2MarketAndMerchantEngine] In seller hideout with NPCBuyWindowUi open, but no HighlightedItems found. Leaving hideout to prevent accidental vendoring.");
                    await global::DPB2CoreBot.Humanizer.SleepRangeAsync(420, 760);
                    await LeaveSellerHideoutHumanizedAsync("MarketEngine.LeaveNoHighlight");
                    return true;
                }

                var targetItem = highlightedItems.FirstOrDefault(i => i != null && i.IsValid && !PurchasedHighlightLocalIds.Contains(i.LocalId));
                if (targetItem == null)
                {
                    Log.Warn("[Poe2MarketAndMerchantEngine] All highlighted items in seller hideout already purchased/processed. Leaving hideout to prevent accidental vendoring.");
                    await global::DPB2CoreBot.Humanizer.SleepRangeAsync(420, 760);
                    await LeaveSellerHideoutHumanizedAsync("MarketEngine.LeaveAlreadyPurchased");
                    return true;
                }

                int targetLocalId = targetItem.LocalId;
                string itemName = targetItem.FullName ?? targetItem.Name ?? "Unknown Item";

                // Build tooltip once so GetItemCost can read both the Orb price and the Gold buyer tax.
                // ViewItemsInInventory parameter 2 is `isOpened` (stops when false), so pass IsOpened!
                buyCtrl.ViewItemsInInventory((inv, item) => item != null && item.LocalId == targetLocalId, () => LokiPoe.InGameState.NPCBuyWindowUi.IsOpened);
                await global::DPB2CoreBot.Humanizer.SleepRangeAsync(240, 410);

                int goldCost = 0;
                bool canAfford = true;
                var costBreakdown = new List<KeyValuePair<string, int>>();
                string costResStr = "None";
                try
                {
                    var costRes = buyCtrl.GetItemCost(targetLocalId, out costBreakdown, out canAfford);
                    if (costRes == GetItemCostResult.NoTooltip && LokiPoe.InGameState.NPCBuyWindowUi.IsOpened)
                    {
                        // Retry hover once after letting the UI finish rendering the tooltip
                        buyCtrl.ViewItemsInInventory((inv, item) => item != null && item.LocalId == targetLocalId, () => LokiPoe.InGameState.NPCBuyWindowUi.IsOpened);
                        await global::DPB2CoreBot.Humanizer.SleepRangeAsync(320, 520);
                        costRes = buyCtrl.GetItemCost(targetLocalId, out costBreakdown, out canAfford);
                    }
                    costResStr = costRes.ToString();
                    if (costBreakdown != null)
                    {
                        foreach (var kvp in costBreakdown)
                        {
                            if (string.Equals(kvp.Key, "Gold", StringComparison.OrdinalIgnoreCase))
                                goldCost += kvp.Value;
                        }
                    }
                }
                catch (Exception cex)
                {
                    costResStr = "ERR:" + cex.Message;
                }

                int playerGold = 0;
                try { playerGold = (int)Math.Min((uint)int.MaxValue, LokiPoe.InstanceInfo.PlayerGolds); } catch { }

                string preCheckCostDesc = (costBreakdown != null && costBreakdown.Count > 0)
                    ? string.Join(", ", costBreakdown.Select(k => $"{k.Value}x {k.Key}"))
                    : "none";

                if (!canAfford)
                {
                    var activeOrdCheck = MarketBridgeService.GetActiveBuyOrder();
                    var bankCheck = AuditBankroll(settings);
                    bool canCoverFromStash = activeOrdCheck != null &&
                        costBreakdown != null && costBreakdown.Count > 0 &&
                        DoesCostMatchOrder(costBreakdown, activeOrdCheck, out _) &&
                        bankCheck.ExaltedOrbs >= activeOrdCheck.NormalizedPriceEx &&
                        playerGold - goldCost >= settings.MinGoldReserveFloor;

                    if (canCoverFromStash)
                    {
                        Log.InfoFormat("[Poe2MarketAndMerchantEngine] GetItemCost returned canAfford=false (res={0}, cost=[{1}]) for '{2}', but Stash holds {3} Ex & Gold={4}; proceeding to FastMove (anti-landmine verified).",
                            costResStr, preCheckCostDesc, itemName, bankCheck.ExaltedOrbs, playerGold);
                    }
                    else
                    {
                        Log.WarnFormat("[Poe2MarketAndMerchantEngine] Cannot afford highlighted Instant Buyout item '{0}' (res={1}, cost=[{2}], playerGold={3}, stashEx={4}). Leaving hideout.",
                            itemName, costResStr, preCheckCostDesc, playerGold, bankCheck.ExaltedOrbs);
                        MarketBridgeService.MarkActiveOrderOutcome("Rejected", $"Cannot afford '{itemName}' (cost=[{preCheckCostDesc}], res={costResStr})");
                        PurchasedHighlightLocalIds.Add(targetLocalId);
                        await LeaveSellerHideoutHumanizedAsync("MarketEngine.LeaveCannotAfford");
                        return true;
                    }
                }

                if (goldCost > 0 && playerGold - goldCost < settings.MinGoldReserveFloor)
                {
                    Log.WarnFormat("[Poe2MarketAndMerchantEngine] Blocked buyout of '{0}': Gold cost ({1}) would drop player Gold ({2}) below reserve floor ({3}). Leaving hideout.",
                        itemName, goldCost, playerGold, settings.MinGoldReserveFloor);
                    MarketBridgeService.MarkActiveOrderOutcome("Rejected", $"Gold cost ({goldCost}) breaches reserve floor ({settings.MinGoldReserveFloor})");
                    PurchasedHighlightLocalIds.Add(targetLocalId);
                    LokiPoe.InGameState.LeaveHideout();
                    await Coroutine.Sleep(800);
                    return true;
                }

                // Anti-Landmine Verification: Verify GetItemCost currency & amount match the queued MarketBuyOrder
                var activeOrder = MarketBridgeService.GetActiveBuyOrder();
                if (activeOrder != null && costBreakdown != null && costBreakdown.Count > 0)
                {
                    if (!DoesCostMatchOrder(costBreakdown, activeOrder, out string mismatchReason))
                    {
                        Log.WarnFormat("[Poe2MarketAndMerchantEngine] ANTI-LANDMINE BLOCKED buyout of '{0}': {1}. Leaving hideout.",
                            itemName, mismatchReason);
                        MarketBridgeService.MarkActiveOrderOutcome("Rejected", $"Anti-landmine: {mismatchReason}");
                        PurchasedHighlightLocalIds.Add(targetLocalId);
                        LokiPoe.InGameState.LeaveHideout();
                        await Coroutine.Sleep(800);
                        return true;
                    }
                }

                // Layer 2 In-Hideout Requirement & BiS Upgrade Verification for Equipment (skip for FlipOrders)
                bool isFlipOrder = activeOrder != null && activeOrder.IsFlipOrder;
                string slotName = string.Empty;
                Item equippedItem = null;
                bool isEquipment = !isFlipOrder && IsEquippableGearClass(targetItem.Class, out slotName, out equippedItem);
                if (isEquipment)
                {
                    if (!targetItem.FitsEquipRequirements)
                    {
                        Log.WarnFormat("[Poe2MarketAndMerchantEngine] Blocked buyout of '{0}': Item fails FitsEquipRequirements (ReqLv={1}, Str={2}, Dex={3}, Int={4}). Leaving hideout.",
                            itemName, targetItem.RequiredLevel, targetItem.RequiredStr, targetItem.RequiredDex, targetItem.RequiredInt);
                        MarketBridgeService.MarkActiveOrderOutcome("Rejected", $"Fails FitsEquipRequirements (Lv={targetItem.RequiredLevel}, Str={targetItem.RequiredStr}, Dex={targetItem.RequiredDex}, Int={targetItem.RequiredInt})");
                        PurchasedHighlightLocalIds.Add(targetLocalId);
                        LokiPoe.InGameState.LeaveHideout();
                        await Coroutine.Sleep(800);
                        return true;
                    }

                    if (!isFlipOrder)
                    {
                        bool eternalLifeAllocated = false;
                        try { eternalLifeAllocated = AutoAllocatePassivesTask.IsEternalLifeAllocated(); } catch { }

                        if (IsAtzirisDisdainBlockedByEternalLife(itemName, isFlipOrder, eternalLifeAllocated) ||
                            IsAtzirisDisdainBlockedByEternalLife(targetItem.Name, isFlipOrder, eternalLifeAllocated))
                        {
                            Log.WarnFormat("[Poe2MarketAndMerchantEngine] Blocked buyout of '{0}' (Rarity={1}): Eternal Life is not allocated. Leaving hideout.",
                                itemName, targetItem.Rarity);
                            MarketBridgeService.MarkActiveOrderOutcome("Rejected", "Blocked Atziri's Disdain: Eternal Life passive is not allocated");
                            PurchasedHighlightLocalIds.Add(targetLocalId);
                            LokiPoe.InGameState.LeaveHideout();
                            await Coroutine.Sleep(800);
                            return true;
                        }
                    }

                    if ((targetItem.Rarity == Rarity.Rare || targetItem.Rarity == Rarity.Unique) && targetItem.IsIdentified)
                    {
                        var upgradeCheck = Poe2LootTriageEngine.EvaluateUpgradeWithConstraints(targetItem, equippedItem, slotName);
                        if (!upgradeCheck.PassedAttributeFloor || !upgradeCheck.PassedSpiritConstraint || !upgradeCheck.PassedResistanceCapFloor)
                        {
                            Log.WarnFormat("[Poe2MarketAndMerchantEngine] Blocked buyout of '{0}': Violates character swap constraint ({1}). Leaving hideout.",
                                itemName, upgradeCheck.Summary);
                            MarketBridgeService.MarkActiveOrderOutcome("Rejected", $"Swap constraint: {upgradeCheck.Summary}");
                            PurchasedHighlightLocalIds.Add(targetLocalId);
                            LokiPoe.InGameState.LeaveHideout();
                            await Coroutine.Sleep(800);
                            return true;
                        }
                    }
                }

                string costDesc = costBreakdown != null && costBreakdown.Count > 0
                    ? string.Join(", ", costBreakdown.Select(c => $"{c.Value}x {c.Key}"))
                    : "Verified Price";

                Log.InfoFormat("[Poe2MarketAndMerchantEngine] Instant Buyout VERIFIED in seller's hideout: Purchasing highlighted item '{0}' (LocalId={1}, Cost=[{2}], Flip={3})!",
                    itemName, targetLocalId, costDesc, isFlipOrder);

                // Humanized inspection pause before clicking FastMove on seller's Ange window.
                await global::DPB2CoreBot.Humanizer.GaussianSleepAsync(520.0, 120.0, 340, 820);

                PurchasedHighlightLocalIds.Add(targetLocalId);
                var moveRes = buyCtrl.FastMove(targetLocalId);
                await global::DPB2CoreBot.Humanizer.GaussianSleepAsync(520.0, 110.0, 380, 780);

                bool stillHighlighted = false;
                try
                {
                    stillHighlighted = LokiPoe.InGameState.NPCBuyWindowUi.IsOpened &&
                        (LokiPoe.InGameState.NPCBuyWindowUi.HighlightedItems?.Any(i => i != null && i.IsValid && i.LocalId == targetLocalId) ?? false);
                }
                catch { }

                if (!IsInstantBuyoutFastMoveConfirmed(moveRes, stillHighlighted))
                {
                    Log.WarnFormat("[Poe2MarketAndMerchantEngine] Instant Buyout FastMove not confirmed for '{0}' (LocalId={1}, res={2}, stillHighlighted={3}). Leaving hideout without marking Completed.",
                        itemName, targetLocalId, moveRes, stillHighlighted);
                    MarketBridgeService.MarkActiveOrderOutcome("Failed", $"FastMove returned {moveRes} (stillHighlighted={stillHighlighted}) for '{itemName}'");
                    await global::DPB2CoreBot.Humanizer.SleepRangeAsync(480, 860);
                    LokiPoe.InGameState.LeaveHideout();
                    await global::DPB2CoreBot.Humanizer.SleepRangeAsync(820, 1220);
                    return true;
                }

                if (isFlipOrder)
                {
                    double targetRelistEx = activeOrder.TargetRelistPriceEx > 0
                        ? activeOrder.TargetRelistPriceEx
                        : activeOrder.NormalizedPriceEx + Math.Max(2.0, activeOrder.MinProfitEx);

                    RecordFlipPurchaseForRelist(
                        itemName,
                        targetItem.Name ?? itemName,
                        activeOrder.NormalizedPriceEx,
                        targetRelistEx,
                        activeOrder.MinProfitEx,
                        goldCost,
                        activeOrder.OrderId);

                    MarketBridgeService.RecordProfitLedgerEntry(new ProfitLedgerEntry
                    {
                        OrderId = activeOrder.OrderId,
                        Kind = "FlipBuy",
                        ItemOrPair = itemName,
                        CostEx = activeOrder.NormalizedPriceEx,
                        ExpectedRevenueEx = targetRelistEx,
                        RealizedProfitEx = 0,
                        GoldSpent = goldCost,
                        Notes = $"Bought for [{costDesc}]; queued for Ange relist at {targetRelistEx:F1} Ex"
                    });
                }

                MarketBridgeService.MarkActiveOrderOutcome("Completed", $"Purchased '{itemName}' for [{costDesc}]");
                TownVendorAndStashTask.NotifyInstantBuyoutCompleted();
                Log.Info("[Poe2MarketAndMerchantEngine] Purchase complete! Calling LeaveHideout() to return home and auto-equip/craft/stash/relist.");
                await global::DPB2CoreBot.Humanizer.GaussianSleepAsync(760.0, 150.0, 520, 1180);
                LokiPoe.InGameState.LeaveHideout();
                await global::DPB2CoreBot.Humanizer.SleepRangeAsync(900, 1300);
                return true;
            }
            catch (Exception ex)
            {
                Log.WarnFormat("[Poe2MarketAndMerchantEngine] Seller hideout buyout error: {0}. Leaving hideout to prevent accidental vendoring.", ex.Message);
                try { LokiPoe.InGameState.LeaveHideout(); } catch { }
                return true;
            }
        }

        public static bool IsAtzirisDisdainBlockedByEternalLife(string itemName, bool isFlipOrder, bool eternalLifeAllocated)
        {
            if (isFlipOrder || eternalLifeAllocated || string.IsNullOrWhiteSpace(itemName))
                return false;

            return itemName.Contains("Atziri's Disdain", StringComparison.OrdinalIgnoreCase) ||
                   itemName.Contains("Atziris Disdain", StringComparison.OrdinalIgnoreCase);
        }

        private static bool DoesCostMatchOrder(
            List<KeyValuePair<string, int>> costBreakdown,
            MarketBuyOrder order,
            out string mismatchReason)
        {
            mismatchReason = string.Empty;
            if (order == null || costBreakdown == null || costBreakdown.Count == 0)
                return true;

            var currencyCosts = costBreakdown
                .Where(k => !string.Equals(k.Key, "Gold", StringComparison.OrdinalIgnoreCase) && k.Value > 0)
                .ToList();

            if (currencyCosts.Count == 0)
                return true;

            if (order.PriceAmount <= 0 || string.IsNullOrWhiteSpace(order.PriceCurrency))
                return true;

            string expectedToken = NormalizeTradeCurrencyToken(order.PriceCurrency);
            int maxAllowedAmt = Math.Max(1, (int)Math.Ceiling(order.PriceAmount * 1.05) + 1);

            foreach (var kvp in currencyCosts)
            {
                string actualToken = NormalizeTradeCurrencyToken(kvp.Key);
                if (!string.Equals(actualToken, expectedToken, StringComparison.OrdinalIgnoreCase))
                {
                    mismatchReason = $"Expected {order.PriceAmount:0.##} {expectedToken}, got {kvp.Value} {kvp.Key}";
                    return false;
                }

                if (kvp.Value > maxAllowedAmt)
                {
                    mismatchReason = $"Expected <= {maxAllowedAmt} {expectedToken}, got {kvp.Value} {kvp.Key}";
                    return false;
                }
            }

            return true;
        }

        private static string NormalizeTradeCurrencyToken(string currency)
        {
            string c = (currency ?? string.Empty).Trim().ToLowerInvariant();
            if (c.Contains("exalt")) return "exalted";
            if (c.Contains("divine")) return "divine";
            if (c.Contains("chaos")) return "chaos";
            if (c.Contains("regal")) return "regal";
            if (c.Contains("alch")) return "alchemy";
            if (c.Contains("annul")) return "annulment";
            if (c.Contains("vaal")) return "vaal";
            if (c.Contains("chance")) return "chance";
            return c;
        }

        private static bool IsEquippableGearClass(string itemClass, out string slotName, out Item equippedItem)
        {
            slotName = string.Empty;
            equippedItem = null;
            if (string.IsNullOrWhiteSpace(itemClass))
                return false;

            try
            {
                if (itemClass.Contains("Wand", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Staff", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Bow", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Crossbow", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Mace", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Quarterstaff", StringComparison.OrdinalIgnoreCase))
                {
                    slotName = "PrimaryMainHand";
                    equippedItem = LokiPoe.InGameState.InventoryUi.InventoryControl_PrimaryMainHand?.Inventory?.Items?.FirstOrDefault();
                    return true;
                }
                if (itemClass.Contains("Sceptre", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Focus", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Shield", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Targe", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Quiver", StringComparison.OrdinalIgnoreCase))
                {
                    slotName = "PrimaryOffHand";
                    equippedItem = LokiPoe.InGameState.InventoryUi.InventoryControl_PrimaryOffHand?.Inventory?.Items?.FirstOrDefault();
                    return true;
                }
                if (itemClass.Contains("Helmet", StringComparison.OrdinalIgnoreCase))
                {
                    slotName = "Head";
                    equippedItem = LokiPoe.InGameState.InventoryUi.InventoryControl_Head?.Inventory?.Items?.FirstOrDefault();
                    return true;
                }
                if (itemClass.Contains("Body Armour", StringComparison.OrdinalIgnoreCase))
                {
                    slotName = "Chest";
                    equippedItem = LokiPoe.InGameState.InventoryUi.InventoryControl_Chest?.Inventory?.Items?.FirstOrDefault();
                    return true;
                }
                if (itemClass.Contains("Gloves", StringComparison.OrdinalIgnoreCase))
                {
                    slotName = "Gloves";
                    equippedItem = LokiPoe.InGameState.InventoryUi.InventoryControl_Gloves?.Inventory?.Items?.FirstOrDefault();
                    return true;
                }
                if (itemClass.Contains("Boots", StringComparison.OrdinalIgnoreCase))
                {
                    slotName = "Boots";
                    equippedItem = LokiPoe.InGameState.InventoryUi.InventoryControl_Boots?.Inventory?.Items?.FirstOrDefault();
                    return true;
                }
                if (itemClass.Contains("Belt", StringComparison.OrdinalIgnoreCase))
                {
                    slotName = "Belt";
                    equippedItem = LokiPoe.InGameState.InventoryUi.InventoryControl_Belt?.Inventory?.Items?.FirstOrDefault();
                    return true;
                }
                if (itemClass.Contains("Amulet", StringComparison.OrdinalIgnoreCase))
                {
                    slotName = "Neck";
                    equippedItem = LokiPoe.InGameState.InventoryUi.InventoryControl_Neck?.Inventory?.Items?.FirstOrDefault();
                    return true;
                }
                if (itemClass.Contains("Ring", StringComparison.OrdinalIgnoreCase))
                {
                    slotName = "LeftRing";
                    var left = LokiPoe.InGameState.InventoryUi.InventoryControl_LeftRing?.Inventory?.Items?.FirstOrDefault();
                    var right = LokiPoe.InGameState.InventoryUi.InventoryControl_RightRing?.Inventory?.Items?.FirstOrDefault();
                    double leftScore = left != null ? Poe2LootTriageEngine.ComputeWitchWeightedScore(left) : 0.0;
                    double rightScore = right != null ? Poe2LootTriageEngine.ComputeWitchWeightedScore(right) : 0.0;
                    if (rightScore < leftScore)
                    {
                        slotName = "RightRing";
                        equippedItem = right;
                    }
                    else
                    {
                        equippedItem = left;
                    }
                    return true;
                }
            }
            catch { }

            return false;
        }

        /// <summary>
        /// Evaluates all currently equipped gear slots, finds the weakest slots, and generates stateless GZIP-Base64
        /// Trade2 'securable' (Instant Buyout Only) search URLs pre-filtered by Character Level, Str/Dex/Int ceilings,
        /// Spirit reservation, 75% Resistance Caps, and Best-in-Slot (BiS) stat weights.
        /// Saves the output to Plugins/DPB2CoreBot/LiveMarketUpgradeLinks.json.
        /// </summary>
        public static List<SlotBiSUpgradeQuery> GenerateAndExportBiSSecurableLinks(DPB2CoreSettings settings, bool forceExport = false)
        {
            var results = new List<SlotBiSUpgradeQuery>();
            if (!LokiPoe.IsInGame || LokiPoe.Me == null)
                return results;

            if (!forceExport && _hasExportedLinksOnce && LinkExportThrottleSw.ElapsedMilliseconds < 120000)
                return results;

            LinkExportThrottleSw.Restart();
            _hasExportedLinksOnce = true;

            try
            {
                var bankroll = AuditBankroll(settings);
                int maxExBudget = Math.Max(1, bankroll.MaxSingleItemExaltBudget > 0 ? bankroll.MaxSingleItemExaltBudget : 5);
                int charLevel = Math.Max(1, LokiPoe.Me.Level);

                int totalStr = 10, totalDex = 10, totalInt = 10;
                try
                {
                    var pComp = LokiPoe.Me.Components?.PlayerComponent;
                    if (pComp != null)
                    {
                        totalStr = Math.Max(1, pComp.Strength);
                        totalDex = Math.Max(1, pComp.Dexterity);
                        totalInt = Math.Max(1, pComp.Intelligence);
                    }
                }
                catch { }

                int freeSpirit = 0;
                try
                {
                    var sp = LokiPoe.Me.Spirit;
                    freeSpirit = Math.Max(0, sp.Total - sp.Reserved);
                }
                catch { }

                var mainHandEquipped = LokiPoe.InGameState.InventoryUi.InventoryControl_PrimaryMainHand?.Inventory?.Items?.FirstOrDefault();
                bool offHandBlockedByTwoHander = mainHandEquipped != null &&
                    mainHandEquipped.IsValid &&
                    Poe2LootTriageEngine.IsOffHandBlockedByTwoHandedMainHand(mainHandEquipped.Class, "Sceptre");

                var slotsToInspect = new (string SlotName, string TradeCategory, Item Equipped)[]
                {
                    ("PrimaryMainHand", "weapon.wand", mainHandEquipped),
                    ("PrimaryOffHand", "weapon.sceptre", LokiPoe.InGameState.InventoryUi.InventoryControl_PrimaryOffHand?.Inventory?.Items?.FirstOrDefault()),
                    ("Boots", "armour.boots", LokiPoe.InGameState.InventoryUi.InventoryControl_Boots?.Inventory?.Items?.FirstOrDefault()),
                    ("Chest", "armour.chest", LokiPoe.InGameState.InventoryUi.InventoryControl_Chest?.Inventory?.Items?.FirstOrDefault()),
                    ("Head", "armour.helmet", LokiPoe.InGameState.InventoryUi.InventoryControl_Head?.Inventory?.Items?.FirstOrDefault()),
                    ("Gloves", "armour.gloves", LokiPoe.InGameState.InventoryUi.InventoryControl_Gloves?.Inventory?.Items?.FirstOrDefault()),
                    ("Neck", "accessory.amulet", LokiPoe.InGameState.InventoryUi.InventoryControl_Neck?.Inventory?.Items?.FirstOrDefault()),
                    ("Belt", "accessory.belt", LokiPoe.InGameState.InventoryUi.InventoryControl_Belt?.Inventory?.Items?.FirstOrDefault()),
                    ("LeftRing", "accessory.ring", LokiPoe.InGameState.InventoryUi.InventoryControl_LeftRing?.Inventory?.Items?.FirstOrDefault()),
                    ("RightRing", "accessory.ring", LokiPoe.InGameState.InventoryUi.InventoryControl_RightRing?.Inventory?.Items?.FirstOrDefault())
                };

                foreach (var slot in slotsToInspect)
                {
                    if (slot.SlotName == "PrimaryOffHand" && offHandBlockedByTwoHander)
                        continue;

                    var eq = slot.Equipped;
                    double eqScore = eq != null && eq.IsValid ? Poe2LootTriageEngine.ComputeWitchWeightedScore(eq) : 0.0;
                    double minTargetScore = Math.Round(eqScore + 25.0, 1);

                    // Subtract attributes granted by the currently equipped item so the replacement item never exceeds post-swap attributes
                    int eqStr = Poe2LootTriageEngine.GetStatSumMatching(eq, "Strength");
                    int eqDex = Poe2LootTriageEngine.GetStatSumMatching(eq, "Dexterity");
                    int eqInt = Poe2LootTriageEngine.GetStatSumMatching(eq, "Intelligence");

                    int maxUsableStr = Math.Max(0, totalStr - eqStr);
                    int maxUsableDex = Math.Max(0, totalDex - eqDex);
                    int maxUsableInt = Math.Max(0, totalInt - eqInt);

                    int eqSpirit = Poe2LootTriageEngine.GetStatSumMatching(eq, "Spirit");
                    int requiredMinSpirit = Math.Max(0, eqSpirit - freeSpirit);

                    int eqResist = Poe2LootTriageEngine.GetStatSumMatching(eq, "Resistance");
                    int requiredMinResist = charLevel >= 20 && eqResist > 15 ? eqResist - 10 : 0;

                    string rawJson = BuildSecurableSlotQueryJson(
                        slot.TradeCategory,
                        charLevel,
                        maxUsableStr,
                        maxUsableDex,
                        maxUsableInt,
                        maxExBudget);

                    string statelessUrl = EncodeStatelessTrade2Url(settings.ActiveTrade2League, rawJson);

                    results.Add(new SlotBiSUpgradeQuery
                    {
                        SlotName = slot.SlotName,
                        TradeCategory = slot.TradeCategory,
                        EquippedItemName = eq?.FullName ?? eq?.Name ?? "(Empty)",
                        EquippedScore = Math.Round(eqScore, 1),
                        TargetMinScore = minTargetScore,
                        MaxLevelReq = charLevel,
                        MaxStrReq = maxUsableStr,
                        MaxDexReq = maxUsableDex,
                        MaxIntReq = maxUsableInt,
                        RequiredMinSpirit = requiredMinSpirit,
                        RequiredMinTotalResist = requiredMinResist,
                        MaxExaltPrice = maxExBudget,
                        League = settings.ActiveTrade2League,
                        StatelessSecurableUrl = statelessUrl,
                        RawQueryJson = rawJson
                    });
                }

                // Order weakest slots first so the #1 priority BiS upgrade is at index 0
                results = results.OrderBy(r => r.EquippedScore).ToList();

                string outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins", "DPB2CoreBot", "LiveMarketUpgradeLinks.json");
                Directory.CreateDirectory(Path.GetDirectoryName(outPath) ?? AppDomain.CurrentDomain.BaseDirectory);
                File.WriteAllText(outPath, JsonConvert.SerializeObject(new
                {
                    GeneratedAtUtc = DateTime.UtcNow,
                    CharacterName = LokiPoe.Me.Name,
                    CharacterLevel = charLevel,
                    Bankroll = bankroll,
                    WeakestSlotsFirst = results
                }, Formatting.Indented));

                if (results.Count > 0)
                {
                    var weakest = results[0];
                    Log.InfoFormat("[Poe2MarketAndMerchantEngine] Weakest Slot: {0} ('{1}', Score={2:F1} -> Target>={3:F1}, Lv<={4}, Int<={5}, Budget<={6} Ex) | Instant Buyout URL: {7}",
                        weakest.SlotName, weakest.EquippedItemName, weakest.EquippedScore, weakest.TargetMinScore,
                        weakest.MaxLevelReq, weakest.MaxIntReq, weakest.MaxExaltPrice, weakest.StatelessSecurableUrl);
                }
            }
            catch (Exception ex)
            {
                Log.DebugFormat("[Poe2MarketAndMerchantEngine] GenerateAndExportBiSSecurableLinks error: {0}", ex.Message);
            }

            return results;
        }

        /// <summary>
        /// Builds the official Path of Exile 2 Trade2 JSON payload strictly locked to:
        /// - "status": { "option": "securable" } (Instant Buyout ONLY via Ange Merchant Tabs)
        /// - "requirements_filters": Character Level & Post-Swap Attribute (Str/Dex/Int) ceilings
        /// - "type_filters": Target equipment category & non-corrupted / equippable constraints
        /// - "trade_filters": Maximum price in Exalted Orbs within our Bankroll Safety Cap
        /// </summary>
        public static string BuildSecurableSlotQueryJson(
            string tradeCategory,
            int maxLevel,
            int maxStr,
            int maxDex,
            int maxInt,
            int maxExaltPrice)
        {
            var reqFiltersObj = new JObject();
            if (maxLevel > 0)
                reqFiltersObj["lvl"] = new JObject { ["max"] = maxLevel };

            bool isAccessory = !string.IsNullOrWhiteSpace(tradeCategory) &&
                               tradeCategory.StartsWith("accessory.", StringComparison.OrdinalIgnoreCase);
            if (!isAccessory)
            {
                if (maxStr > 0) reqFiltersObj["str"] = new JObject { ["max"] = maxStr };
                if (maxDex > 0) reqFiltersObj["dex"] = new JObject { ["max"] = maxDex };
                if (maxInt > 0) reqFiltersObj["int"] = new JObject { ["max"] = maxInt };
            }

            var filtersObj = new JObject
            {
                ["type_filters"] = new JObject
                {
                    ["filters"] = new JObject
                    {
                        ["category"] = new JObject { ["option"] = tradeCategory }
                    }
                },
                ["trade_filters"] = new JObject
                {
                    ["filters"] = new JObject
                    {
                        ["price"] = new JObject
                        {
                            ["option"] = "exalted",
                            ["max"] = Math.Max(1, maxExaltPrice)
                        }
                    }
                }
            };
            if (reqFiltersObj.Count > 0)
                filtersObj["req_filters"] = new JObject { ["filters"] = reqFiltersObj };

            var root = new JObject
            {
                ["query"] = new JObject
                {
                    ["status"] = new JObject { ["option"] = "securable" },
                    ["stats"] = new JArray
                    {
                        new JObject
                        {
                            ["type"] = "and",
                            ["filters"] = new JArray()
                        }
                    },
                    ["filters"] = filtersObj
                },
                ["sort"] = new JObject
                {
                    ["price"] = "asc"
                }
            };

            return root["query"]!.ToString(Formatting.None);
        }

        /// <summary>
        /// Compresses a Trade2 query JSON with GZIP and URL-safe Base64-encodes it into a stateless Path of Exile 2 Trade2 URL.
        /// </summary>
        public static string EncodeStatelessTrade2Url(string leagueName, string queryJson)
        {
            byte[] rawBytes = Encoding.UTF8.GetBytes(queryJson);
            using var ms = new MemoryStream();
            using (var gz = new GZipStream(ms, CompressionMode.Compress, leaveOpen: true))
            {
                gz.Write(rawBytes, 0, rawBytes.Length);
            }
            string b64 = Convert.ToBase64String(ms.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            string encodedLeague = Uri.EscapeDataString(string.IsNullOrWhiteSpace(leagueName) ? "Conquerors of Wraeclast" : leagueName);
            return $"https://www.pathofexile.com/trade2/search/poe2/{encodedLeague}/{b64}";
        }

        /// <summary>
        /// Dispatches an authenticated 'Travel to Hideout' request (POST /api/trade2/whisper { token: hideoutToken })
        /// when Autonomous HTTP Buyer mode and POESESSID are configured, causing the game client to teleport to
        /// the seller's hideout and open Ange's NPCBuyWindowUi with the target item highlighted.
        /// </summary>
        /// <summary>
        /// True when standing inside another player's Hideout for an Instant Buyout pickup.
        /// Uses both IsLeaveHideoutButtonShowing AND !IsMyHideoutArea because PoE2 does not always
        /// surface the Leave Hideout button immediately while NPCBuyWindowUi opens on zone-in.
        /// </summary>
        /// <summary>
        /// Safely closes NPCBuyWindowUi before leaving a seller's hideout, with human-paced /hideout chat fallback
        /// when PoE2 does not display the Leave Hideout button.
        /// </summary>
        private static async Task LeaveSellerHideoutHumanizedAsync(string reason)
        {
            if (LokiPoe.InGameState.NPCBuyWindowUi.IsOpened)
            {
                await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.NPCBuyWindowUi.IsOpened, 250, 1, reason);
                await global::DPB2CoreBot.Humanizer.SleepRangeAsync(260, 480);
            }

            bool left = false;
            if (LokiPoe.InGameState.IsLeaveHideoutButtonShowing)
            {
                left = LokiPoe.InGameState.LeaveHideout();
            }
            if (!left)
            {
                try
                {
                    var chatErr = LokiPoe.InGameState.ChatPanel.Chat("/hideout");
                    Log.InfoFormat("[Poe2MarketAndMerchantEngine] {0}: LeaveHideout() unavailable/false; issued /hideout fallback (result={1}).", reason, chatErr);
                }
                catch { }
            }
            await global::DPB2CoreBot.Humanizer.SleepRangeAsync(1100, 1600);
        }

        private static int _withdrawnDeadStockPendingCleanup;
        public static bool HasPendingWithdrawnDeadStockCleanup => _withdrawnDeadStockPendingCleanup > 0;
        public static void RecordWithdrawnDeadStockForCleanup() => _withdrawnDeadStockPendingCleanup++;
        public static void ClearPendingWithdrawnDeadStockCleanup() => _withdrawnDeadStockPendingCleanup = 0;

        public static bool ShouldTriggerPostAngeDeadStockCleanup(int withdrawnCount) => withdrawnCount > 0;

        public static bool ShouldTreatForeignHideoutAsSellerHideout(
            bool leaveHideoutButtonShowing,
            bool isForeignHideout,
            bool npcBuyWindowOpened,
            bool hasActiveBuyOrder,
            BotOperatingMode operatingMode)
        {
            if (npcBuyWindowOpened || hasActiveBuyOrder)
                return leaveHideoutButtonShowing || isForeignHideout;
            if (operatingMode == BotOperatingMode.PartyFollowLeader)
                return false;
            return leaveHideoutButtonShowing || isForeignHideout;
        }

        public static bool IsInSellerHideoutForInstantBuyout()
        {
            try
            {
                bool leaveBtn = LokiPoe.InGameState.IsLeaveHideoutButtonShowing;
                var area = LokiPoe.CurrentWorldArea;
                bool foreignHo = area != null && area.IsHideoutArea && !area.IsMyHideoutArea;
                bool buyOpen = LokiPoe.InGameState.NPCBuyWindowUi.IsOpened;
                var active = MarketBridgeService.GetActiveBuyOrder();
                bool hasActive = active != null &&
                                 (string.Equals(active.Status, "Teleporting", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(active.Status, "Purchasing", StringComparison.OrdinalIgnoreCase));
                return ShouldTreatForeignHideoutAsSellerHideout(
                    leaveBtn, foreignHo, buyOpen, hasActive, DPB2CoreSettings.Instance.BotOperatingMode);
            }
            catch { }
            return false;
        }

        public static bool IsInstantBuyoutWhisperThrottled
            => AutonomousTradeThrottleSw.IsRunning && AutonomousTradeThrottleSw.ElapsedMilliseconds < 15000;

        public static async Task<bool> TriggerInstantBuyoutHideoutTeleportAsync(string hideoutToken, DPB2CoreSettings settings, string poeSessIdOverride = null)
        {
            string sessId = !string.IsNullOrWhiteSpace(poeSessIdOverride) ? poeSessIdOverride : settings.Trade2PoeSessId;
            if (string.IsNullOrWhiteSpace(hideoutToken) || string.IsNullOrWhiteSpace(sessId))
                return false;

            if (IsInstantBuyoutWhisperThrottled)
                return false;

            AutonomousTradeThrottleSw.Restart();

            try
            {
                var handler = new HttpClientHandler { UseCookies = true, CookieContainer = new CookieContainer() };
                handler.CookieContainer.Add(new Uri("https://www.pathofexile.com"), new Cookie("POESESSID", sessId.Trim()));

                using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
                client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
                client.DefaultRequestHeaders.Referrer = new Uri("https://www.pathofexile.com/trade2/search/poe2/");
                string cfClearance = Environment.GetEnvironmentVariable("POE2_CF_CLEARANCE");
                if (!string.IsNullOrWhiteSpace(cfClearance))
                {
                    handler.CookieContainer.Add(new Uri("https://www.pathofexile.com"), new Cookie("cf_clearance", cfClearance.Trim()));
                }

                string payload = JsonConvert.SerializeObject(new { token = hideoutToken });
                using var content = new StringContent(payload, Encoding.UTF8, "application/json");
                using var resp = await client.PostAsync("https://www.pathofexile.com/api/trade2/whisper", content);

                if (resp.IsSuccessStatusCode)
                {
                    Log.Info("[Poe2MarketAndMerchantEngine] Successfully dispatched Instant Buyout hideout_token! Waiting for game client to zone into seller's Hideout...");
                    return true;
                }

                Log.WarnFormat("[Poe2MarketAndMerchantEngine] Trade2 hideout_token request returned HTTP {0}.", (int)resp.StatusCode);
            }
            catch (Exception ex)
            {
                Log.WarnFormat("[Poe2MarketAndMerchantEngine] TriggerInstantBuyoutHideoutTeleportAsync error: {0}", ex.Message);
            }

            return false;
        }

        /// <summary>
        /// Inspects live CurrencyExchangeUi.MarketRatios (which lists Ask orders first, then Bid orders)
        /// to identify both the Ask and Bid Blocking Orders (Stock >= blockingStockThreshold) and live spread.
        /// </summary>
        public static (bool HasLiveBook, decimal BestBlockingWantPerHave, int BlockingStock, decimal BidHavePerWant, decimal AskHavePerWant, double LiveSpreadPct, string Summary) InspectLiveMarketRatios(
            System.Collections.Generic.IReadOnlyList<LokiPoe.InGameState.CurrencyExchangeUi.MarketRatio> ratios,
            int blockingStockThreshold = 5)
        {
            if (ratios == null || ratios.Count == 0)
                return (false, 0m, 0, 0m, 0m, 0.0, "No live MarketRatios");

            var valid = ratios.Where(r => r != null && r.IWant > 0m && r.IHave > 0m).ToList();
            if (valid.Count == 0)
                return (false, 0m, 0, 0m, 0m, 0.0, "No valid MarketRatios entries");

            // MarketRatios lists Ask orders (ascending IHave/IWant) followed by Bid orders (descending IHave/IWant).
            // Split at the first IsConsolidatedStock boundary or sharp downward jump (>10% drop in IHave/IWant).
            int bidStartIdx = valid.Count;
            decimal prevHavePerWant = valid[0].IHave / valid[0].IWant;
            for (int i = 0; i < valid.Count; i++)
            {
                decimal curHavePerWant = valid[i].IHave / valid[i].IWant;
                if (i > 0 && curHavePerWant < prevHavePerWant * 0.90m)
                {
                    bidStartIdx = i;
                    break;
                }
                prevHavePerWant = curHavePerWant;
                if (valid[i].IsConsolidatedStock && i + 1 < valid.Count)
                {
                    bidStartIdx = i + 1;
                    break;
                }
            }

            var asks = valid.Take(bidStartIdx).ToList();
            var bids = valid.Skip(bidStartIdx).ToList();

            var blockingAsk = asks.FirstOrDefault(r => r.Stock >= blockingStockThreshold) ?? asks[0];
            decimal askWantPerHave = blockingAsk.IWant / blockingAsk.IHave;
            decimal askHavePerWant = blockingAsk.IHave / blockingAsk.IWant;

            decimal bidHavePerWant = 0m;
            string bidDesc = "none";
            if (bids.Count > 0)
            {
                var blockingBid = bids.FirstOrDefault(r => r.Stock >= blockingStockThreshold) ?? bids[0];
                bidHavePerWant = blockingBid.IHave / blockingBid.IWant;
                bidDesc = $"{blockingBid.IWant}:{blockingBid.IHave} (stock={blockingBid.Stock})";
            }

            double spreadPct = (bidHavePerWant > 0m && askHavePerWant > bidHavePerWant)
                ? Math.Round((double)((askHavePerWant - bidHavePerWant) / bidHavePerWant * 100m), 1)
                : 0.0;

            string summary = $"Ask={blockingAsk.IWant}:{blockingAsk.IHave} (stock={blockingAsk.Stock}), Bid={bidDesc}, Spread={spreadPct:0.0}%";
            return (true, askWantPerHave, blockingAsk.Stock, bidHavePerWant, askHavePerWant, spreadPct, summary);
        }

        /// <summary>
        /// Executes queued Maker-side Currency Arbitrage orders via Faustus / Ange CurrencyExchangeUi
        /// when safely in personal Hideout or Town (!IsLeaveHideoutButtonShowing), enforcing the Gold reserve floor.
        /// </summary>
        public static async Task<bool> HandleFaustusArbitrageAsync(DPB2CoreSettings settings)
        {
            if (!LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead || !LokiPoe.ProcessHookManager.IsEnabled)
                return false;

            if (LokiPoe.InGameState.IsLeaveHideoutButtonShowing)
                return false;

            var nextOrder = MarketBridgeService.GetNextPendingArbitrageOrder();
            if (nextOrder == null && !LokiPoe.InGameState.CurrencyExchangeUi.IsOpened)
                return false;

            if (nextOrder != null)
            {
                int playerGold = 0;
                try { playerGold = (int)Math.Min((uint)int.MaxValue, LokiPoe.InstanceInfo.PlayerGolds); } catch { }

                if (nextOrder.GoldFee > 0 && playerGold - nextOrder.GoldFee < settings.MinGoldReserveFloor)
                {
                    string reason = $"Gold ({playerGold}) - Fee ({nextOrder.GoldFee}) < Reserve ({settings.MinGoldReserveFloor})";
                    Log.WarnFormat("[Poe2MarketAndMerchantEngine] Rejected Faustus arbitrage order {0}: {1}", nextOrder.OrderId, reason);
                    MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Rejected", reason);
                    return false;
                }

                // Enforce Divine-Orb Gold-fee rule globally (both headless MarketApi and CurrencyExchangeUi fallback).
                if (!CurrencyExchangeMarketApiAdapter.ValidateGoldFeeQuoteCurrency(nextOrder.WantCurrency, nextOrder.WantQuantity, out string goldQuoteReason))
                {
                    Log.WarnFormat("[Poe2MarketAndMerchantEngine] Rejected Faustus arbitrage order {0}: {1}", nextOrder.OrderId, goldQuoteReason);
                    MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Rejected", goldQuoteReason);
                    return false;
                }

                // Prefer DPB2 0.4.6.24 headless MarketApi Currency Exchange before walking to Faustus / CurrencyExchangeUi.
                if (await CurrencyExchangeMarketApiAdapter.TryExecutePendingOrderHeadlessAsync(nextOrder, settings))
                    return true;
            }

            if (!LokiPoe.InGameState.CurrencyExchangeUi.IsOpened)
            {
                var exchangeNpc = LokiPoe.ObjectManager.Objects
                    .FirstOrDefault(o => o is Npc npc && npc.IsValid && npc.IsTargetable &&
                                         (npc.Name.Contains("Faustus", StringComparison.OrdinalIgnoreCase) ||
                                          npc.Name.Contains("Ange", StringComparison.OrdinalIgnoreCase) ||
                                          (npc.Metadata != null && (npc.Metadata.Contains("Faustus", StringComparison.OrdinalIgnoreCase) ||
                                                                    npc.Metadata.Contains("Ange", StringComparison.OrdinalIgnoreCase)))));

                if (exchangeNpc == null)
                    return false;

                if (exchangeNpc.Distance > 16f)
                {
                    PlayerMoverManager.Current?.MoveTowards(exchangeNpc.Position);
                    await Coroutine.Sleep(60);
                    return true;
                }

                Log.InfoFormat("[Poe2MarketAndMerchantEngine] Interacting with '{0}' (dist={1:F1}) to open CurrencyExchangeUi...",
                    exchangeNpc.Name, exchangeNpc.Distance);
                await Coroutines.InteractWith(exchangeNpc, false);
                await Coroutine.Sleep(500);

                if (LokiPoe.InGameState.NpcDialogUi.IsOpened)
                {
                    var dialogEntries = LokiPoe.InGameState.NpcDialogUi.DialogEntries;
                    var exchangeEntry = dialogEntries?.FirstOrDefault(d =>
                        d != null && d.IsDialogChoice && d.Text != null &&
                        (d.Text.Contains("Currency Exchange", StringComparison.OrdinalIgnoreCase) ||
                         d.Text.Contains("Exchange", StringComparison.OrdinalIgnoreCase)));

                    if (exchangeEntry != null && !string.IsNullOrWhiteSpace(exchangeEntry.Text))
                    {
                        LokiPoe.InGameState.NpcDialogUi.Converse(exchangeEntry.Text, true);
                        await Coroutine.Sleep(500);
                    }
                }

                return true;
            }

            // CurrencyExchangeUi is open!
            try
            {
                // Step 1: Retrieve any completed CurrencyExchangeUi orders first
                var existingOrders = LokiPoe.InGameState.CurrencyExchangeUi.Orders;
                if (existingOrders != null)
                {
                    foreach (var ord in existingOrders)
                    {
                        if (ord == null) continue;
                        if (ord.OrderStatus == LokiPoe.InGameState.CurrencyExchangeUi.OrderStatus.Completed)
                        {
                            string completedPairKey = $"{ord.BuyingName}<-{ord.SellingName}";
                            double fillMins = FaustusOrderPlacedAtUtc.TryRemove(completedPairKey, out DateTime placedUtc)
                                ? Math.Max(0.1, (DateTime.UtcNow - placedUtc).TotalMinutes)
                                : 5.0;
                            if (ord.BuyingQuantity > 0)
                            {
                                BotLearnerService.RecordFaustusPairOutcome(completedPairKey, filled: true, fillMins);
                                int beforeQty = ord.BuyingQuantity;
                                Log.InfoFormat("[Poe2MarketAndMerchantEngine] Retrieving {0}x '{1}' from completed CurrencyExchangeUi order.",
                                    beforeQty, ord.BuyingName);
                                ord.RetrieveBuyingCurrency(true);
                                await Coroutine.Sleep(300);
                                if (ord.BuyingQuantity >= beforeQty)
                                {
                                    Log.InfoFormat("[Poe2MarketAndMerchantEngine] Backpack appears full while retrieving '{0}' ({1} remaining); closing CurrencyExchangeUi so TownVendorAndStashTask stashes currency first.",
                                        ord.BuyingName, ord.BuyingQuantity);
                                    await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.CurrencyExchangeUi.IsOpened, 300, 1, "MarketEngine.CurrencyExchangeUiFull");
                                    return false;
                                }
                                return true;
                            }
                            if (ord.SellingQuantity > 0)
                            {
                                BotLearnerService.RecordFaustusPairOutcome(completedPairKey, filled: true, fillMins);
                                int beforeQty = ord.SellingQuantity;
                                ord.RetrieveSellingCurrency(true);
                                await Coroutine.Sleep(300);
                                if (ord.SellingQuantity >= beforeQty)
                                {
                                    Log.InfoFormat("[Poe2MarketAndMerchantEngine] Backpack appears full while retrieving '{0}' ({1} remaining); closing CurrencyExchangeUi so TownVendorAndStashTask stashes currency first.",
                                        ord.SellingName, ord.SellingQuantity);
                                    await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.CurrencyExchangeUi.IsOpened, 300, 1, "MarketEngine.CurrencyExchangeUiFull");
                                    return false;
                                }
                                return true;
                            }
                        }
                    }
                }

                // Step 2: Enforce 10-order CurrencyExchangeUi slot cap before placing a new order
                int activeOrderCount = existingOrders?.Count(o => o != null && o.OrderStatus != LokiPoe.InGameState.CurrencyExchangeUi.OrderStatus.Completed) ?? 0;
                LastKnownActiveExchangeOrderCount = activeOrderCount;
                if (nextOrder != null && activeOrderCount >= 10)
                {
                    Log.WarnFormat("[Poe2MarketAndMerchantEngine] CurrencyExchangeUi already has {0}/10 active orders; deferring '{1}'.",
                        activeOrderCount, nextOrder.OrderId);
                    await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.CurrencyExchangeUi.IsOpened, 250, 1, "MarketEngine.CurrencyExchangeUi");
                    return true;
                }

                // Step 3: Place next queued Maker-side CurrencyArbitrageOrder
                if (nextOrder != null)
                {
                    string orderPairKey = $"{nextOrder.WantCurrency}<-{nextOrder.HaveCurrency}";
                    MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Executing", "Selecting pair and quantities in CurrencyExchangeUi...");

                    var wantErr = LokiPoe.InGameState.CurrencyExchangeUi.SelectCurrencyIWant(nextOrder.WantCurrency);
                    await Coroutine.Sleep(150);
                    if (wantErr != LokiPoe.InGameState.CurrencyExchangeUi.SelectCurrencyError.None)
                    {
                        string errMsg = $"SelectCurrencyIWant('{nextOrder.WantCurrency}') failed: {wantErr}";
                        Log.WarnFormat("[Poe2MarketAndMerchantEngine] {0}", errMsg);
                        BotLearnerService.RecordFaustusPairOutcome(orderPairKey, filled: false, fillMinutes: 0.0);
                        MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Failed", errMsg);
                        return true;
                    }

                    var haveErr = LokiPoe.InGameState.CurrencyExchangeUi.SelectCurrencyIHave(nextOrder.HaveCurrency);
                    await Coroutine.Sleep(150);
                    if (haveErr != LokiPoe.InGameState.CurrencyExchangeUi.SelectCurrencyError.None)
                    {
                        string errMsg = $"SelectCurrencyIHave('{nextOrder.HaveCurrency}') failed: {haveErr}";
                        Log.WarnFormat("[Poe2MarketAndMerchantEngine] {0}", errMsg);
                        BotLearnerService.RecordFaustusPairOutcome(orderPairKey, filled: false, fillMinutes: 0.0);
                        MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Failed", errMsg);
                        return true;
                    }

                    // Inspect live CurrencyExchangeUi.MarketRatios before locking in quantities
                    var liveBook = InspectLiveMarketRatios(LokiPoe.InGameState.CurrencyExchangeUi.MarketRatios);
                    bool isTreasuryOrBulk = string.Equals(nextOrder.OrderKind, "TreasuryRotation", StringComparison.OrdinalIgnoreCase) ||
                                            string.Equals(nextOrder.OrderKind, "BulkLiquidation", StringComparison.OrdinalIgnoreCase);
                    if (liveBook.HasLiveBook && nextOrder.HaveQuantity > 0 && nextOrder.WantQuantity > 0)
                    {
                        decimal queuedWantPerHave = (decimal)nextOrder.WantQuantity / nextOrder.HaveQuantity;
                        Log.InfoFormat("[Poe2MarketAndMerchantEngine] Live MarketRatios for {0}<-{1} ({2}): {3} | Queued={4:F4}",
                            nextOrder.WantCurrency, nextOrder.HaveCurrency, nextOrder.OrderKind ?? "Arbitrage", liveBook.Summary, queuedWantPerHave);

                        if (isTreasuryOrBulk)
                        {
                            if (!TryAlignOrderQuantitiesToLiveBook(nextOrder, liveBook.BestBlockingWantPerHave, liveBook.BidHavePerWant, out string alignReason))
                            {
                                Log.WarnFormat("[Poe2MarketAndMerchantEngine] Aborting {0} {1}: {2} ({3})",
                                    nextOrder.OrderKind, nextOrder.OrderId, alignReason, liveBook.Summary);
                                BotLearnerService.RecordFaustusPairOutcome(orderPairKey, filled: false, fillMinutes: 0.0);
                                MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Rejected", $"{alignReason} ({liveBook.Summary})");
                                return true;
                            }
                            if (!string.IsNullOrEmpty(alignReason))
                            {
                                Log.InfoFormat("[Poe2MarketAndMerchantEngine] Aligned {0} {1} to live MarketRatios: {2}",
                                    nextOrder.OrderKind, nextOrder.OrderId, alignReason);
                            }
                        }
                        else if (liveBook.BestBlockingWantPerHave > 0m && queuedWantPerHave < liveBook.BestBlockingWantPerHave * 0.85m)
                        {
                            string errMsg = $"Live MarketRatio moved >15% against queued order ({queuedWantPerHave:F4} < 0.85 * {liveBook.BestBlockingWantPerHave:F4}; {liveBook.Summary})";
                            Log.WarnFormat("[Poe2MarketAndMerchantEngine] Aborting arbitrage {0}: {1}", nextOrder.OrderId, errMsg);
                            BotLearnerService.RecordFaustusPairOutcome(orderPairKey, filled: false, fillMinutes: 0.0);
                            MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Rejected", errMsg);
                            return true;
                        }
                    }

                    var qWantErr = LokiPoe.InGameState.CurrencyExchangeUi.SetQuantityIWant(nextOrder.WantQuantity);
                    await Coroutine.Sleep(120);
                    if (qWantErr != LokiPoe.InGameState.CurrencyExchangeUi.SetQuantityError.None)
                    {
                        string errMsg = $"SetQuantityIWant({nextOrder.WantQuantity}) failed: {qWantErr}";
                        Log.WarnFormat("[Poe2MarketAndMerchantEngine] {0}", errMsg);
                        BotLearnerService.RecordFaustusPairOutcome(orderPairKey, filled: false, fillMinutes: 0.0);
                        MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Failed", errMsg);
                        return true;
                    }

                    var qHaveErr = LokiPoe.InGameState.CurrencyExchangeUi.SetQuantityIHave(nextOrder.HaveQuantity);
                    await Coroutine.Sleep(120);
                    if (qHaveErr != LokiPoe.InGameState.CurrencyExchangeUi.SetQuantityError.None)
                    {
                        string errMsg = $"SetQuantityIHave({nextOrder.HaveQuantity}) failed: {qHaveErr}";
                        Log.WarnFormat("[Poe2MarketAndMerchantEngine] {0}", errMsg);
                        BotLearnerService.RecordFaustusPairOutcome(orderPairKey, filled: false, fillMinutes: 0.0);
                        MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Failed", errMsg);
                        return true;
                    }

                    bool placeRes = LokiPoe.InGameState.CurrencyExchangeUi.LockAndPlaceOrder();
                    await Coroutine.Sleep(300);

                    string pairDesc = $"{nextOrder.WantQuantity}x {nextOrder.WantCurrency} <- {nextOrder.HaveQuantity}x {nextOrder.HaveCurrency}";
                    if (!placeRes)
                    {
                        string errMsg = $"LockAndPlaceOrder() returned false for {pairDesc}";
                        Log.WarnFormat("[Poe2MarketAndMerchantEngine] {0}", errMsg);
                        BotLearnerService.RecordFaustusPairOutcome(orderPairKey, filled: false, fillMinutes: 0.0);
                        MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Failed", errMsg);
                        return true;
                    }

                    FaustusOrderPlacedAtUtc[orderPairKey] = DateTime.UtcNow;

                    bool isTreasuryOrBulkLedger =
                        string.Equals(nextOrder.OrderKind, "TreasuryRotation", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(nextOrder.OrderKind, "BulkLiquidation", StringComparison.OrdinalIgnoreCase);
                    string ledgerKind = string.IsNullOrWhiteSpace(nextOrder.OrderKind) ? "Arbitrage" : nextOrder.OrderKind;

                    MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Completed", $"Placed Maker order ({pairDesc}, result={placeRes})");
                    MarketBridgeService.RecordProfitLedgerEntry(new ProfitLedgerEntry
                    {
                        OrderId = nextOrder.OrderId,
                        Kind = ledgerKind,
                        ItemOrPair = pairDesc,
                        CostEx = 0,
                        ExpectedRevenueEx = isTreasuryOrBulkLedger ? 0.0 : nextOrder.ExpectedProfitEx,
                        RealizedProfitEx = isTreasuryOrBulkLedger ? 0.0 : nextOrder.ExpectedProfitEx,
                        GoldSpent = nextOrder.GoldFee,
                        Notes = $"Faustus CurrencyExchangeUi Maker {ledgerKind} order ({placeRes})"
                    });

                    Log.InfoFormat("[Poe2MarketAndMerchantEngine] Placed Faustus CurrencyExchangeUi Maker order: {0} (ExpectedProfit={1:F2} Ex, GoldFee={2}, Result={3})",
                        pairDesc, nextOrder.ExpectedProfitEx, nextOrder.GoldFee, placeRes);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Log.WarnFormat("[Poe2MarketAndMerchantEngine] HandleFaustusArbitrageAsync error: {0}", ex.Message);
                if (nextOrder != null)
                    MarketBridgeService.UpdateArbitrageOrderStatus(nextOrder.OrderId, "Failed", ex.Message);
            }

            // Close CurrencyExchangeUi when no more pending orders
            await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.CurrencyExchangeUi.IsOpened, 250, 1, "MarketEngine.CurrencyExchangeUi");
            return true;
        }

        private static readonly (string Want, string Have)[] DefaultLiveMarketScanPairs =
        {
            ("Chaos Orb", "Exalted Orb"),
            ("Divine Orb", "Exalted Orb"),
            ("Divine Orb", "Chaos Orb"),
            ("Orb of Annulment", "Divine Orb"),
            ("Fracturing Orb", "Divine Orb"),
            ("Orb of Annulment", "Chaos Orb"),
            ("Orb of Augmentation", "Exalted Orb"),
            ("Orb of Augmentation", "Chaos Orb")
        };

        /// <summary>
        /// Computes implied Maker round-trip spread % from forward (Want<-Have) and reverse (Have<-Want) blocking ratios.
        /// E.g., Buying 1 Chaos for 69 Ex (fwd=1/69) and Selling 1 Chaos for 36 Ex (rev=36/1) -> (69/36 - 1)*100 = +91.67%.
        /// </summary>
        public static double ComputeLiveBookSpreadPct(decimal forwardWantPerHave, decimal reverseWantPerHave)
        {
            if (forwardWantPerHave <= 0m || reverseWantPerHave <= 0m)
                return 0.0;

            decimal takerRatio = forwardWantPerHave * reverseWantPerHave;
            if (takerRatio <= 0m)
                return 0.0;

            return Math.Round((double)(((1m / takerRatio) - 1m) * 100m), 2);
        }

        /// <summary>
        /// Cycles requested currency pairs in-game via CurrencyExchangeUi, reading live MarketRatios
        /// (both forward and SwapCurrencies reverse orderbooks) to capture real-time Blocking Orders and spreads.
        /// </summary>
        public static async Task<bool> HandleLiveMarketScanAsync(DPB2CoreSettings settings)
        {
            if (!LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead || !LokiPoe.ProcessHookManager.IsEnabled)
                return false;

            if (LokiPoe.InGameState.IsLeaveHideoutButtonShowing)
                return false;

            if (!MarketBridgeService.TryConsumeLiveMarketScanRequest(out var requestedPairs))
                return false;

            if (!LokiPoe.InGameState.CurrencyExchangeUi.IsOpened)
            {
                var exchangeNpc = LokiPoe.ObjectManager.Objects
                    .FirstOrDefault(o => o is Npc npc && npc.IsValid && npc.IsTargetable &&
                                         (npc.Name.Contains("Faustus", StringComparison.OrdinalIgnoreCase) ||
                                          npc.Name.Contains("Ange", StringComparison.OrdinalIgnoreCase) ||
                                          (npc.Metadata != null && (npc.Metadata.Contains("Faustus", StringComparison.OrdinalIgnoreCase) ||
                                                                    npc.Metadata.Contains("Ange", StringComparison.OrdinalIgnoreCase)))));
                if (exchangeNpc == null)
                    return false;

                if (exchangeNpc.Distance > 16f)
                {
                    PlayerMoverManager.Current?.MoveTowards(exchangeNpc.Position);
                    await Coroutine.Sleep(60);
                    MarketBridgeService.RequestLiveMarketScan(requestedPairs);
                    return true;
                }

                await Coroutines.InteractWith(exchangeNpc, false);
                await Coroutine.Sleep(450);

                if (LokiPoe.InGameState.NpcDialogUi.IsOpened)
                {
                    var exchangeEntry = LokiPoe.InGameState.NpcDialogUi.DialogEntries?.FirstOrDefault(d =>
                        d != null && d.IsDialogChoice && d.Text != null &&
                        d.Text.Contains("Currency Exchange", StringComparison.OrdinalIgnoreCase));
                    if (exchangeEntry != null && !string.IsNullOrWhiteSpace(exchangeEntry.Text))
                    {
                        LokiPoe.InGameState.NpcDialogUi.Converse(exchangeEntry.Text, true);
                        await Coroutine.Sleep(450);
                    }
                }

                if (!LokiPoe.InGameState.CurrencyExchangeUi.IsOpened)
                {
                    MarketBridgeService.RequestLiveMarketScan(requestedPairs);
                    return true;
                }
            }

            var pairsToScan = ((requestedPairs != null && requestedPairs.Count > 0)
                ? requestedPairs.Select(p => (Want: p.WantCurrency, Have: p.HaveCurrency))
                : DefaultLiveMarketScanPairs)
                .OrderByDescending(p => BotLearnerService.ScoreFaustusPairThompson($"{p.Want}<-{p.Have}"))
                .ToList();

            var quotes = new List<LiveMarketRatioQuote>();
            try
            {
                foreach (var pair in pairsToScan)
                {
                    if (!LokiPoe.InGameState.CurrencyExchangeUi.IsOpened)
                        break;

                    // Clear/re-select cleanly so same-Have consecutive pairs (e.g. Annul/Divine -> Fracturing/Divine) refresh MarketRatios
                    var wErr = LokiPoe.InGameState.CurrencyExchangeUi.SelectCurrencyIWant(pair.Want);
                    await Coroutine.Sleep(250);
                    var hErr = LokiPoe.InGameState.CurrencyExchangeUi.SelectCurrencyIHave(pair.Have);
                    await Coroutine.Sleep(350);

                    if (wErr != LokiPoe.InGameState.CurrencyExchangeUi.SelectCurrencyError.None ||
                        hErr != LokiPoe.InGameState.CurrencyExchangeUi.SelectCurrencyError.None)
                    {
                        Log.WarnFormat("[Poe2MarketAndMerchantEngine] LiveScan skipped {0}<-{1}: WantErr={2}, HaveErr={3}",
                            pair.Want, pair.Have, wErr, hErr);
                        continue;
                    }

                    // Verify UI actually switched to the requested pair before reading MarketRatios
                    string selWant = LokiPoe.InGameState.CurrencyExchangeUi.SelectedCurrencyIWant ?? string.Empty;
                    string selHave = LokiPoe.InGameState.CurrencyExchangeUi.SelectedCurrencyIHave ?? string.Empty;
                    if (!selWant.Contains(pair.Want, StringComparison.OrdinalIgnoreCase) ||
                        !selHave.Contains(pair.Have, StringComparison.OrdinalIgnoreCase))
                    {
                        Log.WarnFormat("[Poe2MarketAndMerchantEngine] LiveScan pair mismatch (requested {0}<-{1}, UI={2}<-{3}); skipping stale read.",
                            pair.Want, pair.Have, selWant, selHave);
                        continue;
                    }

                    var fwd = InspectLiveMarketRatios(LokiPoe.InGameState.CurrencyExchangeUi.MarketRatios);
                    LokiPoe.InGameState.CurrencyExchangeUi.SwapCurrencies();
                    await Coroutine.Sleep(350);
                    var rev = InspectLiveMarketRatios(LokiPoe.InGameState.CurrencyExchangeUi.MarketRatios);

                    double spreadPct = fwd.LiveSpreadPct > 0.0
                        ? fwd.LiveSpreadPct
                        : ((fwd.HasLiveBook && rev.HasLiveBook)
                            ? ComputeLiveBookSpreadPct(fwd.BestBlockingWantPerHave, rev.BestBlockingWantPerHave)
                            : 0.0);

                    var quote = new LiveMarketRatioQuote
                    {
                        WantCurrency = pair.Want,
                        HaveCurrency = pair.Have,
                        ForwardBlockingWantPerHave = fwd.BestBlockingWantPerHave,
                        ForwardBlockingStock = fwd.BlockingStock,
                        ForwardSummary = fwd.Summary,
                        ReverseBlockingWantPerHave = rev.BestBlockingWantPerHave,
                        ReverseBlockingStock = rev.BlockingStock,
                        ReverseSummary = rev.Summary,
                        LiveSpreadPct = spreadPct,
                        CapturedAtUtc = DateTime.UtcNow
                    };
                    quotes.Add(quote);

                    Log.InfoFormat("[Poe2MarketAndMerchantEngine] LiveScan {0}<->{1}: Fwd=[{2}] | Rev=[{3}] | Spread={4:0.0}%",
                        pair.Want, pair.Have, fwd.Summary, rev.Summary, spreadPct);
                }

                MarketBridgeService.SetLiveMarketQuotes(quotes);
            }
            catch (Exception ex)
            {
                Log.WarnFormat("[Poe2MarketAndMerchantEngine] HandleLiveMarketScanAsync error: {0}", ex.Message);
            }

            await UiEscapeGuard.SafeCloseUiAsync(() => LokiPoe.InGameState.CurrencyExchangeUi.IsOpened, 250, 1, "MarketEngine.LiveScan");
            return true;
        }

        public static bool TryAlignOrderQuantitiesToLiveBook(
            CurrencyArbitrageOrder order,
            decimal bestBlockingWantPerHave,
            decimal bidHavePerWant,
            out string note)
        {
            note = string.Empty;
            if (order == null || order.HaveQuantity <= 0 || order.WantQuantity <= 0)
            {
                note = "Invalid order quantities";
                return false;
            }

            if (string.Equals(order.OrderKind, "TreasuryRotation", StringComparison.OrdinalIgnoreCase))
            {
                decimal targetHavePerWant = bidHavePerWant > 0m
                    ? bidHavePerWant
                    : (bestBlockingWantPerHave > 0m ? (1m / bestBlockingWantPerHave) : 0m);
                if (targetHavePerWant <= 0m)
                    return true;

                int alignedHave = Math.Max(1, (int)Math.Ceiling(order.WantQuantity * targetHavePerWant));
                int maxAllowedHave = (int)Math.Ceiling(order.HaveQuantity * 1.15m);
                if (alignedHave > maxAllowedHave)
                {
                    note = $"Live MarketRatio moved >15% against TreasuryRotation (need {alignedHave} > max {maxAllowedHave})";
                    return false;
                }

                if (alignedHave != order.HaveQuantity)
                {
                    note = $"HaveQuantity {order.HaveQuantity} -> {alignedHave}";
                    order.HaveQuantity = alignedHave;
                }
                return true;
            }

            if (string.Equals(order.OrderKind, "BulkLiquidation", StringComparison.OrdinalIgnoreCase))
            {
                decimal targetWantPerHave = bestBlockingWantPerHave > 0m
                    ? bestBlockingWantPerHave
                    : (bidHavePerWant > 0m ? (1m / bidHavePerWant) : 0m);
                if (targetWantPerHave <= 0m)
                    return true;

                int alignedWant = Math.Max(1, (int)Math.Floor(order.HaveQuantity * targetWantPerHave));
                int minAllowedWant = Math.Max(1, (int)Math.Floor(order.WantQuantity * 0.85m));
                if (alignedWant < minAllowedWant)
                {
                    note = $"Live MarketRatio moved >15% against BulkLiquidation (alignedWant {alignedWant} < min {minAllowedWant})";
                    return false;
                }

                if (alignedWant != order.WantQuantity)
                {
                    note = $"WantQuantity {order.WantQuantity} -> {alignedWant}";
                    order.WantQuantity = alignedWant;
                }
                return true;
            }

            return true;
        }

        private static bool IsPriorityTier3Item(Item item, MerchantPriceQuote quote)
        {
            if (quote != null)
            {
                if (quote.ListedPriceEx >= 20.0)
                    return true;
                if (string.Equals(quote.Category, "ProfitStop", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            if (item != null && TryGetFlipRelistEntry(item, out var fe) &&
                fe.OrderId != null && fe.OrderId.StartsWith("CRAFT-", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        private static List<MerchantListingCandidate> BuildMerchantListingCandidates(
            IEnumerable<Item> merchItems,
            DPB2CoreSettings settings)
        {
            var result = new List<MerchantListingCandidate>();
            if (merchItems == null)
                return result;

            int intervalMins = Math.Max(5, settings?.RepriceIntervalMinutes ?? 60);
            foreach (var mItem in merchItems)
            {
                if (mItem == null || !mItem.IsValid) continue;
                string mKey = GetCanonicalMerchantItemKey(mItem);
                double listedPriceEx = ActiveMerchantListingMeta.TryGetValue(mKey, out var metaRec) && metaRec != null
                    ? metaRec.ListedPriceEx
                    : 0.0;
                var q = ComputeMerchantPrice(mItem, settings);
                if (q != null && listedPriceEx <= 0.0)
                    listedPriceEx = q.ListedPriceEx;

                double minsUnsold = ListedItemTimestampsUtc.TryGetValue(mKey, out DateTime firstUtc)
                    ? (DateTime.UtcNow - firstUtc).TotalMinutes
                    : 0.0;
                int stage = minsUnsold >= intervalMins * 8.0 ? 4
                    : (minsUnsold >= intervalMins * 4.0 ? 3
                    : (minsUnsold >= intervalMins * 2.0 ? 2
                    : (minsUnsold >= intervalMins ? 1 : 0)));
                if (q != null && q.DecayStage > stage)
                    stage = q.DecayStage;

                result.Add(new MerchantListingCandidate
                {
                    LocalId = mItem.LocalId,
                    Key = mKey,
                    Name = mItem.FullName ?? mItem.Name ?? "Unknown",
                    ListedPriceEx = listedPriceEx,
                    DecayStage = stage,
                    MinutesUnsold = minsUnsold,
                    IsJackpotHold = q?.IsJackpotHold ?? false
                });
            }
            return result;
        }

        private static void RemoveEvictedListingState(int localId, string fpKey)
        {
            PricedMerchantItemLocalIds.Remove(localId);
            ItemRepriceStage.Remove(localId);
            if (!string.IsNullOrWhiteSpace(fpKey))
            {
                _evictedDeadStockKeys.Add(fpKey);
                ListedItemTimestampsUtc.Remove(fpKey);
                ItemRepriceStageByKey.Remove(fpKey);
                ActiveMerchantListingMeta.Remove(fpKey);
            }
            SaveListedMerchantItemsSnapshot();
        }

        public static bool IsItemBlockedAsWithdrawnDeadStock(Item item)
        {
            if (item == null || !item.IsValid)
                return false;
            try
            {
                if (_failedMerchantMoveKeys.Contains(GetStableMerchantMoveKey(item)))
                    return true;
                string canon = GetCanonicalMerchantItemKey(item);
                if (!string.IsNullOrWhiteSpace(canon) && _evictedDeadStockKeys.Contains(canon))
                    return true;
                return false;
            }
            catch
            {
                return false;
            }
        }

        private static void MarkWithdrawnItemInBackpackBlocked(string itemName, string fpKey)
        {
            try
            {
                var bpItems = LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.Inventory?.Items;
                if (bpItems == null) return;
                foreach (var bp in bpItems)
                {
                    if (bp == null || !bp.IsValid) continue;
                    string bpFp = GetCanonicalMerchantItemKey(bp);
                    if ((!string.IsNullOrWhiteSpace(fpKey) && string.Equals(bpFp, fpKey, StringComparison.OrdinalIgnoreCase)) ||
                        (!string.IsNullOrWhiteSpace(itemName) && string.Equals(bp.FullName ?? bp.Name, itemName, StringComparison.OrdinalIgnoreCase)))
                    {
                        _failedMerchantMoveKeys.Add(GetStableMerchantMoveKey(bp));
                    }
                }
            }
            catch { }
        }

        private static void EnsureListedMerchantItemsLoaded()
        {
            if (_listedMerchantItemsLoaded)
                return;

            _listedMerchantItemsLoaded = true;
            try
            {
                BotLearnerService.LoadListedMerchantState(out var timestamps, out var stages, out var activeListings);
                if (timestamps != null)
                {
                    foreach (var kvp in timestamps)
                    {
                        if (!ListedItemTimestampsUtc.ContainsKey(kvp.Key))
                            ListedItemTimestampsUtc[kvp.Key] = kvp.Value;
                    }
                }
                if (stages != null)
                {
                    foreach (var kvp in stages)
                    {
                        if (!ItemRepriceStageByKey.ContainsKey(kvp.Key))
                            ItemRepriceStageByKey[kvp.Key] = kvp.Value;
                    }
                }
                if (activeListings != null)
                {
                    foreach (var kvp in activeListings)
                    {
                        if (!ActiveMerchantListingMeta.ContainsKey(kvp.Key) && kvp.Value != null)
                        {
                            ActiveMerchantListingMeta[kvp.Key] = new ActiveMerchantListingRecord
                            {
                                Category = kvp.Value.Category,
                                UndercutPercent = kvp.Value.UndercutPercent,
                                ListedPriceEx = kvp.Value.ListedPriceEx,
                                FirstListedUtc = kvp.Value.FirstListedUtc
                            };
                        }
                    }
                }
            }
            catch { }
        }

        private static void SaveListedMerchantItemsSnapshot()
        {
            try
            {
                var entries = new Dictionary<string, ActiveMerchantListingEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var kvp in ActiveMerchantListingMeta)
                {
                    if (string.IsNullOrWhiteSpace(kvp.Key) || kvp.Value == null)
                        continue;
                    entries[kvp.Key] = new ActiveMerchantListingEntry
                    {
                        Category = kvp.Value.Category,
                        UndercutPercent = kvp.Value.UndercutPercent,
                        ListedPriceEx = kvp.Value.ListedPriceEx,
                        FirstListedUtc = kvp.Value.FirstListedUtc
                    };
                }
                BotLearnerService.SaveListedMerchantState(ListedItemTimestampsUtc, ItemRepriceStageByKey, entries);
            }
            catch { }
        }

        private static (string ScoreBucket, double BaseHeuristicEx) GetRareScoreBucketAndBaseEx(double score)
        {
            if (score >= 220.0)
                return ("220+", 10.0);
            if (score >= 175.0)
                return ("175-219", 6.0);
            return ("<175", 2.0);
        }

        private static double GetQuoteExaltValue(
            LokiPoe.InGameState.PriceCurrencyEnum currency,
            int quantity,
            double exaltsPerDivine,
            double chaosToExalt)
        {
            if (quantity <= 0)
                return 0.0;
            if (currency == LokiPoe.InGameState.PriceCurrencyEnum.DivineOrb)
                return quantity * (exaltsPerDivine > 0 ? exaltsPerDivine : 375.0);
            if (currency == LokiPoe.InGameState.PriceCurrencyEnum.ChaosOrb)
                return quantity * (chaosToExalt > 0 ? chaosToExalt : 16.5);
            return quantity;
        }
    }
}
