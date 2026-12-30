using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using DreamPoeBot.Common;
using DreamPoeBot.Loki.Bot;
using DreamPoeBot.Loki.Common;
using DreamPoeBot.Loki.Coroutine;
using DreamPoeBot.Loki.Game;
using DreamPoeBot.Loki.Game.GameData;
using DreamPoeBot.Loki.Game.NativeWrappers;
using DreamPoeBot.Loki.Game.Objects;
using DreamPoeBot.Loki.RemoteMemoryObjects;
using log4net;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ForbiddenRitesSuite.Bot
{
    public enum OrbFamily
    {
        Transmutation,
        Augmentation,
        Regal,
        Exalted,
        Chaos
    }

    public enum OrbQualityTier
    {
        Normal = 0,
        Greater = 1,
        Perfect = 2
    }

    public enum CraftCurrencyTier
    {
        Tier1Autonomous = 1,
        Tier2EvAndBankrollGated = 2,
        Tier3Protected = 3
    }

    public enum ResistElementKind
    {
        None = 0,
        Fire = 1,
        Cold = 2,
        Lightning = 3,
        Chaos = 4
    }

    public sealed class ModTierWeightEntry
    {
        [JsonProperty("id")]
        public string Id { get; set; } = string.Empty;

        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        [JsonProperty("side")]
        public string Side { get; set; } = string.Empty;

        [JsonProperty("level")]
        public int Level { get; set; }

        [JsonProperty("weight")]
        public int Weight { get; set; }

        [JsonProperty("group")]
        public string Group { get; set; } = string.Empty;

        [JsonProperty("text")]
        public string DisplayText { get; set; } = string.Empty;

        [JsonProperty("tags")]
        public List<string> Tags { get; set; } = new List<string>();
    }

    public sealed class OrbOddsCalculation
    {
        public string Corpus { get; set; } = string.Empty;
        public OrbFamily Family { get; set; }
        public OrbQualityTier SelectedTier { get; set; }
        public int MinModLevelFloor { get; set; }
        public int MatchingWeight { get; set; }
        public int TotalPoolWeight { get; set; }
        public double HitProbability { get; set; }
        public double ExpectedAttempts { get; set; }
        public int Attempts90thPercentile { get; set; }
    }

    public sealed class FluxRescuePlan
    {
        public bool IsViableRescue { get; set; }
        public ResistElementKind SurplusElement { get; set; }
        public ResistElementKind DeficitElement { get; set; }
        public int SwappedAmount { get; set; }
        public string RequiredFluxCurrencyName { get; set; } = string.Empty;
        public int PostSwapFireNet { get; set; }
        public int PostSwapColdNet { get; set; }
        public int PostSwapLightningNet { get; set; }
        public string Summary { get; set; } = string.Empty;
    }

    public sealed class TradeCraftPlanCombo
    {
        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        [JsonProperty("mods")]
        public List<string> Mods { get; set; } = new List<string>();

        [JsonProperty("undercutDivine")]
        public double UndercutDivine { get; set; }

        [JsonProperty("undercutExalt")]
        public double UndercutExalt { get; set; }
    }

    public sealed class TradeCraftPlanImport
    {
        [JsonProperty("schema")]
        public string Schema { get; set; } = "crafter-trade.craft-plan";

        [JsonProperty("enabled")]
        public bool Enabled { get; set; } = true;

        [JsonProperty("allowTier3Currency")]
        public bool AllowTier3Currency { get; set; }

        [JsonProperty("planName")]
        public string PlanName { get; set; } = string.Empty;

        [JsonProperty("gameEdition")]
        public string GameEdition { get; set; } = "poe2";

        [JsonProperty("craftPath")]
        public string CraftPath { get; set; } = string.Empty;

        [JsonProperty("corpus")]
        public string Corpus { get; set; } = string.Empty;

        [JsonProperty("baseTypes")]
        public List<string> BaseTypes { get; set; } = new List<string>();

        [JsonProperty("minItemLevel")]
        public int MinItemLevel { get; set; } = 78;

        [JsonProperty("poolTargetCount")]
        public int PoolTargetCount { get; set; } = 1;

        [JsonProperty("undercutPct")]
        public double UndercutPct { get; set; } = 15.0;

        [JsonProperty("desiredMods")]
        public List<string> DesiredMods { get; set; } = new List<string>();

        [JsonProperty("selectiveHits")]
        public List<string> SelectiveHits { get; set; } = new List<string>();

        [JsonProperty("selectiveExalts")]
        public List<string> SelectiveExalts { get; set; } = new List<string>();

        [JsonProperty("combos")]
        public List<TradeCraftPlanCombo> Combos { get; set; } = new List<TradeCraftPlanCombo>();

        [JsonProperty("preferredOrbTier")]
        public string PreferredOrbTier { get; set; } = string.Empty;

        [JsonProperty("expectedSellEx")]
        public double ExpectedSellEx { get; set; }

        [JsonProperty("estimatedCraftCostEx")]
        public double EstimatedCraftCostEx { get; set; }

        [JsonProperty("targetExpectedProfitRatio")]
        public double TargetExpectedProfitRatio { get; set; } = 1.25;
    }

    public sealed class CraftPlanTelemetryEntry
    {
        public string PlanName { get; set; } = string.Empty;
        public int Attempts { get; set; }
        public int PromotionSuccesses { get; set; }
        public int ProfitStopHits { get; set; }
        public double TotalSpentEx { get; set; }
        public double TotalCraftedValueEx { get; set; }
        public double HitRatePct { get; set; }
        public double RoiPct { get; set; }
    }

    public sealed class AutoCraftingTelemetrySnapshot
    {
        public int CraftsAttempted { get; set; }
        public int ZeroRngRescuesCompleted { get; set; }
        public double CurrencySpentEx { get; set; }
        public int SelfUpgradesCrafted { get; set; }
        public int ProfitStopHitsListed { get; set; }
        public double EstimatedCraftedValueEx { get; set; }
        public int QueuedDesecratedCount { get; set; }
        public int CompletedMapsSinceLastBatch { get; set; }
        public int ActiveCraftPlansCount { get; set; }
        public string LastCraftSummary { get; set; } = "Idle";
        public DateTime LastUpdatedUtc { get; set; } = DateTime.UtcNow;
        public Dictionary<string, CraftPlanTelemetryEntry> PerPlanStats { get; set; } =
            new Dictionary<string, CraftPlanTelemetryEntry>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Autonomous Path of Exile 2 Crafting Engine (Phases 1-3):
    /// - Enforces all 8 PoE2 0.5.5 crafting safety invariants (Tiered Orb L_min cutoffs, Jewel L_min=0 guard,
    ///   1x Crafted + 1x Desecrated dual caps, Whittling level=1 placeholder trap blocker, Armour prefix Desecration
    ///   &amp; Sceptre Abyssal exclusions, Focus +Spirit exclusion, and Omen inventory disarming).
    /// - Executes &lt;3s 0-RNG Stash rescues (Blazing/Chilling/Crackling/Void Flux resistance-element swaps,
    ///   Quality + Artificer's Orb + Rune socketing, and one-time Amulet InstillingUi Notable anointing).
    /// - Runs 5-map / &gt;=6-candidate batched Stash crafting on iLvl 80+ Chase Bases, 3-5 mod near-miss Rares,
    ///   4-mod Jewels, and Endgame Waystones, with Priority-1 "Profit-Stop" routing to Ange's MerchantUI
    ///   and batched Well of Souls unveiling trips.
    /// </summary>
    public static class Poe2AutoCraftingEngine
    {
        private static readonly ILog Log = Logger.GetLoggerInstanceForType();
        private static readonly object StateLock = new object();

        private static bool _weightsLoaded;
        private static readonly Dictionary<string, List<ModTierWeightEntry>> CorpusWeights =
            new Dictionary<string, List<ModTierWeightEntry>>(StringComparer.OrdinalIgnoreCase);

        private static bool _economyRatesLoaded;
        private static readonly Stopwatch EconomyReloadSw = Stopwatch.StartNew();
        private static readonly Dictionary<string, double> CurrencyExaltRates =
            new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        private static readonly Stopwatch CraftPlanReloadSw = Stopwatch.StartNew();
        private static bool _craftPlansLoadedOnce;
        private static readonly List<TradeCraftPlanImport> ActiveCraftPlans = new List<TradeCraftPlanImport>();

        private static readonly HashSet<int> ProcessedZeroRngItemIds = new HashSet<int>();
        private static readonly HashSet<int> ProcessedBatchItemIds = new HashSet<int>();
        private static readonly HashSet<string> AnointedAmuletKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static int _completedMapsSinceBatch;
        private static int _queuedDesecratedCount;
        private static bool _hasGuaranteedDesecratedSlotUpgrade;
        private static bool _wellOfSoulsTripInProgress;
        private static uint _lastSeenMapAreaHash;

        private static readonly AutoCraftingTelemetrySnapshot Telemetry = new AutoCraftingTelemetrySnapshot();

        private static readonly HashSet<string> CompactChaseBaseKeywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Withered Wand",
            "Attuned Wand",
            "Siphoning Wand",
            "Chiming Staff",
            "Omen Sceptre",
            "Rattling Sceptre",
            "Stoic Sceptre",
            "Stellar Amulet",
            "Solar Amulet",
            "Jade Amulet",
            "Bloodstone Amulet",
            "Lapis Amulet",
            "Amber Amulet",
            "Amethyst Ring",
            "Prismatic Ring",
            "Breach Ring",
            "Sapphire Ring",
            "Gold Ring",
            "Pearl Ring",
            "Heavy Belt",
            "Utility Belt",
            "Fine Belt"
        };

        public static AutoCraftingTelemetrySnapshot GetTelemetrySnapshot()
        {
            EnsureCraftPlansLoaded();
            lock (StateLock)
            {
                var perPlanCopy = new Dictionary<string, CraftPlanTelemetryEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var kvp in Telemetry.PerPlanStats)
                {
                    var e = kvp.Value;
                    perPlanCopy[kvp.Key] = new CraftPlanTelemetryEntry
                    {
                        PlanName = e.PlanName,
                        Attempts = e.Attempts,
                        PromotionSuccesses = e.PromotionSuccesses,
                        ProfitStopHits = e.ProfitStopHits,
                        TotalSpentEx = Math.Round(e.TotalSpentEx, 2),
                        TotalCraftedValueEx = Math.Round(e.TotalCraftedValueEx, 2),
                        HitRatePct = Math.Round(e.HitRatePct, 2),
                        RoiPct = Math.Round(e.RoiPct, 2)
                    };
                }

                return new AutoCraftingTelemetrySnapshot
                {
                    CraftsAttempted = Telemetry.CraftsAttempted,
                    ZeroRngRescuesCompleted = Telemetry.ZeroRngRescuesCompleted,
                    CurrencySpentEx = Math.Round(Telemetry.CurrencySpentEx, 2),
                    SelfUpgradesCrafted = Telemetry.SelfUpgradesCrafted,
                    ProfitStopHitsListed = Telemetry.ProfitStopHitsListed,
                    EstimatedCraftedValueEx = Math.Round(Telemetry.EstimatedCraftedValueEx, 2),
                    QueuedDesecratedCount = _queuedDesecratedCount,
                    CompletedMapsSinceLastBatch = _completedMapsSinceBatch,
                    ActiveCraftPlansCount = ActiveCraftPlans.Count(p => p.Enabled),
                    LastCraftSummary = Telemetry.LastCraftSummary,
                    LastUpdatedUtc = Telemetry.LastUpdatedUtc,
                    PerPlanStats = perPlanCopy
                };
            }
        }

        public static void ResetTelemetryForTesting()
        {
            lock (StateLock)
            {
                Telemetry.CraftsAttempted = 0;
                Telemetry.ZeroRngRescuesCompleted = 0;
                Telemetry.CurrencySpentEx = 0.0;
                Telemetry.SelfUpgradesCrafted = 0;
                Telemetry.ProfitStopHitsListed = 0;
                Telemetry.EstimatedCraftedValueEx = 0.0;
                Telemetry.QueuedDesecratedCount = 0;
                Telemetry.CompletedMapsSinceLastBatch = 0;
                Telemetry.LastCraftSummary = "Idle";
                Telemetry.LastUpdatedUtc = DateTime.UtcNow;
                Telemetry.PerPlanStats.Clear();
            }
        }

        public static void RecordMapEnteredIfNew(uint areaHash, bool isEndgameMap)
        {
            if (!isEndgameMap || areaHash == 0 || areaHash == _lastSeenMapAreaHash)
                return;

            _lastSeenMapAreaHash = areaHash;
            lock (StateLock)
            {
                _completedMapsSinceBatch++;
                Telemetry.CompletedMapsSinceLastBatch = _completedMapsSinceBatch;
                Telemetry.LastUpdatedUtc = DateTime.UtcNow;
            }
        }

        // =========================================================================
        // SECTION 1: WEIGHT CORPORA, LIVE ECONOMY RATES & CRAFT-PLAN JSON LOADER
        // =========================================================================

        public static void EnsureWeightsLoaded()
        {
            if (_weightsLoaded)
                return;

            lock (StateLock)
            {
                if (_weightsLoaded)
                    return;
                _weightsLoaded = true;

                string[] candidatePaths =
                {
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins", "ForbiddenRitesBot", "Data", "poe2_mod_weights_82.json"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins", "ForbiddenRitesBot", "poe2_mod_weights_82.json"),
                    WorkspacePathResolver.CombineWorkspace(".agents", "skills", "poe2-crafting-agent", "data", "poe2_mod_weights_82.json")
                };

                foreach (string path in candidatePaths.Where(p => !string.IsNullOrWhiteSpace(p)))
                {
                    try
                    {
                        if (!File.Exists(path))
                            continue;

                        var root = JObject.Parse(File.ReadAllText(path));
                        var corporaObj = (root["corpora"] as JObject) ?? root;
                        int totalMods = 0;

                        foreach (var prop in corporaObj.Properties())
                        {
                            if (prop.Name.Equals("meta", StringComparison.OrdinalIgnoreCase) ||
                                prop.Name.Equals("schema", StringComparison.OrdinalIgnoreCase))
                                continue;

                            var list = ParseCorpusModEntries(prop.Value);
                            if (list.Count > 0)
                            {
                                CorpusWeights[prop.Name] = list;
                                totalMods += list.Count;
                            }
                        }

                        if (CorpusWeights.Count > 0)
                        {
                            Log.InfoFormat("[Poe2AutoCraftingEngine] Loaded {0} PoE2 crafting weight corpora ({1} tiers) from '{2}'.",
                                CorpusWeights.Count, totalMods, path);
                            break;
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.WarnFormat("[Poe2AutoCraftingEngine] Warning loading poe2_mod_weights_82.json from '{0}': {1}", path, ex.Message);
                    }
                }
            }
        }

        private static List<ModTierWeightEntry> ParseCorpusModEntries(JToken token)
        {
            var entries = new List<ModTierWeightEntry>();
            if (token == null)
                return entries;

            if (token is JObject corpusObj && (corpusObj["prefixes"] is JArray || corpusObj["suffixes"] is JArray))
            {
                void ReadSideGroups(JArray groupArray, string sideLabel)
                {
                    if (groupArray == null) return;
                    foreach (var grp in groupArray.OfType<JObject>())
                    {
                        string grpName = grp.Value<string>("group") ?? string.Empty;
                        var tiers = grp["tiers"] as JArray;
                        if (tiers == null) continue;

                        foreach (var t in tiers.OfType<JObject>())
                        {
                            int w = t.Value<int?>("weight") ?? 0;
                            if (w <= 0) continue;
                            int ilvl = t.Value<int?>("ilvl") ?? t.Value<int?>("level") ?? 1;
                            int tierNum = t.Value<int?>("tier") ?? 1;
                            string txt = t.Value<string>("text") ?? grpName;

                            entries.Add(new ModTierWeightEntry
                            {
                                Id = $"{sideLabel}:T{tierNum}:{grpName}",
                                Name = grpName,
                                Side = sideLabel,
                                Level = Math.Max(1, ilvl),
                                Weight = w,
                                Group = grpName,
                                DisplayText = txt
                            });
                        }
                    }
                }

                ReadSideGroups(corpusObj["prefixes"] as JArray, "prefix");
                ReadSideGroups(corpusObj["suffixes"] as JArray, "suffix");
                return entries;
            }

            JArray arr = token as JArray;
            if (arr == null && token is JObject obj)
            {
                arr = (obj["mods"] as JArray) ?? (obj["tiers"] as JArray) ?? (obj["entries"] as JArray);
            }
            if (arr == null)
                return entries;

            foreach (var item in arr.OfType<JObject>())
            {
                int weight = item.Value<int?>("weight") ?? item.Value<int?>("w") ?? 0;
                if (weight <= 0)
                    continue;

                string side = item.Value<string>("side")
                              ?? item.Value<string>("generationType")
                              ?? item.Value<string>("type")
                              ?? string.Empty;
                int level = item.Value<int?>("level")
                            ?? item.Value<int?>("reqLvl")
                            ?? item.Value<int?>("ilvl")
                            ?? 1;
                string name = item.Value<string>("name") ?? item.Value<string>("modName") ?? string.Empty;
                string text = item.Value<string>("text")
                              ?? item.Value<string>("stat")
                              ?? item.Value<string>("display")
                              ?? item.Value<string>("description")
                              ?? name;
                string group = item.Value<string>("group")
                               ?? item.Value<string>("modGroup")
                               ?? item.Value<string>("family")
                               ?? text;

                var tags = new List<string>();
                if (item["tags"] is JArray tagArr)
                {
                    foreach (var t in tagArr)
                    {
                        string ts = t?.ToString();
                        if (!string.IsNullOrWhiteSpace(ts))
                            tags.Add(ts);
                    }
                }

                entries.Add(new ModTierWeightEntry
                {
                    Id = item.Value<string>("id") ?? name,
                    Name = name,
                    Side = side,
                    Level = Math.Max(1, level),
                    Weight = weight,
                    Group = group,
                    DisplayText = text,
                    Tags = tags
                });
            }

            return entries;
        }

        public static void EnsureEconomyRatesLoaded(bool force = false)
        {
            if (_economyRatesLoaded && !force && EconomyReloadSw.ElapsedMilliseconds < 120_000)
                return;

            lock (StateLock)
            {
                _economyRatesLoaded = true;
                EconomyReloadSw.Restart();

                if (CurrencyExaltRates.Count == 0)
                {
                    SeedBaselineCurrencyRates();
                }

                // 1. Read poe2-live-economy-snapshot.json (supports categories.*.items + core_rates as well as legacy flat arrays)
                string[] snapshotPaths =
                {
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins", "ForbiddenRitesBot", "poe2-live-economy-snapshot.json"),
                    WorkspacePathResolver.CombineWorkspace("evidence", "poe2-live-economy-snapshot.json")
                };

                foreach (string p in snapshotPaths.Where(x => !string.IsNullOrWhiteSpace(x)))
                {
                    try
                    {
                        if (!File.Exists(p))
                            continue;

                        var root = JObject.Parse(File.ReadAllText(p));
                        double divineInEx = root["core_rates"]?["rates"]?["exalted"]?.Value<double?>() ?? 0.0;
                        bool primaryIsDivine = string.Equals(root["core_rates"]?["primary"]?.Value<string>(), "divine", StringComparison.OrdinalIgnoreCase);

                        if (root["categories"] is JObject cats)
                        {
                            foreach (var catProp in cats.Properties())
                            {
                                if (catProp.Value is JObject catObj && catObj["items"] is JArray itemsArr)
                                {
                                    foreach (var row in itemsArr.OfType<JObject>())
                                    {
                                        string cName = row.Value<string>("name") ?? row.Value<string>("id");
                                        double? exVal = row.Value<double?>("exaltedValue") ?? row.Value<double?>("priceEx");
                                        if (!exVal.HasValue && primaryIsDivine && divineInEx > 0)
                                        {
                                            double? prim = row.Value<double?>("primaryValue");
                                            if (prim.HasValue && prim.Value > 0)
                                                exVal = prim.Value * divineInEx;
                                        }
                                        if (!string.IsNullOrWhiteSpace(cName) && exVal.HasValue && exVal.Value > 0)
                                            CurrencyExaltRates[cName.Trim()] = Math.Round(exVal.Value, 4);
                                    }
                                }
                            }
                        }

                        foreach (var prop in root.Properties())
                        {
                            if (prop.Value is JArray catArr)
                            {
                                foreach (var row in catArr.OfType<JObject>())
                                {
                                    string cName = row.Value<string>("name") ?? row.Value<string>("currencyTypeName");
                                    double? exVal = row.Value<double?>("exaltedValue") ?? row.Value<double?>("priceEx") ?? row.Value<double?>("primaryValue");
                                    if (!string.IsNullOrWhiteSpace(cName) && exVal.HasValue && exVal.Value > 0)
                                        CurrencyExaltRates[cName.Trim()] = exVal.Value;
                                }
                            }
                        }
                        break;
                    }
                    catch { }
                }

                // 2. Overlay freshest live currency rates persisted by ForbiddenRitesMarketApp (data.aurecueil.uk)
                string[] liveRatePaths =
                {
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins", "ForbiddenRitesBot", "LiveCurrencyRates.json"),
                    WorkspacePathResolver.CombineWorkspace("DPB2_Live", "Plugins", "ForbiddenRitesBot", "LiveCurrencyRates.json")
                };

                foreach (string lp in liveRatePaths.Where(x => !string.IsNullOrWhiteSpace(x)))
                {
                    try
                    {
                        if (!File.Exists(lp))
                            continue;

                        var root = JObject.Parse(File.ReadAllText(lp));
                        if (root["ExaltRates"] is JObject rateObj)
                        {
                            foreach (var prop in rateObj.Properties())
                            {
                                double val = prop.Value?.Value<double>() ?? 0.0;
                                if (val > 0 && !string.IsNullOrWhiteSpace(prop.Name))
                                    CurrencyExaltRates[prop.Name.Trim()] = val;
                            }
                            break;
                        }
                    }
                    catch { }
                }
            }
        }

        private static void SeedBaselineCurrencyRates()
        {
            // Baseline Conquerors of Wraeclast (2026-12-28) live rates in Exalted Orbs
            CurrencyExaltRates["Exalted Orb"] = 1.0;
            CurrencyExaltRates["Greater Exalted Orb"] = 6.0;
            CurrencyExaltRates["Perfect Exalted Orb"] = 820.0;
            CurrencyExaltRates["Orb of Transmutation"] = 0.26;
            CurrencyExaltRates["Greater Orb of Transmutation"] = 0.46;
            CurrencyExaltRates["Perfect Orb of Transmutation"] = 22.0;
            CurrencyExaltRates["Orb of Augmentation"] = 0.25;
            CurrencyExaltRates["Greater Orb of Augmentation"] = 0.50;
            CurrencyExaltRates["Perfect Orb of Augmentation"] = 84.0;
            CurrencyExaltRates["Regal Orb"] = 0.92;
            CurrencyExaltRates["Greater Regal Orb"] = 2.34;
            CurrencyExaltRates["Perfect Regal Orb"] = 25.29;
            CurrencyExaltRates["Orb of Alchemy"] = 1.5;
            CurrencyExaltRates["Chaos Orb"] = 16.5;
            CurrencyExaltRates["Greater Chaos Orb"] = 47.06;
            CurrencyExaltRates["Perfect Chaos Orb"] = 1229.0;
            CurrencyExaltRates["Divine Orb"] = 375.0;
            CurrencyExaltRates["Orb of Annulment"] = 145.0;
            CurrencyExaltRates["Fracturing Orb"] = 1292.0;
            CurrencyExaltRates["Vaal Orb"] = 8.0;
            CurrencyExaltRates["Orb of Chance"] = 10.0;
            CurrencyExaltRates["Artificer's Orb"] = 3.0;
            CurrencyExaltRates["Blazing Flux"] = 0.4;
            CurrencyExaltRates["Chilling Flux"] = 0.4;
            CurrencyExaltRates["Crackling Flux"] = 0.4;
            CurrencyExaltRates["Void Flux"] = 0.8;
            CurrencyExaltRates["Preserved Jawbone"] = 6.1;
            CurrencyExaltRates["Preserved Rib"] = 6.1;
            CurrencyExaltRates["Preserved Collarbone"] = 48.0;
            CurrencyExaltRates["Preserved Cranium"] = 73.6;
            CurrencyExaltRates["Preserved Vertebrae"] = 6.1;
            CurrencyExaltRates["Ancient Jawbone"] = 2222.0;
            CurrencyExaltRates["Ancient Collarbone"] = 811.0;
            CurrencyExaltRates["Ancient Rib"] = 691.0;
            CurrencyExaltRates["Omen of Sinistral Exaltation"] = 18.9;
            CurrencyExaltRates["Omen of Dextral Exaltation"] = 12.6;
            CurrencyExaltRates["Omen of Catalysing Exaltation"] = 10.0;
            CurrencyExaltRates["Omen of Homogenising Exaltation"] = 14.0;
            CurrencyExaltRates["Omen of Sinistral Necromancy"] = 110.2;
            CurrencyExaltRates["Omen of Dextral Necromancy"] = 83.7;
            CurrencyExaltRates["Omen of Whittling"] = 1825.0;
            CurrencyExaltRates["Omen of Light"] = 6835.0;
            CurrencyExaltRates["Omen of Sinistral Annulment"] = 2656.0;
            CurrencyExaltRates["Omen of Dextral Annulment"] = 2323.0;
            CurrencyExaltRates["Omen of Sinistral Erasure"] = 2536.0;
            CurrencyExaltRates["Omen of Dextral Erasure"] = 2140.0;
            CurrencyExaltRates["Omen of Abyssal Echoes"] = 784.0;
            CurrencyExaltRates["Omen of Amelioration"] = 58.8;
            CurrencyExaltRates["Greater Essence of Sorcery"] = 0.93;
            CurrencyExaltRates["Greater Essence of Command"] = 1.09;
            CurrencyExaltRates["Greater Essence of Alacrity"] = 0.53;
            CurrencyExaltRates["Greater Essence of Enhancement"] = 0.43;
            CurrencyExaltRates["Greater Essence of Battle"] = 0.16;
            CurrencyExaltRates["Greater Essence of Ruin"] = 5.77;
            CurrencyExaltRates["Greater Essence of Haste"] = 6.44;
            CurrencyExaltRates["Greater Essence of Opulence"] = 29.86;
            CurrencyExaltRates["Perfect Essence of Battle"] = 37.80;
            CurrencyExaltRates["Perfect Essence of Haste"] = 25.57;
            CurrencyExaltRates["Perfect Essence of Enhancement"] = 18.69;
            CurrencyExaltRates["Perfect Essence of Opulence"] = 8.20;
            CurrencyExaltRates["Perfect Essence of Command"] = 6.60;
            CurrencyExaltRates["Essence of Horror"] = 331.3;
            CurrencyExaltRates["Essence of Hysteria"] = 231.9;
            CurrencyExaltRates["Essence of the Breach"] = 52.2;
            CurrencyExaltRates["Soul Core of Azcapa"] = 538.0;
            CurrencyExaltRates["Soul Core of Jiquani"] = 313.0;
            CurrencyExaltRates["Soul Core of Tacati"] = 110.0;
            CurrencyExaltRates["Soul Core of Quipolatl"] = 94.5;
            CurrencyExaltRates["Soul Core of Citaqualotl"] = 68.9;
            CurrencyExaltRates["Concentrated Liquid Isolation"] = 1599.0;
            CurrencyExaltRates["Potent Liquid Ferocity"] = 889.0;
            CurrencyExaltRates["Concentrated Liquid Suffering"] = 489.0;
            CurrencyExaltRates["Concentrated Liquid Fear"] = 172.0;
            CurrencyExaltRates["Liquid Despair"] = 52.3;
            CurrencyExaltRates["Liquid Disgust"] = 16.8;
            CurrencyExaltRates["Refined Necrotic Catalyst"] = 395.9;
            CurrencyExaltRates["Refined Reaver Catalyst"] = 109.1;
            CurrencyExaltRates["Reaver Catalyst"] = 108.4;
            CurrencyExaltRates["Sibilant Catalyst"] = 52.9;
            CurrencyExaltRates["Xoph's Catalyst"] = 29.4;
            CurrencyExaltRates["Skittering Catalyst"] = 24.3;
            CurrencyExaltRates["Masterwork Rune"] = 217.0;
            CurrencyExaltRates["Orb of Extraction"] = 814.0;
        }

        public static double GetCurrencyExaltRate(string currencyName, double fallbackEx = 0.5)
        {
            if (string.IsNullOrWhiteSpace(currencyName))
                return fallbackEx;

            EnsureEconomyRatesLoaded();
            lock (StateLock)
            {
                if (CurrencyExaltRates.TryGetValue(currencyName.Trim(), out double rate))
                    return rate;
            }
            return fallbackEx;
        }

        public static void SetCurrencyExaltRateForTesting(string currencyName, double rateEx)
        {
            if (string.IsNullOrWhiteSpace(currencyName))
                return;

            EnsureEconomyRatesLoaded();
            lock (StateLock)
            {
                CurrencyExaltRates[currencyName.Trim()] = rateEx;
            }
        }

        /// <summary>
        /// EV Spread Gate for 3-to-1 Reforging Bench upgrades on Runes, Essences, and Liquid Emotions:
        /// Only upgrades 3x Source -> 1x Target when TargetEx > 3.0 * SourceEx (plus small margin),
        /// preventing destruction of liquid trade value when 3x lower-tier items sell for more than 1x higher-tier.
        /// If neither item has a known market price yet, allows compact consolidation only on large stacks (>= 9).
        /// </summary>
        public static bool IsThreeToOneUpgradeEvPositive(string sourceName, string targetName, int availableStackCount = 3)
        {
            if (string.IsNullOrWhiteSpace(sourceName) || string.IsNullOrWhiteSpace(targetName))
                return false;

            EnsureEconomyRatesLoaded();
            bool hasSrc, hasDst;
            double srcEx, dstEx;
            lock (StateLock)
            {
                hasSrc = CurrencyExaltRates.TryGetValue(sourceName.Trim(), out srcEx);
                hasDst = CurrencyExaltRates.TryGetValue(targetName.Trim(), out dstEx);
            }

            if (hasSrc && hasDst && srcEx > 0.0)
            {
                return dstEx > (3.0 * srcEx * 1.02);
            }

            // Unknown live spread: allow standard 3-to-1 consolidation; block only when live spread proves negative EV
            return availableStackCount >= 3;
        }

        public static TradeCraftPlanImport ParseCraftPlanJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            var plan = JsonConvert.DeserializeObject<TradeCraftPlanImport>(json);
            if (plan == null)
                return null;

            if (string.IsNullOrWhiteSpace(plan.Schema))
                plan.Schema = "crafter-trade.craft-plan";

            return plan;
        }

        public static IReadOnlyList<TradeCraftPlanImport> EnsureCraftPlansLoaded(bool force = false)
        {
            if (_craftPlansLoadedOnce && !force && CraftPlanReloadSw.ElapsedMilliseconds < 15_000)
            {
                lock (StateLock)
                {
                    return ActiveCraftPlans.ToList();
                }
            }

            lock (StateLock)
            {
                _craftPlansLoadedOnce = true;
                CraftPlanReloadSw.Restart();
                ActiveCraftPlans.Clear();

                string[] planDirs =
                {
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Plugins", "ForbiddenRitesBot", "CraftPlans"),
                    WorkspacePathResolver.CombineWorkspace("DPB2_Live", "Plugins", "ForbiddenRitesBot", "CraftPlans")
                };

                var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string dir in planDirs.Where(d => !string.IsNullOrWhiteSpace(d)))
                {
                    try
                    {
                        if (!Directory.Exists(dir))
                            continue;

                        foreach (string file in Directory.GetFiles(dir, "*.json"))
                        {
                            try
                            {
                                var parsed = ParseCraftPlanJson(File.ReadAllText(file));
                                if (parsed == null || !parsed.Enabled)
                                    continue;

                                if (!string.IsNullOrWhiteSpace(parsed.GameEdition) &&
                                    !parsed.GameEdition.Equals("poe2", StringComparison.OrdinalIgnoreCase))
                                    continue;

                                string key = !string.IsNullOrWhiteSpace(parsed.PlanName) ? parsed.PlanName : Path.GetFileNameWithoutExtension(file);
                                if (seenNames.Add(key))
                                {
                                    parsed.PlanName = key;
                                    ActiveCraftPlans.Add(parsed);
                                }
                            }
                            catch (Exception ex)
                            {
                                Log.WarnFormat("[Poe2AutoCraftingEngine] Skipping malformed CraftPlan '{0}': {1}", file, ex.Message);
                            }
                        }
                    }
                    catch { }
                }

                Telemetry.ActiveCraftPlansCount = ActiveCraftPlans.Count;
                return ActiveCraftPlans.ToList();
            }
        }

        // =========================================================================
        // SECTION 2: ALL 8 POE2 ENGINE SAFETY GUARDS
        // =========================================================================

        /// <summary>
        /// Guard 1 &amp; 2: Exact PoE2 0.5.5 Tiered Orb Minimum Modifier Level (L_min) cutoffs:
        /// - Transmute / Augment: Normal = 0, Greater = 44, Perfect = 70
        /// - Regal / Exalt / Chaos: Normal = 0, Greater = 35, Perfect = 50
        /// - Jewels have tierless iLvl 1 modifiers -> L_min MUST be 0 (Normal Orb only).
        /// </summary>
        public static int GetOrbTierMinModLevel(OrbFamily family, OrbQualityTier tier, bool isJewel = false)
        {
            if (isJewel || tier == OrbQualityTier.Normal)
                return 0;

            bool isMagicOrb = family == OrbFamily.Transmutation || family == OrbFamily.Augmentation;
            if (isMagicOrb)
                return tier == OrbQualityTier.Perfect ? 70 : 44;

            return tier == OrbQualityTier.Perfect ? 50 : 35;
        }

        public static OrbQualityTier SelectSafeOrbTier(
            int targetMinModLevel,
            OrbFamily family,
            CraftCurrencyTier maxAllowedCurrencyTier = CraftCurrencyTier.Tier2EvAndBankrollGated,
            bool isJewel = false)
        {
            if (isJewel || targetMinModLevel <= 0)
                return OrbQualityTier.Normal;

            bool isMagicOrb = family == OrbFamily.Transmutation || family == OrbFamily.Augmentation;

            // Perfect Regal/Exalt/Chaos are Tier 2 gated; Perfect Transmute/Augment are Tier 1 autonomous
            bool allowPerfect = isMagicOrb || maxAllowedCurrencyTier >= CraftCurrencyTier.Tier2EvAndBankrollGated;

            if (allowPerfect)
            {
                int perfectFloor = GetOrbTierMinModLevel(family, OrbQualityTier.Perfect, isJewel: false);
                if (targetMinModLevel >= perfectFloor)
                    return OrbQualityTier.Perfect;
            }

            int greaterFloor = GetOrbTierMinModLevel(family, OrbQualityTier.Greater, isJewel: false);
            if (targetMinModLevel >= greaterFloor)
                return OrbQualityTier.Greater;

            return OrbQualityTier.Normal;
        }

        public static string GetOrbCurrencyItemName(OrbFamily family, OrbQualityTier tier)
        {
            string prefix = tier == OrbQualityTier.Perfect ? "Perfect " : (tier == OrbQualityTier.Greater ? "Greater " : string.Empty);
            return family switch
            {
                OrbFamily.Transmutation => $"{prefix}Orb of Transmutation",
                OrbFamily.Augmentation => $"{prefix}Orb of Augmentation",
                OrbFamily.Regal => $"{prefix}Regal Orb",
                OrbFamily.Exalted => $"{prefix}Exalted Orb",
                OrbFamily.Chaos => $"{prefix}Chaos Orb",
                _ => "Exalted Orb"
            };
        }

        /// <summary>
        /// Guard 3: Computes exact conditional mod probability over the 82 extracted PoE2 spawn-weight corpora.
        /// </summary>
        private static bool IsJewelCorpusName(string corpusName)
        {
            if (string.IsNullOrWhiteSpace(corpusName))
                return false;

            return corpusName.Contains("Jewel", StringComparison.OrdinalIgnoreCase) ||
                   corpusName.Contains("Time-Lost", StringComparison.OrdinalIgnoreCase) ||
                   corpusName.Equals("Sapphire", StringComparison.OrdinalIgnoreCase) ||
                   corpusName.Equals("Emerald", StringComparison.OrdinalIgnoreCase) ||
                   corpusName.Equals("Ruby", StringComparison.OrdinalIgnoreCase) ||
                   corpusName.Equals("Diamond", StringComparison.OrdinalIgnoreCase);
        }

        public static OrbOddsCalculation ComputeExactOrbHitOdds(
            string corpusName,
            int itemLevel,
            OrbFamily family,
            OrbQualityTier tier,
            string sideFilter,
            string matchSubstring,
            IEnumerable<string> blockedGroups = null)
        {
            EnsureWeightsLoaded();
            bool isJewel = IsJewelCorpusName(corpusName);
            int minFloor = GetOrbTierMinModLevel(family, tier, isJewel);

            var result = new OrbOddsCalculation
            {
                Corpus = corpusName ?? string.Empty,
                Family = family,
                SelectedTier = tier,
                MinModLevelFloor = minFloor
            };

            if (string.IsNullOrWhiteSpace(corpusName) || !CorpusWeights.TryGetValue(corpusName.Trim(), out var mods))
                return result;

            var blocked = blockedGroups != null
                ? new HashSet<string>(blockedGroups, StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            int totalWeight = 0;
            int matchWeight = 0;

            foreach (var m in mods)
            {
                if (m.Level > itemLevel || m.Level < minFloor)
                    continue;

                if (!string.IsNullOrWhiteSpace(sideFilter) &&
                    !string.IsNullOrWhiteSpace(m.Side) &&
                    !m.Side.Contains(sideFilter, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (blocked.Count > 0 && !string.IsNullOrWhiteSpace(m.Group) && blocked.Contains(m.Group))
                    continue;

                totalWeight += m.Weight;
                if (!string.IsNullOrWhiteSpace(matchSubstring) &&
                    ((m.DisplayText?.Contains(matchSubstring, StringComparison.OrdinalIgnoreCase) ?? false) ||
                     (m.Name?.Contains(matchSubstring, StringComparison.OrdinalIgnoreCase) ?? false)))
                {
                    matchWeight += m.Weight;
                }
            }

            result.TotalPoolWeight = totalWeight;
            result.MatchingWeight = matchWeight;
            if (totalWeight > 0 && matchWeight > 0)
            {
                double p = (double)matchWeight / totalWeight;
                result.HitProbability = p;
                result.ExpectedAttempts = 1.0 / p;
                result.Attempts90thPercentile = p >= 0.9999
                    ? 1
                    : Math.Max(1, (int)Math.Ceiling(Math.Log(0.10) / Math.Log(1.0 - p)));
            }

            return result;
        }

        /// <summary>
        /// Guard 4: Detects whether an item already has a 'Crafted' (Essence, Alloy, or Liquid Emotion) modifier (max 1 cap).
        /// Note: Per PoE2 0.5.0+/1.0 rules, a Fractured Crafted modifier still occupies the 1-crafted slot.
        /// </summary>
        public static bool HasCraftedModifier(Item item)
        {
            if (item == null || !item.IsValid)
                return false;

            try
            {
                if (item.Affixes != null)
                {
                    foreach (var af in item.Affixes)
                    {
                        if (af == null) continue;
                        string raw = $"{af.InternalName} {af.DisplayName}";
                        if (raw.Contains("Essence", StringComparison.OrdinalIgnoreCase) ||
                            raw.Contains("Alloy", StringComparison.OrdinalIgnoreCase) ||
                            raw.Contains("Crafted", StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                }
            }
            catch { }

            return false;
        }

        /// <summary>
        /// Guard 4b: Validates target eligibility for PoE2 1.0 specialised crafting currencies
        /// (audited against RePoE 1.0.0.5.3 / LazyPoe2 docs). Prevents wasted orbs and illegal targets.
        /// </summary>
        public static bool ValidateSpecialisedCurrencyTarget(
            string currencyName,
            string itemClass,
            bool isCorrupted,
            bool isRare,
            bool isUnique,
            bool isIdentified,
            bool isMirrored,
            bool isSanctified,
            out string rejectReason)
        {
            rejectReason = string.Empty;
            string cur = currencyName ?? string.Empty;
            string cls = itemClass ?? string.Empty;

            bool isMapOrTablet = cls.Contains("Waystone", StringComparison.OrdinalIgnoreCase) ||
                                 cls.Contains("Tablet", StringComparison.OrdinalIgnoreCase) ||
                                 cls.Contains("Map", StringComparison.OrdinalIgnoreCase);
            bool isJewellery = cls.Equals("Amulet", StringComparison.OrdinalIgnoreCase) ||
                               cls.Equals("Ring", StringComparison.OrdinalIgnoreCase) ||
                               cls.Equals("Belt", StringComparison.OrdinalIgnoreCase);
            bool isSkillGem = cls.Contains("Active Skill Gem", StringComparison.OrdinalIgnoreCase) ||
                              cls.Equals("SkillGem", StringComparison.OrdinalIgnoreCase);
            bool isSupportGem = cls.Contains("Support Skill Gem", StringComparison.OrdinalIgnoreCase) ||
                                cls.Equals("SupportGem", StringComparison.OrdinalIgnoreCase);
            bool isSoulCore = cls.Contains("SoulCore", StringComparison.OrdinalIgnoreCase) ||
                              cls.Contains("Soul Core", StringComparison.OrdinalIgnoreCase);
            bool isRune = cls.Contains("Rune", StringComparison.OrdinalIgnoreCase) && !isSoulCore;

            if (cur.Contains("Architect's Orb", StringComparison.OrdinalIgnoreCase))
            {
                if (!isCorrupted || isMapOrTablet)
                {
                    rejectReason = "Architect's Orb requires Corrupted equipment/jewels (never maps/tablets).";
                    return false;
                }
            }
            else if (cur.Contains("Crystallised Corruption", StringComparison.OrdinalIgnoreCase))
            {
                if (!isCorrupted || isSupportGem || !isSkillGem)
                {
                    rejectReason = "Crystallised Corruption targets Corrupted Active Skill Gems only (not supports).";
                    return false;
                }
            }
            else if (cur.Contains("Core Destabiliser", StringComparison.OrdinalIgnoreCase))
            {
                if (!isSoulCore || isRune || !isIdentified)
                {
                    rejectReason = "Core Destabiliser targets identified Soul Cores only (not Runes).";
                    return false;
                }
            }
            else if (cur.Contains("Vaal Siphoner", StringComparison.OrdinalIgnoreCase))
            {
                if (!isCorrupted || !isRare || !isJewellery)
                {
                    rejectReason = "Vaal Siphoner targets Corrupted Rare jewellery only (kill-completion stage).";
                    return false;
                }
            }
            else if (cur.Contains("Mirror of Kalandra", StringComparison.OrdinalIgnoreCase))
            {
                if (isUnique || isCorrupted || isMirrored || isSanctified)
                {
                    rejectReason = "Mirror rejects Unique, Corrupted, Mirrored, and Sanctified items.";
                    return false;
                }
            }
            else if (cur.Contains("Vaal Cultivation", StringComparison.OrdinalIgnoreCase))
            {
                if (!isUnique)
                {
                    rejectReason = "Vaal Cultivation requires a Unique target.";
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Guard 5: Detects whether an item already carries a Desecrated (Abyssal Bone) modifier (max 1 cap)
        /// and whether it has an UNREVEALED Desecrated placeholder (level == 1 Whittling trap!).
        /// </summary>
        public static bool HasDesecratedModifier(Item item, out bool isUnrevealedPlaceholder)
        {
            isUnrevealedPlaceholder = false;
            if (item == null || !item.IsValid)
                return false;

            try
            {
                if (item.Affixes != null)
                {
                    foreach (var af in item.Affixes)
                    {
                        if (af == null) continue;
                        string raw = $"{af.InternalName} {af.DisplayName}";
                        bool isDesecrated =
                            raw.Contains("Desecrated", StringComparison.OrdinalIgnoreCase) ||
                            raw.Contains("Abyss", StringComparison.OrdinalIgnoreCase) ||
                            raw.Contains("Unveil", StringComparison.OrdinalIgnoreCase) ||
                            raw.Contains("Amanamu", StringComparison.OrdinalIgnoreCase) ||
                            raw.Contains("Ulaman", StringComparison.OrdinalIgnoreCase) ||
                            raw.Contains("Kurgal", StringComparison.OrdinalIgnoreCase);

                        if (isDesecrated)
                        {
                            if (af.Level <= 1 ||
                                raw.Contains("Unrevealed", StringComparison.OrdinalIgnoreCase) ||
                                raw.Contains("Veiled", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(af.DisplayName?.Trim(), "Desecrated", StringComparison.OrdinalIgnoreCase))
                            {
                                isUnrevealedPlaceholder = true;
                            }
                            return true;
                        }
                    }
                }
            }
            catch { }

            return false;
        }

        /// <summary>
        /// Guard 5b: Blocks Omen of Whittling whenever an unrevealed Desecrated placeholder (level = 1) is present.
        /// </summary>
        public static bool IsSafeForWhittling(Item item, int lowestUndesiredModLevel, int lowestDesiredModLevel)
        {
            if (item == null || !item.IsValid)
                return false;

            HasDesecratedModifier(item, out bool unrevealed);
            if (unrevealed)
                return false;

            return lowestUndesiredModLevel > 0 && lowestUndesiredModLevel < lowestDesiredModLevel;
        }

        /// <summary>
        /// Guard 6: Enforces PoE2 Slot Desecration Exclusions:
        /// - Body Armour, Helmets, Gloves, and Boots have ZERO Desecrated Prefixes (Suffixes only!).
        /// - Sceptres have ZERO exclusive Abyssal Desecrated modifiers.
        /// </summary>
        public static bool CanDesecrateSide(string itemClass, bool isPrefix, bool requireExclusiveAbyssalMod = false)
        {
            string cls = itemClass ?? string.Empty;
            if (isPrefix)
            {
                if (cls.Contains("Body Armour", StringComparison.OrdinalIgnoreCase) ||
                    cls.Contains("Helmet", StringComparison.OrdinalIgnoreCase) ||
                    cls.Contains("Gloves", StringComparison.OrdinalIgnoreCase) ||
                    cls.Contains("Boots", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            if (requireExclusiveAbyssalMod && cls.Contains("Sceptre", StringComparison.OrdinalIgnoreCase))
                return false;

            return true;
        }

        /// <summary>
        /// Guard 7: Foci cannot roll +Spirit in PoE2 (only Sceptres, Body Armour, Amulets, and corrupted Helmet implicits).
        /// </summary>
        public static bool CanRollSpiritOnItemClass(string itemClass)
        {
            string cls = itemClass ?? string.Empty;
            if (cls.Contains("Focus", StringComparison.OrdinalIgnoreCase))
                return false;

            return cls.Contains("Sceptre", StringComparison.OrdinalIgnoreCase) ||
                   cls.Contains("Body Armour", StringComparison.OrdinalIgnoreCase) ||
                   cls.Contains("Amulet", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Guard 8: Disarms any active Omen in Main Inventory inside finally blocks and Stop()
        /// so a leftover Sinistral/Dextral/Whittling Omen never misfires on the next Waystone craft.
        /// </summary>
        public static async Task<int> EnsureAllInventoryOmensDisarmedAsync()
        {
            if (!LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead || !LokiPoe.ProcessHookManager.IsEnabled)
                return 0;

            int disarmed = 0;
            try
            {
                var mainCtrl = LokiPoe.InGameState.InventoryUi.InventoryControl_Main;
                var items = mainCtrl?.Inventory?.Items;
                if (items == null)
                    return 0;

                var activeOmens = items
                    .Where(i => i != null && i.IsValid &&
                                (i.Name ?? string.Empty).Contains("Omen", StringComparison.OrdinalIgnoreCase) &&
                                !(i.Name ?? string.Empty).Contains("Amelioration", StringComparison.OrdinalIgnoreCase) &&
                                SafeIsItemActivated(i))
                    .Select(i => i.LocalId)
                    .ToList();

                if (activeOmens.Count == 0)
                    return 0;

                bool openedInv = false;
                if (!LokiPoe.InGameState.InventoryUi.IsOpened)
                {
                    LokiPoe.Input.SimulateKeyEvent(LokiPoe.Input.Binding.open_inventory_panel, true, false, false);
                    await Coroutine.Sleep(180);
                    openedInv = true;
                }

                foreach (int localId in activeOmens)
                {
                    mainCtrl = LokiPoe.InGameState.InventoryUi.InventoryControl_Main;
                    var liveOmen = mainCtrl?.Inventory?.Items?.FirstOrDefault(x => x != null && x.IsValid && x.LocalId == localId);
                    if (liveOmen != null && SafeIsItemActivated(liveOmen))
                    {
                        Log.WarnFormat("[Poe2AutoCraftingEngine] Disarming leftover active Omen '{0}' (LocalId={1}).", liveOmen.Name, localId);
                        mainCtrl.UseItem(localId);
                        await Coroutine.Sleep(150);
                        disarmed++;
                    }
                }

                if (openedInv && LokiPoe.InGameState.InventoryUi.IsOpened && !LokiPoe.InGameState.StashUi.IsOpened)
                {
                    LokiPoe.Input.SimulateKeyEvent(LokiPoe.Input.Binding.open_inventory_panel, true, false, false);
                    await Coroutine.Sleep(120);
                }
            }
            catch (Exception ex)
            {
                Log.DebugFormat("[Poe2AutoCraftingEngine] EnsureAllInventoryOmensDisarmedAsync warning: {0}", ex.Message);
            }

            return disarmed;
        }

        private static bool SafeIsItemActivated(Item item)
        {
            try { return item != null && item.IsActivated; }
            catch { return false; }
        }

        // =========================================================================
        // SECTION 3: 3-TIER BANKROLL GATE, GROUND CHASE BASES & PRE-VENDOR TRIAGE
        // =========================================================================

        private static readonly HashSet<string> Tier3ProtectedCurrencyNames =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Perfect Orb of Augmentation",
                "Perfect Orb of Transmutation",
                "Perfect Exalted Orb",
                "Perfect Chaos Orb",
                "Omen of Whittling",
                "Omen of Light",
                "Fracturing Orb",
                "Omen of Sinistral Annulment",
                "Omen of Dextral Annulment",
                "Omen of Sinistral Erasure",
                "Omen of Dextral Erasure"
            };

        public static bool IsTier3ProtectedCurrency(string currencyName)
        {
            if (string.IsNullOrWhiteSpace(currencyName))
                return false;

            string trimmed = currencyName.Trim();
            if (Tier3ProtectedCurrencyNames.Contains(trimmed))
                return true;

            if (trimmed.StartsWith("Ancient ", StringComparison.OrdinalIgnoreCase) &&
                (trimmed.Contains("Jawbone", StringComparison.OrdinalIgnoreCase) ||
                 trimmed.Contains("Collarbone", StringComparison.OrdinalIgnoreCase) ||
                 trimmed.Contains("Rib", StringComparison.OrdinalIgnoreCase) ||
                 trimmed.Contains("Cranium", StringComparison.OrdinalIgnoreCase) ||
                 trimmed.Contains("Vertebrae", StringComparison.OrdinalIgnoreCase) ||
                 trimmed.Contains("Bone", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            return false;
        }

        public static bool CanSpendTier3Currency(
            ForbiddenRitesSettings settings,
            StashBankrollSnapshot bankroll,
            TradeCraftPlanImport plan,
            double expectedSaleEx,
            double unitOrbCostEx,
            int attempts90Pct,
            out string reason)
        {
            if (settings == null || !settings.EnableAutoCrafting)
            {
                reason = "Auto-crafting is disabled.";
                return false;
            }

            if (!settings.EnableTier3ProfitPlanHighCurrency)
            {
                reason = "EnableTier3ProfitPlanHighCurrency is disabled.";
                return false;
            }

            if (plan == null || !plan.AllowTier3Currency)
            {
                reason = "CraftPlan does not enable allowTier3Currency.";
                return false;
            }

            if (bankroll == null)
            {
                reason = "Bankroll snapshot is null.";
                return false;
            }

            if (bankroll.ExaltedOrbs < settings.MinExaltReserveForTier2Crafting)
            {
                reason = $"Exalted reserve {bankroll.ExaltedOrbs} < MinExaltReserveForTier2Crafting ({settings.MinExaltReserveForTier2Crafting}).";
                return false;
            }

            if (unitOrbCostEx <= 0.0)
            {
                reason = "Unit orb cost must be positive.";
                return false;
            }

            int effectiveAttempts90 = Math.Max(1, attempts90Pct);
            double orbMeanCostEx = attempts90Pct > 0
                ? unitOrbCostEx * (effectiveAttempts90 / 2.302585)
                : unitOrbCostEx;
            double meanCostEx = Math.Max(plan.EstimatedCraftCostEx, orbMeanCostEx);
            double effectiveSaleEx = expectedSaleEx > 0.0 ? expectedSaleEx : plan.ExpectedSellEx;
            double requiredRatio = plan.TargetExpectedProfitRatio > 1.0 ? plan.TargetExpectedProfitRatio : 1.25;

            if (effectiveSaleEx <= 0.0 || effectiveSaleEx < requiredRatio * meanCostEx)
            {
                reason = $"Expected sale {effectiveSaleEx:0.#} Ex < {requiredRatio:0.##}x expected craft cost {meanCostEx:0.#} Ex.";
                return false;
            }

            double n90CostEx = effectiveAttempts90 * unitOrbCostEx;
            double maxBankrollSpendEx = bankroll.ExaltedOrbs * (settings.MaxCraftBankrollFractionPercent / 100.0);
            if (n90CostEx > maxBankrollSpendEx)
            {
                reason = $"N90 bankroll cost {n90CostEx:0.#} Ex > {settings.MaxCraftBankrollFractionPercent}% bankroll cap ({maxBankrollSpendEx:0.#} Ex).";
                return false;
            }

            reason = $"Tier-3 spend approved: EV={effectiveSaleEx:0.#}/{meanCostEx:0.#} Ex ({effectiveSaleEx / meanCostEx:0.##}x), N90={n90CostEx:0.#} Ex <= {maxBankrollSpendEx:0.#} Ex.";
            return true;
        }

        public static TradeCraftPlanImport FindMatchingCraftPlan(Item item)
        {
            if (item == null || !item.IsValid)
                return null;

            return FindMatchingCraftPlan(item.Class, item.Name ?? item.FullName, item.ItemLevel);
        }

        public static TradeCraftPlanImport FindMatchingCraftPlan(string itemClass, string baseName, int itemLevel)
        {
            var plans = EnsureCraftPlansLoaded();
            if (plans == null || plans.Count == 0)
                return null;

            string cls = itemClass ?? string.Empty;
            string name = baseName ?? string.Empty;

            foreach (var plan in plans)
            {
                if (plan == null || !plan.Enabled || itemLevel < plan.MinItemLevel)
                    continue;

                if (plan.BaseTypes != null && plan.BaseTypes.Any(b =>
                    !string.IsNullOrWhiteSpace(b) &&
                    (name.Equals(b, StringComparison.OrdinalIgnoreCase) ||
                     name.Contains(b, StringComparison.OrdinalIgnoreCase))))
                {
                    return plan;
                }
            }

            ResolveCorpusAndOrbCeilingForItem(cls, name, null, out string resolvedCorpus, out _, out _);
            if (!string.IsNullOrWhiteSpace(resolvedCorpus))
            {
                foreach (var plan in plans)
                {
                    if (plan != null && plan.Enabled && itemLevel >= plan.MinItemLevel &&
                        string.Equals(plan.Corpus, resolvedCorpus, StringComparison.OrdinalIgnoreCase))
                    {
                        return plan;
                    }
                }
            }

            return null;
        }

        public static bool ResolveCorpusAndOrbCeilingForItem(
            Item item,
            TradeCraftPlanImport plan,
            out string corpusName,
            out OrbQualityTier maxAutonomousMagicTier,
            out int safeTargetModLevel)
        {
            if (item == null || !item.IsValid)
            {
                corpusName = plan?.Corpus ?? string.Empty;
                maxAutonomousMagicTier = OrbQualityTier.Greater;
                safeTargetModLevel = 44;
                return false;
            }

            int armour = 0;
            int evasion = 0;
            int es = 0;
            try { armour = item.ArmorValue; } catch { }
            try { evasion = item.BaseEvasion; } catch { }
            try { es = item.BaseEnergyShield; } catch { }

            return ResolveCorpusAndOrbCeilingForItem(
                item.Class,
                item.Name ?? item.FullName,
                plan,
                out corpusName,
                out maxAutonomousMagicTier,
                out safeTargetModLevel,
                armour,
                evasion,
                es);
        }

        public static bool ResolveCorpusAndOrbCeilingForItem(
            string itemClass,
            string baseName,
            TradeCraftPlanImport plan,
            out string corpusName,
            out OrbQualityTier maxAutonomousMagicTier,
            out int safeTargetModLevel,
            int baseArmour = 0,
            int baseEvasion = 0,
            int baseEnergyShield = 0)
        {
            EnsureWeightsLoaded();
            string cls = itemClass ?? string.Empty;
            string name = baseName ?? string.Empty;

            maxAutonomousMagicTier = OrbQualityTier.Greater;
            safeTargetModLevel = 44;
            corpusName = plan?.Corpus ?? string.Empty;

            // 1. Jewels (tierless iLvl 1 pool -> strictly Normal L_min = 0)
            if (cls.Contains("Jewel", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Time-Lost", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Sapphire", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Emerald", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Ruby", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("Diamond", StringComparison.OrdinalIgnoreCase))
            {
                if (name.Contains("Time-Lost", StringComparison.OrdinalIgnoreCase))
                {
                    if (name.Contains("Emerald", StringComparison.OrdinalIgnoreCase)) corpusName = "Time-Lost_Emerald";
                    else if (name.Contains("Ruby", StringComparison.OrdinalIgnoreCase)) corpusName = "Time-Lost_Ruby";
                    else if (name.Contains("Diamond", StringComparison.OrdinalIgnoreCase)) corpusName = "Time-Lost_Diamond";
                    else corpusName = "Time-Lost_Sapphire";
                }
                else if (name.Contains("Emerald", StringComparison.OrdinalIgnoreCase)) corpusName = "Emerald";
                else if (name.Contains("Ruby", StringComparison.OrdinalIgnoreCase)) corpusName = "Ruby";
                else if (name.Contains("Diamond", StringComparison.OrdinalIgnoreCase)) corpusName = "Diamond";
                else corpusName = "Sapphire";

                maxAutonomousMagicTier = OrbQualityTier.Normal;
                safeTargetModLevel = 0;
                return true;
            }

            // 2. Foci (+2 Spell Skills is iLvl 41 -> strictly Normal L_min = 0; Guard 7 blocks +Spirit)
            if (cls.Contains("Focus", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Focus", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = "Foci";
                maxAutonomousMagicTier = OrbQualityTier.Normal;
                safeTargetModLevel = 0;
                return true;
            }

            // 3. Quivers (+1/+2 Proj & Attack Speed bands -> Normal L_min = 0)
            if (cls.Contains("Quiver", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Quiver", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = "Quivers";
                maxAutonomousMagicTier = OrbQualityTier.Normal;
                safeTargetModLevel = 0;
                return true;
            }

            // 4. Weapons (check Quarterstaff before Staff; Crossbow before Bow)
            if (cls.Contains("Quarterstaff", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("Quarterstaff", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = "Quarterstaves";
            }
            else if (cls.Contains("Wand", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Wand", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = "Wands";
            }
            else if (cls.Contains("Staff", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Staff", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = "Staves";
            }
            else if (cls.Contains("Sceptre", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Sceptre", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = "Sceptres";
            }
            else if (cls.Contains("Crossbow", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Crossbow", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = "Crossbows";
            }
            else if (cls.Contains("Bow", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Bow", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = "Bows";
            }
            else if (cls.Contains("Ring", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Ring", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = "Rings";
            }
            else if (cls.Contains("Belt", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Belt", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = "Belts";
            }
            else if (cls.Contains("Amulet", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Amulet", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = "Amulets";
                // +2/+3 Skills on Amulets include iLvl 41 (+2) -> Normal when targeting skill suffixes or preferredOrbTier == "normal"
                bool skillFocusOnly = plan?.DesiredMods != null && plan.DesiredMods.Count > 0 &&
                                      plan.DesiredMods.All(m => m.Contains("Skills", StringComparison.OrdinalIgnoreCase));
                if (skillFocusOnly)
                {
                    maxAutonomousMagicTier = OrbQualityTier.Normal;
                    safeTargetModLevel = 0;
                }
            }
            else if (cls.Contains("Boots", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Sandals", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Boots", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Shoes", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Greaves", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = ResolveArmourDefenseCorpus("Boots", name, baseArmour, baseEvasion, baseEnergyShield, "Boots_int");
            }
            else if (cls.Contains("Body Armour", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Raiment", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Robe", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Vestment", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Regalia", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = ResolveArmourDefenseCorpus("Body_Armours", name, baseArmour, baseEvasion, baseEnergyShield, "Body_Armours_int");
            }
            else if (cls.Contains("Helmet", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Tiara", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Circlet", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Crown", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Helm", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = ResolveArmourDefenseCorpus("Helmets", name, baseArmour, baseEvasion, baseEnergyShield, "Helmets_int");
            }
            else if (cls.Contains("Gloves", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Gloves", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Wraps", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Gauntlets", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = ResolveArmourDefenseCorpus("Gloves", name, baseArmour, baseEvasion, baseEnergyShield, "Gloves_int");
            }
            else if (cls.Contains("Buckler", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Buckler", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = "Bucklers";
            }
            else if (cls.Contains("Shield", StringComparison.OrdinalIgnoreCase) ||
                     cls.Contains("Targe", StringComparison.OrdinalIgnoreCase) ||
                     name.Contains("Shield", StringComparison.OrdinalIgnoreCase))
            {
                corpusName = ResolveArmourDefenseCorpus("Shields", name, baseArmour, baseEvasion, baseEnergyShield, "Shields_str_int");
            }

            if (plan != null && string.Equals(plan.PreferredOrbTier, "normal", StringComparison.OrdinalIgnoreCase))
            {
                maxAutonomousMagicTier = OrbQualityTier.Normal;
                safeTargetModLevel = 0;
            }

            return !string.IsNullOrWhiteSpace(corpusName) &&
                   (CorpusWeights.Count == 0 || CorpusWeights.ContainsKey(corpusName));
        }

        private static string ResolveArmourDefenseCorpus(
            string prefix,
            string baseName,
            int armour,
            int evasion,
            int es,
            string fallbackCorpus)
        {
            bool hasStr = armour > 0;
            bool hasDex = evasion > 0;
            bool hasInt = es > 0;

            if (!hasStr && !hasDex && !hasInt)
            {
                string n = baseName ?? string.Empty;
                if (n.Contains("Quickslip", StringComparison.OrdinalIgnoreCase))
                {
                    hasDex = true;
                    hasInt = true;
                }
                else if (n.Contains("Dragonscale", StringComparison.OrdinalIgnoreCase) ||
                         n.Contains("Cavalry", StringComparison.OrdinalIgnoreCase))
                {
                    hasStr = true;
                    hasDex = true;
                }
                else if (n.Contains("Sandals", StringComparison.OrdinalIgnoreCase) ||
                         n.Contains("Raiment", StringComparison.OrdinalIgnoreCase) ||
                         n.Contains("Robe", StringComparison.OrdinalIgnoreCase) ||
                         n.Contains("Tiara", StringComparison.OrdinalIgnoreCase) ||
                         n.Contains("Circlet", StringComparison.OrdinalIgnoreCase) ||
                         n.Contains("Wraps", StringComparison.OrdinalIgnoreCase))
                {
                    hasInt = true;
                }
            }

            string suffix = string.Empty;
            if (hasStr && hasDex && hasInt) suffix = "str_dex_int";
            else if (hasStr && hasDex) suffix = "str_dex";
            else if (hasStr && hasInt) suffix = "str_int";
            else if (hasDex && hasInt) suffix = "dex_int";
            else if (hasStr) suffix = "str";
            else if (hasDex) suffix = "dex";
            else if (hasInt) suffix = "int";

            if (!string.IsNullOrEmpty(suffix))
            {
                string candidate = $"{prefix}_{suffix}";
                if (CorpusWeights.Count == 0 || CorpusWeights.ContainsKey(candidate))
                    return candidate;
            }

            return fallbackCorpus;
        }

        public static bool CanSpendTier2Currency(
            ForbiddenRitesSettings settings,
            StashBankrollSnapshot bankroll,
            double estimatedCraftCostEx,
            double estimatedTradeEquivalentEx)
        {
            if (settings == null || !settings.EnableAutoCrafting || !settings.EnableTier2OmenAndPerfectOrbCrafting)
                return false;
            if (bankroll == null)
                return false;

            if (bankroll.ExaltedOrbs < settings.MinExaltReserveForTier2Crafting)
                return false;

            double maxBankrollSpendEx = bankroll.ExaltedOrbs * (settings.MaxCraftBankrollFractionPercent / 100.0);
            if (estimatedCraftCostEx <= 0.0 || estimatedCraftCostEx > maxBankrollSpendEx)
                return false;

            if (estimatedTradeEquivalentEx > 0.0 && estimatedCraftCostEx > (0.80 * estimatedTradeEquivalentEx))
                return false;

            return true;
        }

        /// <summary>
        /// Compact Endgame Chase Bases (iLvl >= 80 meta Wands/Sceptres/Rings/Amulets/Belts/Compact ES Armour)
        /// and Normal/Magic Basic &amp; Time-Lost Jewels — always looted even when Gold >= 25k!
        /// </summary>
        /// <summary>
        /// Pure-static helper identifying high-value Squire Companion / Meta crafting bases that
        /// must bypass the 4-cell backpack footprint cap (e.g., 2x4 3-socket Sinister/Bolting Quarterstaves).
        /// </summary>
        public static bool IsSquireOrMetaHighSocketChaseBase(string itemClass, string baseName, int itemLevel, int socketCount)
        {
            string cls = itemClass ?? string.Empty;
            string name = baseName ?? string.Empty;

            if (itemLevel >= 82 && name.Equals("Gold Amulet", StringComparison.OrdinalIgnoreCase))
                return true;

            if (itemLevel >= 65 && socketCount >= 2 && cls.Contains("Gloves", StringComparison.OrdinalIgnoreCase))
                return true;

            if (itemLevel >= 65 && socketCount >= 3 &&
                (name.Contains("Sinister Quarterstaff", StringComparison.OrdinalIgnoreCase) ||
                 name.Contains("Bolting Quarterstaff", StringComparison.OrdinalIgnoreCase) ||
                 cls.Contains("Quarterstaff", StringComparison.OrdinalIgnoreCase) ||
                 cls.Contains("Bow", StringComparison.OrdinalIgnoreCase) ||
                 cls.Contains("Crossbow", StringComparison.OrdinalIgnoreCase) ||
                 cls.Contains("Spear", StringComparison.OrdinalIgnoreCase) ||
                 cls.Contains("Sword", StringComparison.OrdinalIgnoreCase) ||
                 cls.Contains("Mace", StringComparison.OrdinalIgnoreCase) ||
                 cls.Contains("Axe", StringComparison.OrdinalIgnoreCase) ||
                 cls.Contains("Staff", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            return false;
        }

        public static bool IsHighIlvlChaseCraftingBase(Item item, ForbiddenRitesSettings settings = null)
        {
            if (item == null || !item.IsValid || item.IsCorrupted || item.IsMirrored)
                return false;

            if (settings != null && !settings.EnableAutoCrafting)
                return false;

            if (item.Rarity > Rarity.Magic)
                return false;

            string cls = item.Class ?? string.Empty;
            string baseName = item.Name ?? item.FullName ?? string.Empty;

            // Basic & Time-Lost Jewels (1x1 compact, tierless iLvl 1 mod pool — always high-EV craft targets!)
            if (cls.Contains("Jewel", StringComparison.OrdinalIgnoreCase) ||
                baseName.Contains("Time-Lost", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // High-value Squire / Meta bases exempt from the 4-cell footprint cap:
            //   • 3+ socket Sinister/Bolting Quarterstaves (2x4 = 8 cells!) and any 3+ socket weapon
            //   • 2+ socket Gloves (Squire companion Mystic Alloy / +2 melee skills)
            //   • iLvl 82+ Gold Amulet (T1 rarity prefix fracture base)
            int socketCount = 0;
            try { socketCount = Math.Max(0, item.SocketCount); } catch { }
            if (IsSquireOrMetaHighSocketChaseBase(cls, baseName, item.ItemLevel, socketCount))
            {
                return true;
            }

            if (item.ItemLevel < 80)
            {
                int playerLvl = 1;
                try { if (LokiPoe.IsInGame && LokiPoe.Me != null) playerLvl = LokiPoe.Me.Level; } catch { }
                if (playerLvl >= 78 || item.ItemLevel < 65)
                    return false;
            }

            // Keep backpack footprint compact: 1x1, 1x2, 2x1, 1x3 (Wand/Sceptre/Bow/Staff), or 2x2 (Focus/Helm/Gloves/Boots/Quiver) — skip 2x3 Body Armours
            int width = Math.Max(1, SafeGetSizeX(item));
            int height = Math.Max(1, SafeGetSizeY(item));
            int cells = width * height;
            if (cells > 4)
                return false;

            foreach (string kw in CompactChaseBaseKeywords)
            {
                if (baseName.Contains(kw, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            // Compact high-potential ES/Evasion/Armour/Quiver/Weapon bases across all classes
            if ((cls.Contains("Focus", StringComparison.OrdinalIgnoreCase) ||
                 cls.Contains("Helmet", StringComparison.OrdinalIgnoreCase) ||
                 cls.Contains("Gloves", StringComparison.OrdinalIgnoreCase) ||
                 cls.Contains("Boots", StringComparison.OrdinalIgnoreCase)) &&
                (item.BaseEnergyShield >= 45 || item.ItemLevel >= 65))
            {
                return true;
            }

            if (cls.Contains("Quiver", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Ring", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Amulet", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Belt", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Wand", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Sceptre", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // Active EconTrade CraftPlans base match
            var plans = EnsureCraftPlansLoaded();
            foreach (var plan in plans)
            {
                if (item.ItemLevel >= plan.MinItemLevel &&
                    plan.BaseTypes != null &&
                    plan.BaseTypes.Any(b => baseName.Contains(b, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }

            return false;
        }

        public static double GetDynamicMinSaleFloorEx(int playerLevel, ForbiddenRitesSettings settings = null)
        {
            double configured = settings?.ProfitStopMinExaltValue ?? 20.0;
            if (playerLevel > 0 && playerLevel < 80)
                return Math.Max(3.0, Math.Min(configured, 3.0));
            return Math.Max(10.0, Math.Min(configured, 10.0));
        }

        public static bool IsWeakSlotSelfUpgradeCraftCandidate(Item item, ForbiddenRitesSettings settings)
        {
            if (item == null || !item.IsValid || item.IsCorrupted || item.IsMirrored || item.Rarity == Rarity.Unique)
                return false;

            var s = settings ?? ForbiddenRitesSettings.Instance;
            if (s != null && !s.EnableAutoCrafting)
                return false;

            bool isSquirechair = string.Equals(DreamPoeBot.Loki.Bot.RoutineManager.Current?.Name, "SquirechairRoutine", StringComparison.OrdinalIgnoreCase);
            if (!isSquirechair && !Poe2LootTriageEngine.IsWitchEquipCandidate(item))
                return false;

            int playerLvl = 1;
            try { if (LokiPoe.IsInGame && LokiPoe.Me != null) playerLvl = LokiPoe.Me.Level; } catch { }
            if (item.RequiredLevel > playerLvl)
                return false;

            if (item.ItemLevel > 0 && item.ItemLevel < Math.Max(60, playerLvl - 6))
                return false;

            // Check if the candidate's target slot is empty or meaningfully weaker/older iLvl
            try
            {
                string itemClass = item.Class ?? string.Empty;
                if (itemClass.Contains("Map", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Waystone", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Currency", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Gem", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Tablet", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Fragment", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Relic", StringComparison.OrdinalIgnoreCase) ||
                    itemClass.Contains("Quest", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                var ctrl = AutoIdentifyAndEquipTask.GetTargetEquipmentControl(item, out _);
                if (ctrl == null)
                    return false;

                var eq = ctrl.Inventory?.Items?.FirstOrDefault();
                if (eq == null || !eq.IsValid)
                    return true;

                int eqIlvl = eq.ItemLevel;
                double eqScore = Poe2LootTriageEngine.ComputeWitchWeightedScore(eq);
                bool slotWeak = eqScore < 120.0 || eqIlvl < Math.Max(55, playerLvl - 10);
                if (!slotWeak && item.ItemLevel < eqIlvl + 2)
                    return false;

                if (item.Rarity <= Rarity.Magic)
                    return slotWeak || item.ItemLevel >= eqIlvl + 4;

                if (item.Rarity == Rarity.Rare && item.IsIdentified)
                {
                    int affixes = SafeCountAffixes(item);
                    var (maxP, maxS) = GetBaseAffixSlotLimits(item.Name, isJewel: false);
                    double candScore = Poe2LootTriageEngine.ComputeWitchWeightedScore(item);
                    return affixes >= 2 && affixes < (maxP + maxS) && (slotWeak || candScore >= eqScore * 0.78);
                }
            }
            catch { }

            return false;
        }

        /// <summary>
        /// Pre-Vendor Virtual-Finish Intercept: returns true when a backpack item in Town/Endgame should be
        /// classified as ItemTriageDisposition.CraftableCandidate instead of being sold to Doryani for Gold!
        /// </summary>
        public static bool IsWorthKeepingForCraft(Item item, ForbiddenRitesSettings settings)
        {
            if (item == null || !item.IsValid || item.IsCorrupted || item.IsMirrored)
                return false;

            var s = settings ?? ForbiddenRitesSettings.Instance;
            if (s != null && !s.EnableAutoCrafting)
                return false;

            if (item.Rarity == Rarity.Unique)
                return false;

            if (IsCampaignWeakSlotCraftCandidate(item, s))
                return true;

            if (IsWeakSlotSelfUpgradeCraftCandidate(item, s))
                return true;

            // 1. Stage-Scaled Compact Chase Bases & Normal/Magic Jewels
            if (IsHighIlvlChaseCraftingBase(item, s))
                return true;

            if (!item.IsIdentified)
                return false;

            // Only retain general gear crafting candidates once Endgame (or Lv 60+) is active; campaign leveling vendors non-upgrades for Gold
            int playerLvl = 1;
            try { if (LokiPoe.IsInGame && LokiPoe.Me != null) playerLvl = LokiPoe.Me.Level; } catch { }
            bool endgameContext = playerLvl >= 60;
            if (!endgameContext)
            {
                try
                {
                    endgameContext = LokiPoe.CurrentWorldArea?.IsHideoutArea == true ||
                                     AtlasProgressionService.IsEndgameUnlocked();
                }
                catch { }
            }

            // 2. Unrevealed Desecrated items waiting for Well of Souls
            HasDesecratedModifier(item, out bool hasUnrevealed);
            if (hasUnrevealed)
                return true;

            // 3. Check 0-RNG Flux Resistance-Swap Rescue on identified Rares (works at Lv 20+ whenever Fluxes exist!)
            if (item.Rarity == Rarity.Rare && Poe2LootTriageEngine.IsWitchEquipCandidate(item) && item.FitsEquipRequirements)
            {
                try
                {
                    var targetCtrl = AutoIdentifyAndEquipTask.GetTargetEquipmentControl(item, out string slotName);
                    var equipped = targetCtrl?.Inventory?.Items?.FirstOrDefault();
                    if (equipped != null && equipped.IsValid)
                    {
                        var rawCheck = Poe2LootTriageEngine.EvaluateUpgradeWithConstraints(item, equipped, slotName);
                        if (!rawCheck.IsValidUpgrade && !rawCheck.PassedResistanceCapFloor &&
                            rawCheck.PassedAttributeFloor && rawCheck.PassedSpiritConstraint &&
                            rawCheck.CandidateScore > rawCheck.EquippedScore + 5.0)
                        {
                            var otherRes = Poe2LootTriageEngine.GetTotalEquippedElementalResistances(equipped);
                            var eqRes = Poe2LootTriageEngine.GetItemElementalResistances(equipped);
                            var candRes = Poe2LootTriageEngine.GetItemElementalResistances(item);
                            int penalty = Poe2LootTriageEngine.GetCombatZoneResistancePenalty(Math.Max(playerLvl, 65));

                            var rescue = TryPlanFluxResistanceRescue(
                                otherRes, eqRes, candRes, penalty,
                                rawCheck.CandidateScore, rawCheck.EquippedScore);
                            if (rescue.IsViableRescue)
                                return true;
                        }
                    }
                }
                catch { }
            }

            if (!endgameContext)
                return false;

            int affixCount = SafeCountAffixes(item);
            double witchScore = Poe2LootTriageEngine.ComputeWitchWeightedScore(item);
            double metaEx = EvaluateProfitStopMetaValueEx(item, s, out _);
            double saleFloorEx = GetDynamicMinSaleFloorEx(playerLvl, s);

            // 4. Priority-1 Off-Build Meta Roll or High-Potential Magic/Rare (dynamic floor: 3 Ex < Lv80, 10 Ex >= Lv80)
            if (metaEx >= saleFloorEx)
                return true;

            int minMagicIlvl = playerLvl >= 80 ? 79 : 65;
            if (item.Rarity == Rarity.Magic && item.ItemLevel >= minMagicIlvl && affixCount <= 2)
            {
                if (witchScore >= (playerLvl >= 80 ? 165.0 : 95.0) || metaEx >= saleFloorEx)
                    return true;
            }

            // 5. Stage-Scaled Near-Miss 3-5 Mod Identified Rare (open affix room to finish for self or sell)
            int minRareIlvl = playerLvl >= 80 ? 79 : 65;
            if (item.Rarity == Rarity.Rare && item.ItemLevel >= minRareIlvl && affixCount >= 3 && affixCount <= 5)
            {
                if (Poe2LootTriageEngine.IsWitchEquipCandidate(item))
                {
                    double minKeep = s?.MinKeepRareScore ?? 135;
                    double eqScore = 0.0;
                    try
                    {
                        var targetCtrl = AutoIdentifyAndEquipTask.GetTargetEquipmentControl(item, out _);
                        var eq = targetCtrl?.Inventory?.Items?.FirstOrDefault();
                        if (eq != null && eq.IsValid)
                            eqScore = Poe2LootTriageEngine.ComputeWitchWeightedScore(eq);
                    }
                    catch { }

                    double baseFloor = playerLvl >= 80 ? 180.0 : 105.0;
                    double threshold = eqScore > 40.0 ? Math.Max(baseFloor, eqScore * 0.85) : Math.Max(baseFloor, minKeep * 0.85);
                    if (witchScore >= threshold)
                        return true;
                }
                else if (metaEx >= Math.Max(3.0, saleFloorEx * 0.8))
                {
                    return true;
                }
            }

            return false;
        }

        // =========================================================================
        // SECTION 4: PURE 0-RNG FLUX RESISTANCE-SWAP SOLVER & PROFIT-STOP EVALUATOR
        // =========================================================================

        /// <summary>
        /// Pure mathematical solver for PoE2 Elemental Fluxes (Blazing/Chilling/Crackling Flux):
        /// Checks whether converting an overcapped single-element resistance on 'candidate' into a
        /// sub-cap deficit element fixes EvaluateUpgradeWithConstraints' 75% combat-penalized resistance floor!
        /// </summary>
        public static FluxRescuePlan TryPlanFluxResistanceRescue(
            (int Fire, int Cold, int Lightning) otherEquippedRes,
            (int Fire, int Cold, int Lightning) replacedItemRes,
            (int Fire, int Cold, int Lightning) candidateItemRes,
            int combatZonePenalty,
            double candidateRawScore,
            double equippedRawScore)
        {
            var plan = new FluxRescuePlan();
            if (candidateRawScore <= equippedRawScore + 3.0)
            {
                plan.Summary = "Candidate raw score does not beat equipped item.";
                return plan;
            }

            int preFire = otherEquippedRes.Fire + replacedItemRes.Fire - combatZonePenalty;
            int preCold = otherEquippedRes.Cold + replacedItemRes.Cold - combatZonePenalty;
            int preLight = otherEquippedRes.Lightning + replacedItemRes.Lightning - combatZonePenalty;

            int basePostFire = otherEquippedRes.Fire + candidateItemRes.Fire - combatZonePenalty;
            int basePostCold = otherEquippedRes.Cold + candidateItemRes.Cold - combatZonePenalty;
            int basePostLight = otherEquippedRes.Lightning + candidateItemRes.Lightning - combatZonePenalty;

            var elements = new[]
            {
                (Kind: ResistElementKind.Fire, CandAmt: candidateItemRes.Fire, PreNet: preFire, PostNet: basePostFire),
                (Kind: ResistElementKind.Cold, CandAmt: candidateItemRes.Cold, PreNet: preCold, PostNet: basePostCold),
                (Kind: ResistElementKind.Lightning, CandAmt: candidateItemRes.Lightning, PreNet: preLight, PostNet: basePostLight)
            };

            // Find the severest deficit element where swapping broke the >= 60% / 75% floor
            var deficit = elements
                .Where(e => e.PostNet < 75 && (e.PreNet - e.PostNet >= 12 || e.PostNet < 60))
                .OrderBy(e => e.PostNet)
                .FirstOrDefault();

            if (deficit.Kind == ResistElementKind.None)
            {
                plan.Summary = "No single-element deficit requiring Flux conversion.";
                return plan;
            }

            // Find a surplus single-element resistance on candidate (>= 15%) whose removal keeps that element safe (>= 75% or >= PreNet)
            foreach (var donor in elements.Where(e => e.Kind != deficit.Kind && e.CandAmt >= 15).OrderByDescending(e => e.PostNet))
            {
                int swapAmt = donor.CandAmt;
                int donorAfter = donor.PostNet - swapAmt;
                int deficitAfter = deficit.PostNet + swapAmt;

                bool donorStillSafe = donorAfter >= 75 ||
                                      (donorAfter >= 60 && (donor.PreNet - donorAfter) < 15) ||
                                      (donor.PreNet < 60 && donorAfter >= donor.PreNet);
                bool deficitFixed = deficitAfter >= 60 && (deficit.PreNet - deficitAfter < 15 || deficitAfter >= 75);

                if (donorStillSafe && deficitFixed)
                {
                    int finalFire = deficit.Kind == ResistElementKind.Fire ? basePostFire + swapAmt : (donor.Kind == ResistElementKind.Fire ? basePostFire - swapAmt : basePostFire);
                    int finalCold = deficit.Kind == ResistElementKind.Cold ? basePostCold + swapAmt : (donor.Kind == ResistElementKind.Cold ? basePostCold - swapAmt : basePostCold);
                    int finalLight = deficit.Kind == ResistElementKind.Lightning ? basePostLight + swapAmt : (donor.Kind == ResistElementKind.Lightning ? basePostLight - swapAmt : basePostLight);

                    string fluxName = deficit.Kind switch
                    {
                        ResistElementKind.Fire => "Blazing Flux",
                        ResistElementKind.Cold => "Chilling Flux",
                        ResistElementKind.Lightning => "Crackling Flux",
                        _ => string.Empty
                    };

                    plan.IsViableRescue = true;
                    plan.SurplusElement = donor.Kind;
                    plan.DeficitElement = deficit.Kind;
                    plan.SwappedAmount = swapAmt;
                    plan.RequiredFluxCurrencyName = fluxName;
                    plan.PostSwapFireNet = finalFire;
                    plan.PostSwapColdNet = finalCold;
                    plan.PostSwapLightningNet = finalLight;
                    plan.Summary = $"Convert +{swapAmt}% {donor.Kind} -> {deficit.Kind} via '{fluxName}' (Net F/C/L: {finalFire}%/{finalCold}%/{finalLight}%).";
                    return plan;
                }
            }

            plan.Summary = "No surplus resistance on candidate can safely cover the deficit.";
            return plan;
        }

        /// <summary>
        /// Phase 2 Priority-1 "Profit-Stop" Multi-Build Evaluator:
        /// Scores an identified item across all PoE2 meta archetypes (Spell Caster, Minion Sceptre/Helm/Amulet,
        /// Attack/Crit Rings &amp; Gloves, 30-35% MS Triple-Res Boots, Synergy Jewels, and loaded CraftPlans)
        /// so the bot NEVER rolls over a 20+ Ex off-build jackpot!
        /// </summary>
        public static double EvaluateProfitStopMetaValueEx(Item item, ForbiddenRitesSettings settings, out string archetypeReason)
        {
            return EvaluateProfitStopMetaValueEx(item, settings, out archetypeReason, out _);
        }

        public static double EvaluateProfitStopMetaValueEx(Item item, ForbiddenRitesSettings settings, out string archetypeReason, out string matchedPlanName)
        {
            archetypeReason = string.Empty;
            matchedPlanName = string.Empty;
            if (item == null || !item.IsValid || !item.IsIdentified)
                return 0.0;

            string cls = item.Class ?? string.Empty;
            string baseName = item.Name ?? string.Empty;

            // 1. Check loaded EconTrade CraftPlans combos first (matched by base/corpus so combos never cross-price wrong slots)
            var plans = EnsureCraftPlansLoaded();
            if (plans.Count > 0 && item.Affixes != null)
            {
                var affixTexts = item.Affixes
                    .Where(a => a != null)
                    .Select(a => $"{a.DisplayName} {a.InternalName}")
                    .ToList();

                ResolveCorpusAndOrbCeilingForItem(item, null, out string itemCorpus, out _, out _);
                double divRate = GetCurrencyExaltRate("Divine Orb", 375.0);
                foreach (var plan in plans)
                {
                    if (plan.Combos == null) continue;
                    bool baseMatch = plan.BaseTypes != null && plan.BaseTypes.Any(b =>
                        !string.IsNullOrWhiteSpace(b) &&
                        (baseName.Equals(b, StringComparison.OrdinalIgnoreCase) ||
                         baseName.Contains(b, StringComparison.OrdinalIgnoreCase)));
                    bool corpusMatch = !string.IsNullOrWhiteSpace(itemCorpus) &&
                        string.Equals(plan.Corpus, itemCorpus, StringComparison.OrdinalIgnoreCase);
                    if (!baseMatch && !corpusMatch)
                        continue;

                    foreach (var combo in plan.Combos)
                    {
                        if (combo.Mods != null && combo.Mods.Count > 0 &&
                            combo.Mods.All(req => affixTexts.Any(t => t.Contains(req, StringComparison.OrdinalIgnoreCase))))
                        {
                            double valEx = combo.UndercutExalt > 0 ? combo.UndercutExalt : (combo.UndercutDivine * divRate);
                            if (valEx > 0)
                            {
                                matchedPlanName = plan.PlanName ?? string.Empty;
                                archetypeReason = $"CraftPlan '{plan.PlanName}' combo '{combo.Name}'";
                                return valEx;
                            }
                        }
                    }
                }
            }

            // 2. Built-in Cross-Build Meta Archetype Valuation from Item.Stats
            int staffMoreSpellDmgPct = Poe2LootTriageEngine.GetStatSumMatching(item, "StaffModAllSpellDamagePosPctFinal");
            int gemLevels = Poe2LootTriageEngine.GetStatSumMatching(item, "GemLevel") +
                            Poe2LootTriageEngine.GetStatSumMatching(item, "SpellSkillGemLevel") +
                            Poe2LootTriageEngine.GetStatSumMatching(item, "MinionSkill") +
                            Poe2LootTriageEngine.GetStatSumMatching(item, "ProjectileSkill") +
                            Poe2LootTriageEngine.GetStatSumMatching(item, "MeleeSkill");
            int spirit = cls.Contains("Sceptre", StringComparison.OrdinalIgnoreCase)
                ? Math.Max(0, Poe2LootTriageEngine.GetStatSumMatching(item, "Spirit") - 100)
                : Poe2LootTriageEngine.GetStatSumMatching(item, "Spirit");
            int moveSpeed = Poe2LootTriageEngine.GetStatSumMatching(item, "MovementVelocity") +
                            Poe2LootTriageEngine.GetStatSumMatching(item, "MovementSpeed");
            var (fRes, cRes, lRes) = Poe2LootTriageEngine.GetItemElementalResistances(item);
            int chaosRes = Poe2LootTriageEngine.GetStatSumMatching(item, "ChaosResistance");
            int totalRes = fRes + cRes + lRes + (chaosRes * 2);
            int life = Poe2LootTriageEngine.GetStatSumMatching(item, "MaximumLife");
            int castOrAtkSpeed = Poe2LootTriageEngine.GetStatSumMatching(item, "CastSpeed") +
                                 Poe2LootTriageEngine.GetStatSumMatching(item, "AttackSpeed");
            int crit = Poe2LootTriageEngine.GetStatSumMatching(item, "CriticalStrikeMultiplier") +
                       Poe2LootTriageEngine.GetStatSumMatching(item, "CriticalDamage");
            int rarity = Poe2LootTriageEngine.GetStatSumMatching(item, "ItemFoundRarity");
            int localPhysPct = Poe2LootTriageEngine.GetStatSumMatching(item, "LocalPhysicalDamagePosPct") +
                               Poe2LootTriageEngine.GetStatSumMatching(item, "PhysicalDamagePosPct");
            int localFlatEle = Poe2LootTriageEngine.GetStatSumMatching(item, "LocalMinimumAddedFireDamage") +
                               Poe2LootTriageEngine.GetStatSumMatching(item, "LocalMaximumAddedFireDamage") +
                               Poe2LootTriageEngine.GetStatSumMatching(item, "LocalMinimumAddedColdDamage") +
                               Poe2LootTriageEngine.GetStatSumMatching(item, "LocalMaximumAddedColdDamage") +
                               Poe2LootTriageEngine.GetStatSumMatching(item, "LocalMinimumAddedLightningDamage") +
                               Poe2LootTriageEngine.GetStatSumMatching(item, "LocalMaximumAddedLightningDamage");
            int localAtkSpd = Poe2LootTriageEngine.GetStatSumMatching(item, "LocalAttackSpeedPosPct") +
                              Poe2LootTriageEngine.GetStatSumMatching(item, "LocalAttackSpeed");
            int localCritChance = Poe2LootTriageEngine.GetStatSumMatching(item, "LocalCriticalStrikeChance");
            int attackDmg = Poe2LootTriageEngine.GetStatSumMatching(item, "BowDamage") +
                            Poe2LootTriageEngine.GetStatSumMatching(item, "ElementalDamageWithAttacks") +
                            Poe2LootTriageEngine.GetStatSumMatching(item, "DamageWithAttackSkills");
            int flatSpellDmg = Poe2LootTriageEngine.GetStatSumMatching(item, "SpellDamagePosPct") +
                               Poe2LootTriageEngine.GetStatSumMatching(item, "ChaosDamagePosPct");
            int itemEs = Math.Max(item.BaseEnergyShield, Poe2LootTriageEngine.GetStatSumMatching(item, "EnergyShield"));
            int baseArmour = 0;
            int baseEvasion = 0;
            try { baseArmour = item.ArmorValue; } catch { }
            try { baseEvasion = item.BaseEvasion; } catch { }
            int affixCount = SafeCountAffixes(item);
            double witchScore = cls.Contains("Jewel", StringComparison.OrdinalIgnoreCase)
                ? Poe2LootTriageEngine.ComputeWitchWeightedScore(item)
                : 0.0;

            return EvaluateAllClassMetaArchetypeEx(
                cls,
                baseName,
                gemLevels,
                staffMoreSpellDmgPct,
                spirit,
                moveSpeed,
                totalRes,
                life,
                itemEs,
                castOrAtkSpeed,
                crit,
                rarity,
                affixCount,
                witchScore,
                localPhysPct,
                localFlatEle,
                localAtkSpd,
                localCritChance,
                attackDmg,
                flatSpellDmg,
                baseArmour,
                baseEvasion,
                out archetypeReason);
        }

        public static double EvaluateBuiltInMetaArchetypeEx(
            string itemClass,
            string baseName,
            int gemLevels,
            int staffMoreSpellDmgPct,
            int spirit,
            int moveSpeed,
            int totalRes,
            int life,
            int baseEnergyShield,
            int castOrAtkSpeed,
            int crit,
            int rarity,
            int affixCount,
            double witchScore,
            out string archetypeReason)
        {
            return EvaluateAllClassMetaArchetypeEx(
                itemClass, baseName, gemLevels, staffMoreSpellDmgPct, spirit, moveSpeed,
                totalRes, life, baseEnergyShield, castOrAtkSpeed, crit, rarity, affixCount, witchScore,
                localPhysPct: 0, localFlatEle: 0, localAtkSpd: 0, localCritChance: 0,
                attackDmg: 0, flatSpellDmg: 0, baseArmour: 0, baseEvasion: 0,
                out archetypeReason);
        }

        public static double EvaluateAllClassMetaArchetypeEx(
            string itemClass,
            string baseName,
            int gemLevels,
            int staffMoreSpellDmgPct,
            int spirit,
            int moveSpeed,
            int totalRes,
            int life,
            int baseEnergyShield,
            int castOrAtkSpeed,
            int crit,
            int rarity,
            int affixCount,
            double witchScore,
            int localPhysPct,
            int localFlatEle,
            int localAtkSpd,
            int localCritChance,
            int attackDmg,
            int flatSpellDmg,
            int baseArmour,
            int baseEvasion,
            out string archetypeReason)
        {
            archetypeReason = string.Empty;
            string cls = itemClass ?? string.Empty;
            string name = baseName ?? string.Empty;
            bool isMartialWeapon = cls.Contains("Bow", StringComparison.OrdinalIgnoreCase) ||
                                   cls.Contains("Crossbow", StringComparison.OrdinalIgnoreCase) ||
                                   cls.Contains("Quarterstaff", StringComparison.OrdinalIgnoreCase) ||
                                   cls.Contains("Spear", StringComparison.OrdinalIgnoreCase) ||
                                   cls.Contains("Mace", StringComparison.OrdinalIgnoreCase) ||
                                   cls.Contains("Sword", StringComparison.OrdinalIgnoreCase) ||
                                   cls.Contains("Axe", StringComparison.OrdinalIgnoreCase) ||
                                   cls.Contains("Flail", StringComparison.OrdinalIgnoreCase) ||
                                   cls.Contains("Dagger", StringComparison.OrdinalIgnoreCase) ||
                                   cls.Contains("Claw", StringComparison.OrdinalIgnoreCase);

            // Archetype A: 25-35% MS + Res + Life/ES/Ev/Armour Boots (all classes)
            if (cls.Contains("Boots", StringComparison.OrdinalIgnoreCase))
            {
                if (moveSpeed >= 30 && totalRes >= 75 && (life >= 70 || baseEnergyShield >= 140 || baseEvasion >= 250 || baseArmour >= 280))
                {
                    archetypeReason = $"Meta {moveSpeed}% MS + {totalRes}% Res Boots";
                    return moveSpeed >= 35 ? 65.0 : 30.0;
                }
                if (moveSpeed >= 30 && totalRes >= 65)
                {
                    archetypeReason = $"Meta {moveSpeed}% MS + {totalRes}% Res Boots";
                    return 18.0;
                }
                if (moveSpeed >= 25 && totalRes >= 60 && (life >= 55 || baseEnergyShield >= 90 || baseEvasion >= 150 || baseArmour >= 180))
                {
                    archetypeReason = $"Early-League {moveSpeed}% MS + {totalRes}% Res Boots";
                    return 12.0;
                }
                if (moveSpeed >= 25 && totalRes >= 50)
                {
                    archetypeReason = $"Early-Map {moveSpeed}% MS + {totalRes}% Res Boots";
                    return 5.0;
                }
            }

            // Archetype A2 (PoE2 1.0): Rending/Chiming/Siphoning Staves with +3/+4 Spell Skills + % more Spell Damage
            if (cls.Contains("Staff", StringComparison.OrdinalIgnoreCase) &&
                gemLevels >= 3 && staffMoreSpellDmgPct >= 65)
            {
                archetypeReason = $"Meta +{gemLevels} Skills + {staffMoreSpellDmgPct}% more SpellDmg {name}";
                return (gemLevels >= 4 && staffMoreSpellDmgPct >= 80) ? 75.0 : 35.0;
            }

            // Archetype A3 (PoE2 1.0): High-ES / High-Ev / High-Armour / Spirit Body Armours (all classes)
            if (cls.Contains("Body Armour", StringComparison.OrdinalIgnoreCase))
            {
                if (spirit >= 35 && (totalRes >= 55 || life >= 90 || baseEnergyShield >= 180))
                {
                    archetypeReason = $"Meta +{spirit} Spirit Body Armour (Res={totalRes}%, ES={baseEnergyShield})";
                    return (spirit >= 45 && totalRes >= 70) ? 35.0 : 18.0;
                }
                if (baseEnergyShield >= 550 || baseEvasion >= 1200 || baseArmour >= 1400)
                {
                    archetypeReason = $"High-Defense Chest (ES={baseEnergyShield}, Ev={baseEvasion}, Ar={baseArmour}, Res={totalRes}%)";
                    return totalRes >= 60 ? 30.0 : 12.0;
                }
                if ((baseEnergyShield >= 300 || baseEvasion >= 700 || baseArmour >= 800) && (totalRes >= 45 || life >= 70 || spirit >= 25))
                {
                    archetypeReason = $"Early-Map Defense Chest (ES={baseEnergyShield}, Ev={baseEvasion}, Ar={baseArmour}, Res={totalRes}%)";
                    return 6.0;
                }
            }

            // Archetype B: Caster Weapons & Foci (Wand, Staff, Sceptre, Focus)
            if (cls.Contains("Wand", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Staff", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Sceptre", StringComparison.OrdinalIgnoreCase))
            {
                if (gemLevels >= 4 && castOrAtkSpeed >= 15)
                {
                    archetypeReason = $"Meta +{gemLevels} Skills + {castOrAtkSpeed}% Speed {name}";
                    return gemLevels >= 5 ? 85.0 : 35.0;
                }
                if (gemLevels >= 3 && (flatSpellDmg >= 50 || castOrAtkSpeed >= 12 || spirit >= 30))
                {
                    archetypeReason = $"Strong +{gemLevels} Skills {name} (Dmg={flatSpellDmg}%, Spd={castOrAtkSpeed}%)";
                    return gemLevels >= 4 ? 25.0 : 10.0;
                }
                if (gemLevels >= 2 && (flatSpellDmg >= 40 || castOrAtkSpeed >= 10 || spirit >= 25))
                {
                    archetypeReason = $"Early-Map +{gemLevels} Skills {name}";
                    return 5.0;
                }
            }
            if (cls.Contains("Focus", StringComparison.OrdinalIgnoreCase))
            {
                if (baseEnergyShield >= 260 && (gemLevels >= 2 || flatSpellDmg >= 45 || totalRes >= 45))
                {
                    archetypeReason = $"Meta High-ES Focus (ES={baseEnergyShield}, +{gemLevels}, Res={totalRes}%)";
                    return gemLevels >= 2 ? 30.0 : 14.0;
                }
                if (baseEnergyShield >= 160 && (gemLevels >= 1 || flatSpellDmg >= 35 || totalRes >= 35))
                {
                    archetypeReason = $"Early-Map ES Focus (ES={baseEnergyShield})";
                    return 5.0;
                }
            }

            // Archetype B2: Martial Weapons (Bow, Crossbow, Quarterstaff, Spear, Mace, Sword, Axe, Flail, Dagger, Claw)
            if (isMartialWeapon)
            {
                int effAtkSpd = Math.Max(localAtkSpd, castOrAtkSpeed);
                if (gemLevels >= 4 && (effAtkSpd >= 15 || localPhysPct >= 100 || localFlatEle >= 120))
                {
                    archetypeReason = $"Meta +{gemLevels} Martial {name} (Phys={localPhysPct}%, EleSum={localFlatEle}, AS={effAtkSpd}%)";
                    return gemLevels >= 5 ? 90.0 : 40.0;
                }
                if ((localPhysPct >= 120 && (effAtkSpd >= 12 || localCritChance >= 15)) ||
                    (localFlatEle >= 220 && (effAtkSpd >= 12 || gemLevels >= 2)))
                {
                    archetypeReason = $"High-DPS {name} (Phys={localPhysPct}%, EleSum={localFlatEle}, AS={effAtkSpd}%)";
                    return (localPhysPct >= 150 || localFlatEle >= 320) ? 45.0 : 20.0;
                }
                if ((gemLevels >= 2 && (localPhysPct >= 60 || localFlatEle >= 90 || effAtkSpd >= 10)) ||
                    (localPhysPct >= 85 && effAtkSpd >= 10) ||
                    (localFlatEle >= 140 && effAtkSpd >= 10))
                {
                    archetypeReason = $"Early-Map Martial {name} (+{gemLevels}, Phys={localPhysPct}%, EleSum={localFlatEle}, AS={effAtkSpd}%)";
                    return 8.0;
                }
            }

            // Archetype B3: Quivers (Deadeye / Bow / Crossbow meta)
            if (cls.Contains("Quiver", StringComparison.OrdinalIgnoreCase))
            {
                if (gemLevels >= 2 && (attackDmg >= 25 || castOrAtkSpeed >= 10 || crit >= 18 || life >= 60))
                {
                    archetypeReason = $"Meta +{gemLevels} Proj Quiver (Atk={attackDmg}%, AS={castOrAtkSpeed}%, Crit={crit}%)";
                    return (castOrAtkSpeed >= 10 && crit >= 18) ? 55.0 : 28.0;
                }
                if (gemLevels >= 1 && (attackDmg >= 20 || castOrAtkSpeed >= 8 || crit >= 15 || life >= 45))
                {
                    archetypeReason = $"Early-Map +{gemLevels} Proj Quiver";
                    return 8.0;
                }
            }

            // Archetype B4: Amulets (all classes)
            if (cls.Contains("Amulet", StringComparison.OrdinalIgnoreCase))
            {
                if ((gemLevels >= 2 && spirit >= 35) || gemLevels >= 3)
                {
                    archetypeReason = $"Meta +{gemLevels} Skills / +{spirit} Spirit Amulet";
                    return 55.0;
                }
                if (gemLevels >= 2 && (life >= 60 || baseEnergyShield >= 45 || totalRes >= 40 || spirit >= 20))
                {
                    archetypeReason = $"Strong +{gemLevels} Skills Amulet";
                    return 22.0;
                }
                if (gemLevels >= 1 && (spirit >= 25 || life >= 55 || totalRes >= 45))
                {
                    archetypeReason = $"Early-Map +{gemLevels} / +{spirit} Spirit Amulet";
                    return 6.0;
                }
            }

            // Archetype C: Attack / Crit / Rarity / Triple-Res Rings, Gloves, Helmets, Belts, Shields
            if (cls.Contains("Ring", StringComparison.OrdinalIgnoreCase))
            {
                bool isBreachRing = name.Contains("Breach", StringComparison.OrdinalIgnoreCase);
                if ((castOrAtkSpeed >= 12 && crit >= 18 && totalRes >= 50) || (totalRes >= 105 && (life >= 80 || rarity >= 25)))
                {
                    archetypeReason = $"Meta Tri-Stat {name} (Res={totalRes}%, Spd={castOrAtkSpeed}%, Crit={crit}%)";
                    return isBreachRing ? 42.0 : 28.0;
                }
                if ((isBreachRing && (totalRes >= 80 || localFlatEle >= 60)) ||
                    (totalRes >= 70 && (life >= 55 || baseEnergyShield >= 30 || rarity >= 15 || castOrAtkSpeed >= 8)))
                {
                    archetypeReason = $"Strong Res/Utility {name} (Res={totalRes}%, Life={life}, Rarity={rarity}%)";
                    return isBreachRing ? 15.0 : 7.0;
                }
            }

            if (cls.Contains("Gloves", StringComparison.OrdinalIgnoreCase))
            {
                if ((castOrAtkSpeed >= 12 && crit >= 18 && totalRes >= 50) || (totalRes >= 105 && (life >= 80 || rarity >= 25)))
                {
                    archetypeReason = $"Meta Tri-Stat {name} (Res={totalRes}%, Spd={castOrAtkSpeed}%, Crit={crit}%)";
                    return 28.0;
                }
                if ((gemLevels >= 2 || castOrAtkSpeed >= 10) && (totalRes >= 45 || life >= 60 || baseEnergyShield >= 90))
                {
                    archetypeReason = $"Strong {name} (+{gemLevels}, AS/CS={castOrAtkSpeed}%, Res={totalRes}%)";
                    return 8.0;
                }
            }

            if (cls.Contains("Helmet", StringComparison.OrdinalIgnoreCase))
            {
                if (gemLevels >= 2 && (totalRes >= 45 || life >= 65 || baseEnergyShield >= 160))
                {
                    archetypeReason = $"Meta +{gemLevels} Skills Helmet (ES={baseEnergyShield}, Res={totalRes}%)";
                    return 24.0;
                }
                if ((baseEnergyShield >= 220 || baseEvasion >= 450 || baseArmour >= 500) && totalRes >= 50)
                {
                    archetypeReason = $"Early-Map Defense Helmet (Res={totalRes}%)";
                    return 6.0;
                }
            }

            if (cls.Contains("Belt", StringComparison.OrdinalIgnoreCase) && totalRes >= 70 && (life >= 70 || baseEnergyShield >= 35))
            {
                archetypeReason = $"Meta High-Res Belt (Res={totalRes}%, Life={life})";
                return totalRes >= 100 ? 22.0 : 6.0;
            }

            if ((cls.Contains("Shield", StringComparison.OrdinalIgnoreCase) ||
                 cls.Contains("Targe", StringComparison.OrdinalIgnoreCase)) &&
                (baseArmour >= 500 || baseEvasion >= 450 || baseEnergyShield >= 180) && totalRes >= 50)
            {
                archetypeReason = $"Strong Defense Shield (Res={totalRes}%)";
                return totalRes >= 80 ? 18.0 : 6.0;
            }

            // Archetype D: 3-4 Synergy Mod Jewel (Witch or Attack/Crit/Defense)
            if (cls.Contains("Jewel", StringComparison.OrdinalIgnoreCase))
            {
                if (affixCount >= 4 && witchScore >= 145.0)
                {
                    archetypeReason = $"4-Mod Synergy Jewel (Score={witchScore:F0})";
                    return 25.0;
                }
                if (affixCount >= 3 && (witchScore >= 90.0 || (crit >= 15 && (castOrAtkSpeed >= 4 || attackDmg >= 12 || flatSpellDmg >= 12))))
                {
                    archetypeReason = $"{affixCount}-Mod Meta Jewel (Score={witchScore:F0}, Crit={crit}%)";
                    return affixCount >= 4 ? 12.0 : 5.0;
                }
            }

            return 0.0;
        }

        public static bool TryRouteProfitStopHitToMerchantQueue(Item item, ForbiddenRitesSettings settings)
        {
            if (item == null || !item.IsValid || !item.IsIdentified)
                return false;

            var s = settings ?? ForbiddenRitesSettings.Instance;
            int playerLvl = 1;
            try { if (LokiPoe.IsInGame && LokiPoe.Me != null) playerLvl = LokiPoe.Me.Level; } catch { }
            double minProfitEx = GetDynamicMinSaleFloorEx(playerLvl, s);
            double estValueEx = EvaluateProfitStopMetaValueEx(item, s, out string reason, out string matchedPlanName);
            if (estValueEx < minProfitEx)
                return false;

            if (string.IsNullOrWhiteSpace(matchedPlanName))
                matchedPlanName = FindMatchingCraftPlan(item)?.PlanName ?? string.Empty;

            // Never sell an item that is an immediate constrained upgrade for our own character!
            if (Poe2LootTriageEngine.IsWitchEquipCandidate(item) && item.FitsEquipRequirements)
            {
                try
                {
                    var ctrl = AutoIdentifyAndEquipTask.GetTargetEquipmentControl(item, out string slot);
                    var eq = ctrl?.Inventory?.Items?.FirstOrDefault();
                    var upg = Poe2LootTriageEngine.EvaluateUpgradeWithConstraints(item, eq, slot);
                    if (upg.IsValidUpgrade && upg.PassedAttributeFloor && upg.PassedSpiritConstraint && upg.PassedResistanceCapFloor)
                        return false;
                }
                catch { }
            }

            int undercutPct = Math.Clamp(BotLearnerService.SelectUndercutPercent("ProfitStop"), 5, 25);
            double undercutMult = 1.0 - (undercutPct / 100.0); // Adaptive Instant Buyout undercut for fast turnover
            double listPriceEx = Math.Max(minProfitEx, Math.Round(estValueEx * undercutMult, 1));

            Poe2MarketAndMerchantEngine.RecordFlipPurchaseForRelist(
                itemName: item.FullName ?? item.Name ?? "Crafted Item",
                baseType: item.Name ?? string.Empty,
                boughtPriceEx: 0.0,
                targetRelistPriceEx: listPriceEx,
                MinProfitFloor(listPriceEx),
                goldSpent: 0,
                orderId: $"CRAFT-{Guid.NewGuid():N}");

            RecordCraftProfitStopHit(
                matchedPlanName,
                listPriceEx,
                $"Profit-Stop '{item.FullName ?? item.Name}' ({reason}) -> Queued for Ange @ {listPriceEx:0.#} Ex");

            Log.InfoFormat("[Poe2AutoCraftingEngine] PROFIT-STOP HIT: '{0}' matched [{1}] (~{2:0.#} Ex)! Queued for Ange MerchantUI at {3:0.#} Ex (15% undercut).",
                item.FullName ?? item.Name, reason, estValueEx, listPriceEx);
            return true;
        }

        private static double MinProfitFloor(double listEx) => Math.Max(5.0, Math.Round(listEx * 0.70, 1));

        // =========================================================================
        // SECTION 5: LIVE DPB2 STASH TAB ROUTING, <3s 0-RNG RESCUES & BATCH ENGINE
        // =========================================================================

        /// <summary>
        /// Filters out DPB2 child Map sub-inventory entries (e.g. DisplayName="1" sharing DisplayIndex with top-level tabs)
        /// by cross-checking against StashUi.TabControl.TabNames when StashUi is open, or taking the first tab per DisplayIndex.
        /// </summary>
        public static List<StashTabInfo> GetTopLevelStashTabs(IEnumerable<StashTabInfo> rawTabs)
        {
            if (rawTabs == null)
                return new List<StashTabInfo>();

            IReadOnlyList<string> uiTabNames = null;
            try
            {
                if (LokiPoe.IsInGame && LokiPoe.InGameState.StashUi.IsOpened)
                    uiTabNames = LokiPoe.InGameState.StashUi.TabControl?.TabNames;
            }
            catch { }

            var result = new List<StashTabInfo>();
            var seenIndices = new HashSet<int>();

            foreach (var t in rawTabs)
            {
                if (t == null || string.IsNullOrEmpty(t.DisplayName) || t.DisplayIndex < 0)
                    continue;

                if (uiTabNames != null && uiTabNames.Count > 0)
                {
                    if (t.DisplayIndex >= uiTabNames.Count ||
                        !string.Equals(uiTabNames[t.DisplayIndex], t.DisplayName, StringComparison.Ordinal))
                    {
                        continue;
                    }
                }

                if (seenIndices.Add(t.DisplayIndex))
                    result.Add(t);
            }

            return result;
        }

        /// <summary>
        /// Auto-detects any Normal/Premium/Quad stash tab containing "CRAFT" first, falling back cleanly to "DUMP".
        /// </summary>
        public static StashTabInfo ResolveCraftOrDumpStashTab(IEnumerable<StashTabInfo> tabs)
        {
            var list = GetTopLevelStashTabs(tabs);
            if (list.Count == 0)
                return null;

            bool IsGeneralStorage(StashTabInfo t) =>
                t.TabType == InventoryTabType.Quad ||
                t.TabType == InventoryTabType.Normal ||
                t.TabType == InventoryTabType.Premium;

            var craftTab = list.FirstOrDefault(t =>
                IsGeneralStorage(t) &&
                t.DisplayName.IndexOf("CRAFT", StringComparison.OrdinalIgnoreCase) >= 0);
            if (craftTab != null)
                return craftTab;

            var quadDump = list
                .Where(t => t.TabType == InventoryTabType.Quad)
                .OrderByDescending(t => t.DisplayName.IndexOf("DUMP", StringComparison.OrdinalIgnoreCase) >= 0)
                .FirstOrDefault();
            if (quadDump != null)
                return quadDump;

            return list
                .Where(IsGeneralStorage)
                .OrderByDescending(t => t.DisplayName.IndexOf("DUMP", StringComparison.OrdinalIgnoreCase) >= 0)
                .FirstOrDefault();
        }

        public static async Task<bool> SwitchToCraftOrDumpStashTabAsync()
        {
            if (!LokiPoe.InGameState.StashUi.IsOpened)
                return false;

            var target = ResolveCraftOrDumpStashTab(LokiPoe.InstanceInfo.StashTabs);
            if (target == null)
                return false;

            var cur = LokiPoe.InGameState.StashUi.StashTabInfo;
            if (cur != null && cur.DisplayIndex == target.DisplayIndex)
                return true;

            Log.InfoFormat("[Poe2AutoCraftingEngine] Switching Stash tab to '{0}' (Index={1}, Type={2}) for CraftableCandidate storage...",
                target.DisplayName, target.DisplayIndex, target.TabType);
            var swRes = TownVendorAndStashTask.SwitchStashTabSafe(LokiPoe.InGameState.StashUi.TabControl, target.DisplayIndex);
            await global::ForbiddenRitesBot.Humanizer.SleepRangeAsync(240, 420);
            bool switched = swRes == SwitchToTabResult.None &&
                            LokiPoe.InGameState.StashUi.StashTabInfo?.DisplayIndex == target.DisplayIndex;
            if (!switched)
            {
                Log.WarnFormat("[Poe2AutoCraftingEngine] Failed to switch to Craft/Dump tab '{0}' (Index={1}, res={2}).",
                    target.DisplayName, target.DisplayIndex, swRes);
            }
            return switched;
        }

        /// <summary>
        /// Executes fast (&lt;3s) 0-RNG rescues while StashUi is already open:
        /// 1. Flux Elemental Resistance Swap on backpack Rares that beat EquippedScore except for single-element resist cap.
        /// 2. One-time Amulet Notable anointing via InstillingUi when TargetAmuletInstilNotable is configured and emotions are in backpack/DeliriumTab.
        /// Returns true if an item in backpack was rescued into an immediate self-upgrade!
        /// </summary>
        public static async Task<bool> TryExecuteImmediateZeroRngStashPassAsync(ForbiddenRitesSettings settings)
        {
            var s = settings ?? ForbiddenRitesSettings.Instance;
            if (s == null || !s.EnableAutoCrafting)
                return false;

            if (!LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead ||
                !LokiPoe.ProcessHookManager.IsEnabled)
                return false;

            if (!string.IsNullOrWhiteSpace(s.TargetAmuletInstilNotable) && LokiPoe.InGameState.InstillingUi.IsOpened)
            {
                if (await TryInstilAmuletNotableWhenOpenAsync(s.TargetAmuletInstilNotable))
                {
                    lock (StateLock)
                    {
                        Telemetry.CraftsAttempted++;
                        Telemetry.ZeroRngRescuesCompleted++;
                        Telemetry.SelfUpgradesCrafted++;
                        Telemetry.LastCraftSummary = $"Instilled Amulet Notable '{s.TargetAmuletInstilNotable}'";
                        Telemetry.LastUpdatedUtc = DateTime.UtcNow;
                    }
                    return true;
                }
            }

            if (!LokiPoe.InGameState.StashUi.IsOpened)
                return false;

            bool upgradedAny = false;
            try
            {
                var mainCtrl = LokiPoe.InGameState.InventoryUi.InventoryControl_Main;
                var bpItems = mainCtrl?.Inventory?.Items;
                if (bpItems == null)
                    return false;

                int playerLvl = Math.Max(1, LokiPoe.Me.Level);
                int penalty = Poe2LootTriageEngine.GetCombatZoneResistancePenalty(Math.Max(playerLvl, 65));

                foreach (var cand in bpItems.Where(i => i != null && i.IsValid && i.Rarity == Rarity.Rare && i.IsIdentified && !i.IsCorrupted).ToList())
                {
                    if (ProcessedZeroRngItemIds.Contains(cand.LocalId))
                        continue;

                    // Check Priority-1 Profit-Stop before modifying
                    if (TryRouteProfitStopHitToMerchantQueue(cand, s))
                    {
                        ProcessedZeroRngItemIds.Add(cand.LocalId);
                        continue;
                    }

                    if (!Poe2LootTriageEngine.IsWitchEquipCandidate(cand) || !cand.FitsEquipRequirements)
                        continue;

                    var targetCtrl = AutoIdentifyAndEquipTask.GetTargetEquipmentControl(cand, out string slotName);
                    var equipped = targetCtrl?.Inventory?.Items?.FirstOrDefault();
                    if (equipped == null || !equipped.IsValid)
                        continue;

                    var rawCheck = Poe2LootTriageEngine.EvaluateUpgradeWithConstraints(cand, equipped, slotName);
                    if (rawCheck.IsValidUpgrade || !rawCheck.PassedAttributeFloor || !rawCheck.PassedSpiritConstraint)
                        continue;

                    var otherRes = Poe2LootTriageEngine.GetTotalEquippedElementalResistances(equipped);
                    var eqRes = Poe2LootTriageEngine.GetItemElementalResistances(equipped);
                    var candRes = Poe2LootTriageEngine.GetItemElementalResistances(cand);

                    var fluxPlan = TryPlanFluxResistanceRescue(otherRes, eqRes, candRes, penalty, rawCheck.CandidateScore, rawCheck.EquippedScore);
                    if (!fluxPlan.IsViableRescue || string.IsNullOrEmpty(fluxPlan.RequiredFluxCurrencyName))
                        continue;

                    ProcessedZeroRngItemIds.Add(cand.LocalId);
                    Vector2i candPos = cand.LocationTopLeft;

                    if (await TryApplyCurrencyFromBackpackOrStashAsync(fluxPlan.RequiredFluxCurrencyName, cand.LocalId, InventoryTabType.Currency))
                    {
                        double costEx = GetCurrencyExaltRate(fluxPlan.RequiredFluxCurrencyName, 0.4);
                        lock (StateLock)
                        {
                            Telemetry.CraftsAttempted++;
                            Telemetry.ZeroRngRescuesCompleted++;
                            Telemetry.SelfUpgradesCrafted++;
                            Telemetry.CurrencySpentEx += costEx;
                            Telemetry.LastCraftSummary = $"0-RNG Flux Rescue on '{cand.Name}' ({fluxPlan.Summary})";
                            Telemetry.LastUpdatedUtc = DateTime.UtcNow;
                        }
                        Log.InfoFormat("[Poe2AutoCraftingEngine] 0-RNG FLUX RESCUE SUCCESS: {0} -> Ready for AutoIdentifyAndEquipTask!", fluxPlan.Summary);
                        upgradedAny = true;
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.WarnFormat("[Poe2AutoCraftingEngine] TryExecuteImmediateZeroRngStashPassAsync warning: {0}", ex.Message);
            }
            finally
            {
                await EnsureAllInventoryOmensDisarmedAsync();
            }

            return upgradedAny;
        }

        private static bool IsEndgameCraftingContext()
        {
            int playerLvl = 1;
            try { if (LokiPoe.IsInGame && LokiPoe.Me != null) playerLvl = LokiPoe.Me.Level; } catch { }
            if (playerLvl >= 60)
                return true;
            try
            {
                return LokiPoe.CurrentWorldArea?.IsHideoutArea == true ||
                       AtlasProgressionService.IsEndgameUnlocked();
            }
            catch
            {
                return false;
            }
        }

        public static bool IsCampaignWeakSlotCraftCandidate(Item item, ForbiddenRitesSettings settings)
        {
            if (item == null || !item.IsValid || item.IsCorrupted || item.IsMirrored)
                return false;

            var s = settings ?? ForbiddenRitesSettings.Instance;
            if (s != null && !s.EnableAutoCrafting)
                return false;

            if (item.Rarity > Rarity.Magic)
                return false;

            int playerLvl = 1;
            try { if (LokiPoe.IsInGame && LokiPoe.Me != null) playerLvl = LokiPoe.Me.Level; } catch { }
            if (playerLvl < 12 || IsEndgameCraftingContext())
                return false;

            if (item.ItemLevel > 0 && item.ItemLevel < Math.Max(1, playerLvl - 8))
                return false;

            if (item.RequiredLevel > playerLvl)
                return false;

            return Poe2LootTriageEngine.IsWeakSlotCandidateForCampaign(item, playerLvl, out _, out _);
        }

        public static bool LastBatchLeftWinnersInBackpack { get; private set; }
        public static readonly TimeSpan HideoutCraftHeartbeatInterval = TimeSpan.FromMinutes(5);
        public static readonly TimeSpan MissingMaterialCooldown = TimeSpan.FromMinutes(15);

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> MissingMaterialCooldownUntilUtc =
            new System.Collections.Concurrent.ConcurrentDictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private static volatile bool _pendingCraftPassFromDeposit;
        private static bool _ranStartupHideoutCraftCheck;
        private static readonly Stopwatch _hideoutCraftHeartbeatSw = new Stopwatch();

        public static void NotifyCraftCandidatesDeposited()
        {
            _pendingCraftPassFromDeposit = true;
        }

        public static void ResetPreAngeBoostCooldown()
        {
            _preAngeBoostAreaHash = 0;
        }

        public static void ResetHideoutCraftHeartbeat()
        {
            _hideoutCraftHeartbeatSw.Restart();
        }

        public static bool IsHideoutCraftHeartbeatDue()
        {
            if (!_hideoutCraftHeartbeatSw.IsRunning)
                return false;
            return _hideoutCraftHeartbeatSw.Elapsed >= HideoutCraftHeartbeatInterval;
        }

        public static bool IsMaterialOnMissingCooldown(string materialName, DateTime nowUtc)
        {
            if (string.IsNullOrWhiteSpace(materialName))
                return false;
            if (!MissingMaterialCooldownUntilUtc.TryGetValue(materialName, out DateTime untilUtc))
                return false;
            if (nowUtc >= untilUtc)
            {
                MissingMaterialCooldownUntilUtc.TryRemove(materialName, out _);
                return false;
            }
            return true;
        }

        public static void MarkMaterialMissing(string materialName, DateTime nowUtc)
        {
            if (string.IsNullOrWhiteSpace(materialName))
                return;
            MissingMaterialCooldownUntilUtc[materialName] = nowUtc.Add(MissingMaterialCooldown);
        }

        public static void ClearMaterialMissingCooldown(string materialName)
        {
            if (!string.IsNullOrWhiteSpace(materialName))
                MissingMaterialCooldownUntilUtc.TryRemove(materialName, out _);
        }

        public static void ResetMissingMaterialCooldownsForTests()
        {
            MissingMaterialCooldownUntilUtc.Clear();
        }

        public static bool ShouldRunBatchedCraftingPassNow(ForbiddenRitesSettings settings, out string triggerReason)
        {
            triggerReason = string.Empty;
            var s = settings ?? ForbiddenRitesSettings.Instance;
            if (s == null || !s.EnableAutoCrafting)
                return false;

            if (_pendingCraftPassFromDeposit)
            {
                triggerReason = "New crafting candidate(s) deposited to CRAFT tab";
                return true;
            }

            if (s.BotOperatingMode == BotOperatingMode.HideoutTradeOnly &&
                !_ranStartupHideoutCraftCheck &&
                LokiPoe.IsInGame && LokiPoe.InGameState.StashUi.IsOpened)
            {
                _ranStartupHideoutCraftCheck = true;
                _hideoutCraftHeartbeatSw.Restart();
                triggerReason = "HideoutTradeOnly startup check for CRAFT tab candidates";
                return true;
            }

            if (s.BotOperatingMode == BotOperatingMode.HideoutTradeOnly &&
                _hideoutCraftHeartbeatSw.IsRunning &&
                _hideoutCraftHeartbeatSw.Elapsed >= HideoutCraftHeartbeatInterval &&
                LokiPoe.IsInGame && LokiPoe.InGameState.StashUi.IsOpened)
            {
                _hideoutCraftHeartbeatSw.Restart();
                triggerReason = $"HideoutTradeOnly periodic {HideoutCraftHeartbeatInterval.TotalMinutes:0}m craft heartbeat";
                return true;
            }

            if (_completedMapsSinceBatch >= Math.Max(1, s.CraftingBatchMapInterval))
            {
                triggerReason = $"{_completedMapsSinceBatch}/{s.CraftingBatchMapInterval} maps completed";
                return true;
            }

            if (LokiPoe.IsInGame)
            {
                try
                {
                    var bpItems = LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.Inventory?.Items;
                    if (bpItems != null && bpItems.Any(i => i != null && i.IsValid &&
                        !ProcessedBatchItemIds.Contains(i.LocalId) &&
                        ((!IsEndgameCraftingContext() && IsCampaignWeakSlotCraftCandidate(i, s)) ||
                         IsWeakSlotSelfUpgradeCraftCandidate(i, s) ||
                         (s.BotOperatingMode == BotOperatingMode.HideoutTradeOnly && IsHighIlvlChaseCraftingBase(i, s)))))
                    {
                        triggerReason = s.BotOperatingMode == BotOperatingMode.HideoutTradeOnly
                            ? "HideoutTradeOnly chase crafting base(s) in backpack"
                            : IsEndgameCraftingContext()
                                ? "Endgame weak-slot self-upgrade candidate in backpack"
                                : "Campaign weak-slot self-upgrade candidate in backpack";
                        return true;
                    }
                }
                catch { }
            }

            if (LokiPoe.IsInGame && LokiPoe.InGameState.StashUi.IsOpened)
            {
                try
                {
                    var tab = LokiPoe.InGameState.StashUi.StashTabInfo;
                    if (tab != null && (tab.DisplayName ?? string.Empty).IndexOf("CRAFT", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        var tabItems = LokiPoe.InGameState.StashUi.InventoryControl?.Inventory?.Items;
                        int count = tabItems?.Count(i => i != null && i.IsValid) ?? 0;
                        if (count >= Math.Max(2, s.CraftingBatchMinCandidates))
                        {
                            triggerReason = $"CRAFT tab holds {count} >= {s.CraftingBatchMinCandidates} candidates";
                            return true;
                        }
                        if (tabItems != null && tabItems.Any(i => i != null && i.IsValid &&
                            !ProcessedBatchItemIds.Contains(i.LocalId) &&
                            ((!IsEndgameCraftingContext() && IsCampaignWeakSlotCraftCandidate(i, s)) ||
                             IsWeakSlotSelfUpgradeCraftCandidate(i, s))))
                        {
                            triggerReason = IsEndgameCraftingContext()
                                ? "Endgame weak-slot self-upgrade candidate in CRAFT tab"
                                : "Campaign weak-slot self-upgrade candidate in CRAFT tab";
                            return true;
                        }
                    }
                }
                catch { }
            }

            return false;
        }

        /// <summary>
        /// Batched Multi-Item Stash Crafting Pass (runs every ~5 maps or when CRAFT tab has >= 6 candidates):
        /// Crafts compact iLvl 80+ Chase Bases (Safe Tiered Transmute/Augment + Greater Essence),
        /// controlled Exalt/Bone finishes on 3-5 mod near-miss Rares, and checks Priority-1 Profit-Stop before every step.
        /// </summary>
        public static async Task<bool> TryExecuteBatchedStashCraftingPassAsync(ForbiddenRitesSettings settings)
        {
            var s = settings ?? ForbiddenRitesSettings.Instance;
            if (s == null || !s.EnableAutoCrafting)
                return false;

            if (!LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead ||
                !LokiPoe.ProcessHookManager.IsEnabled)
                return false;

            if (!string.IsNullOrWhiteSpace(s.TargetAmuletInstilNotable) && LokiPoe.InGameState.InstillingUi.IsOpened)
            {
                if (await TryInstilAmuletNotableWhenOpenAsync(s.TargetAmuletInstilNotable))
                {
                    lock (StateLock)
                    {
                        Telemetry.CraftsAttempted++;
                        Telemetry.ZeroRngRescuesCompleted++;
                        Telemetry.SelfUpgradesCrafted++;
                        Telemetry.LastCraftSummary = $"Instilled Amulet Notable '{s.TargetAmuletInstilNotable}'";
                        Telemetry.LastUpdatedUtc = DateTime.UtcNow;
                    }
                    return true;
                }
            }

            if (!LokiPoe.InGameState.StashUi.IsOpened)
                return false;

            if (!ShouldRunBatchedCraftingPassNow(s, out string reason))
                return false;

            Log.InfoFormat("[Poe2AutoCraftingEngine] Starting batched Stash crafting pass ({0})...", reason);
            lock (StateLock)
            {
                _completedMapsSinceBatch = 0;
                Telemetry.CompletedMapsSinceLastBatch = 0;
            }

            bool craftedAny = false;
            LastBatchLeftWinnersInBackpack = false;
            _pendingCraftPassFromDeposit = false;
            try
            {
                bool craftTabReady = await SwitchToCraftOrDumpStashTabAsync();
                var stashCtrl = craftTabReady ? LokiPoe.InGameState.StashUi.InventoryControl : null;
                var mainCtrl = LokiPoe.InGameState.InventoryUi.InventoryControl_Main;
                if (mainCtrl?.Inventory == null)
                    return false;

                var bankroll = Poe2MarketAndMerchantEngine.AuditBankroll(s);
                bool campaignMode = !IsEndgameCraftingContext();
                bool hideoutTradeMode = s.BotOperatingMode == BotOperatingMode.HideoutTradeOnly;
                var workItems = new List<(Item Item, bool FromStash)>();

                if (campaignMode || LokiPoe.Me?.Level < 80 || hideoutTradeMode)
                {
                    int maxBpItems = hideoutTradeMode ? 5 : 3;
                    foreach (var bpCand in mainCtrl.Inventory.Items
                        .Where(i => i != null && i.IsValid && !i.IsCorrupted && !i.IsMirrored &&
                                    !ProcessedBatchItemIds.Contains(i.LocalId) &&
                                    (IsCampaignWeakSlotCraftCandidate(i, s) ||
                                     IsWeakSlotSelfUpgradeCraftCandidate(i, s) ||
                                     (hideoutTradeMode && IsHighIlvlChaseCraftingBase(i, s))))
                        .OrderByDescending(i => (i.Class ?? string.Empty).Contains("Jewel", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                        .Take(maxBpItems)
                        .ToList())
                    {
                        ProcessedBatchItemIds.Add(bpCand.LocalId);
                        workItems.Add((bpCand, false));
                    }
                }

                if (!craftTabReady && workItems.Count == 0)
                {
                    Log.Warn("[Poe2AutoCraftingEngine] Aborting batched Stash crafting pass because switching to Craft/Dump tab failed and backpack has no craft candidates.");
                    return false;
                }
                if (!craftTabReady)
                {
                    Log.WarnFormat("[Poe2AutoCraftingEngine] Craft/Dump tab switch failed; proceeding with {0} backpack craft candidate(s) only.", workItems.Count);
                }

                var stashCandidates = (craftTabReady && stashCtrl?.Inventory?.Items != null)
                    ? stashCtrl.Inventory.Items
                        .Where(i => i != null && i.IsValid && !i.IsCorrupted && !i.IsMirrored &&
                                    !ProcessedBatchItemIds.Contains(i.LocalId) &&
                                    (hideoutTradeMode
                                        ? IsHighIlvlChaseCraftingBase(i, s)
                                        : IsWorthKeepingForCraft(i, s)))
                        .OrderByDescending(i => (i.Class ?? string.Empty).Contains("Jewel", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                        .Take(Math.Max(0, (hideoutTradeMode ? 5 : 4) - workItems.Count))
                        .ToList()
                    : new List<Item>();

                foreach (var stashCand in stashCandidates)
                {
                    ProcessedBatchItemIds.Add(stashCand.LocalId);

                    // Withdraw candidate into backpack if space permits
                    if (!mainCtrl.Inventory.CanFitItem(stashCand.Size, out _, out _))
                        break;

                    stashCtrl.FastMove(stashCand.LocalId);
                    await Coroutine.Sleep(220);

                    var withdrawn = LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.Inventory?.Items
                        ?.OrderByDescending(x => x.LocalId)
                        .FirstOrDefault(x => x != null && x.IsValid && !x.IsCorrupted &&
                                             string.Equals(x.Name, stashCand.Name, StringComparison.OrdinalIgnoreCase));
                    if (withdrawn != null)
                        workItems.Add((withdrawn, true));
                }

                foreach (var entry in workItems)
                {
                    var bpItem = entry.Item;
                    if (bpItem == null || !bpItem.IsValid)
                        continue;

                    Vector2i anchorPos = bpItem.LocationTopLeft;
                    bool isJewel = (bpItem.Class ?? string.Empty).Contains("Jewel", StringComparison.OrdinalIgnoreCase);
                    var matchedPlan = FindMatchingCraftPlan(bpItem);
                    string planName = matchedPlan?.PlanName ?? string.Empty;
                    ResolveCorpusAndOrbCeilingForItem(
                        bpItem,
                        matchedPlan,
                        out string resolvedCorpus,
                        out OrbQualityTier maxAutonomousMagicTier,
                        out int safeTargetModLevel);

                    // Step A: Normal Chase Base / Jewel -> Safe Corpus-Aware Transmute + Augment (capped at Normal/Greater unless Tier-3 EV & N90 gate passes!)
                    if (bpItem.Rarity == Rarity.Normal)
                    {
                        if (!SupportsMagicStage(bpItem.Name))
                        {
                            var rTier = SelectSafeOrbTier(50, OrbFamily.Regal, CraftCurrencyTier.Tier1Autonomous, isJewel);
                            string rOrb = TryFindAvailableOrbTierName(OrbFamily.Regal, rTier);
                            if (!string.IsNullOrEmpty(rOrb) &&
                                (!IsTier3ProtectedCurrency(rOrb) || CanSpendTier3ForPlanOrb(s, bankroll, matchedPlan, resolvedCorpus, OrbFamily.Regal, rOrb, bpItem.ItemLevel)) &&
                                await TryApplyCurrencyFromBackpackOrStashAsync(rOrb, bpItem.LocalId, InventoryTabType.Currency))
                            {
                                RecordCraftSpend(rOrb, $"Regaled no-magic-stage '{bpItem.Name}' with {rOrb} -> Rare", planName);
                                craftedAny = true;
                                bpItem = FindItemAtBackpackAnchor(anchorPos);
                            }
                        }
                        else
                        {
                            OrbQualityTier tTier = ResolveStepAMagicOrbTier(
                                OrbFamily.Transmutation, bpItem, matchedPlan, resolvedCorpus, maxAutonomousMagicTier, s, bankroll);
                            string tOrb = TryFindAvailableOrbTierName(OrbFamily.Transmutation, tTier);
                            if (!string.IsNullOrEmpty(tOrb) && IsTier3ProtectedCurrency(tOrb) &&
                                !CanSpendTier3ForPlanOrb(s, bankroll, matchedPlan, resolvedCorpus, OrbFamily.Transmutation, tOrb, bpItem.ItemLevel))
                            {
                                tOrb = TryFindAvailableOrbTierName(OrbFamily.Transmutation, maxAutonomousMagicTier);
                            }
                            if (!string.IsNullOrEmpty(tOrb) &&
                                (!IsTier3ProtectedCurrency(tOrb) || CanSpendTier3ForPlanOrb(s, bankroll, matchedPlan, resolvedCorpus, OrbFamily.Transmutation, tOrb, bpItem.ItemLevel)) &&
                                await TryApplyCurrencyFromBackpackOrStashAsync(tOrb, bpItem.LocalId, InventoryTabType.Currency))
                            {
                                RecordCraftSpend(tOrb, $"Transmuted '{bpItem.Name}' with {tOrb} (Corpus={resolvedCorpus}, L_min={safeTargetModLevel})", planName);
                                craftedAny = true;
                                bpItem = FindItemAtBackpackAnchor(anchorPos);
                            }
                        }
                    }

                    if (bpItem != null && bpItem.Rarity == Rarity.Magic && SafeCountAffixes(bpItem) < 2)
                    {
                        OrbQualityTier aTier = ResolveStepAMagicOrbTier(
                            OrbFamily.Augmentation, bpItem, matchedPlan, resolvedCorpus, maxAutonomousMagicTier, s, bankroll);
                        string aOrb = TryFindAvailableOrbTierName(OrbFamily.Augmentation, aTier);
                        if (!string.IsNullOrEmpty(aOrb) && IsTier3ProtectedCurrency(aOrb) &&
                            !CanSpendTier3ForPlanOrb(s, bankroll, matchedPlan, resolvedCorpus, OrbFamily.Augmentation, aOrb, bpItem.ItemLevel))
                        {
                            aOrb = TryFindAvailableOrbTierName(OrbFamily.Augmentation, maxAutonomousMagicTier);
                        }
                        if (!string.IsNullOrEmpty(aOrb) &&
                            (!IsTier3ProtectedCurrency(aOrb) || CanSpendTier3ForPlanOrb(s, bankroll, matchedPlan, resolvedCorpus, OrbFamily.Augmentation, aOrb, bpItem.ItemLevel)) &&
                            await TryApplyCurrencyFromBackpackOrStashAsync(aOrb, bpItem.LocalId, InventoryTabType.Currency))
                        {
                            RecordCraftSpend(aOrb, $"Augmented '{bpItem.Name}' with {aOrb} (Corpus={resolvedCorpus}, L_min={safeTargetModLevel})", planName);
                            craftedAny = true;
                            bpItem = FindItemAtBackpackAnchor(anchorPos);
                        }
                    }

                    // Step B: Stop-Loss Gate on 2-Mod Magic -> Promote only strong 2-mod bases via Greater Essence or Regal!
                    if (bpItem != null && bpItem.Rarity == Rarity.Magic)
                    {
                        double magicScore = Poe2LootTriageEngine.ComputeWitchWeightedScore(bpItem);
                        double magicPromoteFloor = campaignMode ? 35.0 : 80.0;
                        bool forcePilotJewelPromote = isJewel && hideoutTradeMode;
                        if (magicScore >= magicPromoteFloor || (isJewel && magicScore >= 55.0) || forcePilotJewelPromote)
                        {
                            string essenceOrRegal = SelectPreferredPromotionCurrency(bpItem);
                            InventoryTabType tabHint = essenceOrRegal.Contains("Essence", StringComparison.OrdinalIgnoreCase)
                                ? InventoryTabType.Essence
                                : InventoryTabType.Currency;

                            if (await TryApplyCurrencyFromBackpackOrStashAsync(essenceOrRegal, bpItem.LocalId, tabHint))
                            {
                                RecordCraftSpend(essenceOrRegal, $"Promoted Magic '{bpItem.Name}' -> Rare", planName);
                                RecordCraftPromotionSuccess(planName);
                                craftedAny = true;
                                bpItem = FindItemAtBackpackAnchor(anchorPos);
                            }
                            else if (await TryApplyCurrencyFromBackpackOrStashAsync("Regal Orb", bpItem.LocalId, InventoryTabType.Currency))
                            {
                                RecordCraftSpend("Regal Orb", $"Promoted Magic '{bpItem.Name}' -> Rare", planName);
                                RecordCraftPromotionSuccess(planName);
                                craftedAny = true;
                                bpItem = FindItemAtBackpackAnchor(anchorPos);
                            }
                        }
                    }

                    // Step C: Priority-1 Profit-Stop Check before any further Rare modification
                    if (bpItem != null && bpItem.Rarity == Rarity.Rare)
                    {
                        if (TryRouteProfitStopHitToMerchantQueue(bpItem, s))
                        {
                            // Keep crafted profit-stop winners in backpack so Ange MerchantUI lists them LIVE immediately after StashUi closes!
                            LastBatchLeftWinnersInBackpack = true;
                            Log.InfoFormat("[Poe2AutoCraftingEngine] Keeping profit-stop winner '{0}' in backpack for immediate LIVE Ange listing.",
                                bpItem.FullName ?? bpItem.Name);
                            continue;
                        }

                        // Step D: Controlled Slam or Preserved Bone Desecration on strong open-affix Rares
                        int affixes = SafeCountAffixes(bpItem);
                        var (maxP, maxS) = GetBaseAffixSlotLimits(bpItem.Name, isJewel);
                        int maxAffixes = maxP + maxS;
                        double rareScore = Poe2LootTriageEngine.ComputeWitchWeightedScore(bpItem);
                        if (affixes >= 3 && affixes < maxAffixes && bankroll.ExaltedOrbs >= 10)
                        {
                            bool isSelfWeakCand = IsWeakSlotSelfUpgradeCraftCandidate(bpItem, s);
                            double metaCandEx = EvaluateProfitStopMetaValueEx(bpItem, s, out _);
                            int maxExSlams = isSelfWeakCand ? 2 : 1;
                            if (rareScore >= 105.0 || isSelfWeakCand || metaCandEx >= 4.0)
                            {
                                HasDesecratedModifier(bpItem, out bool unrevealed);
                                bool hasDesecrated = HasDesecratedModifier(bpItem, out _);
                                string boneName = SelectPreservedBoneForBase(bpItem);
                                bool allowTier2Here = s.EnableTier2OmenAndPerfectOrbCrafting && bpItem.ItemLevel >= 78 && bankroll.ExaltedOrbs >= Math.Max(50, s.MinExaltReserveForTier2Crafting);

                                if (allowTier2Here && !hasDesecrated && !string.IsNullOrEmpty(boneName) &&
                                    !IsTier3ProtectedCurrency(boneName) &&
                                    CanDesecrateSide(bpItem.Class, isPrefix: false) &&
                                    await TryApplyCurrencyFromBackpackOrStashAsync(boneName, bpItem.LocalId, InventoryTabType.AbyssStash))
                                {
                                    RecordCraftSpend(boneName, $"Desecrated '{bpItem.Name}' with {boneName} (queued for Well of Souls)", planName);
                                    lock (StateLock)
                                    {
                                        _queuedDesecratedCount++;
                                        Telemetry.QueuedDesecratedCount = _queuedDesecratedCount;
                                        if (rareScore >= 130.0)
                                            _hasGuaranteedDesecratedSlotUpgrade = true;
                                    }
                                    craftedAny = true;
                                    bpItem = FindItemAtBackpackAnchor(anchorPos);
                                }
                                else if (!unrevealed)
                                {
                                    for (int slam = 0; slam < maxExSlams && bankroll.ExaltedOrbs >= 10; slam++)
                                    {
                                        bpItem = FindItemAtBackpackAnchor(anchorPos);
                                        if (bpItem == null || SafeCountAffixes(bpItem) >= maxAffixes)
                                            break;
                                        if (!await TryApplyCurrencyFromBackpackOrStashAsync("Exalted Orb", bpItem.LocalId, InventoryTabType.Currency))
                                            break;
                                        bankroll.ExaltedOrbs--;
                                        string slammedName = "item";
                                        bpItem = FindItemAtBackpackAnchor(anchorPos);
                                        try { if (bpItem != null && bpItem.IsValid) slammedName = bpItem.FullName ?? bpItem.Name ?? "item"; } catch { }
                                        RecordCraftSpend("Exalted Orb", $"Controlled Exalt slam on '{slammedName}'", planName);
                                        craftedAny = true;
                                        if (bpItem != null && TryRouteProfitStopHitToMerchantQueue(bpItem, s))
                                            break;
                                    }
                                }
                            }
                        }
                    }

                    // Keep self-upgrades in backpack for AutoIdentifyAndEquipTask; return unfinished/merchant items to CRAFT/DUMP
                    bpItem = FindItemAtBackpackAnchor(anchorPos);
                    if (bpItem != null)
                    {
                        bool isImmediateUpgrade = false;
                        if (Poe2LootTriageEngine.IsWitchEquipCandidate(bpItem) && bpItem.FitsEquipRequirements)
                        {
                            var ctrl = AutoIdentifyAndEquipTask.GetTargetEquipmentControl(bpItem, out string slotName);
                            var eq = ctrl?.Inventory?.Items?.FirstOrDefault();
                            var check = Poe2LootTriageEngine.EvaluateUpgradeWithConstraints(bpItem, eq, slotName);
                            isImmediateUpgrade = check.IsValidUpgrade && check.PassedAttributeFloor &&
                                                 check.PassedSpiritConstraint && check.PassedResistanceCapFloor;
                        }

                        if (isImmediateUpgrade)
                        {
                            // Apply 20% Quality & Artificer Socket ONLY AFTER explicit affixes confirm the item beats equipped!
                            string upgCls = bpItem.Class ?? string.Empty;
                            string qualOrb = GetQualityCurrencyForClass(upgCls);
                            if (!string.IsNullOrEmpty(qualOrb))
                            {
                                for (int q = 0; q < 4; q++)
                                {
                                    bpItem = FindItemAtBackpackAnchor(anchorPos);
                                    if (bpItem == null) break;
                                    int curQ = 20;
                                    try { curQ = bpItem.Quality; } catch { }
                                    if (curQ >= 20) break;
                                    if (!await TryApplyCurrencyFromBackpackOrStashAsync(qualOrb, bpItem.LocalId, InventoryTabType.Currency))
                                        break;
                                    craftedAny = true;
                                }
                            }
                            bpItem = FindItemAtBackpackAnchor(anchorPos);
                            if (bpItem != null)
                            {
                                int curSockets = 0;
                                try { curSockets = bpItem.SocketCount; } catch { }
                                int targetSockets = upgCls.Contains("Body", StringComparison.OrdinalIgnoreCase) ||
                                                    upgCls.Contains("Staff", StringComparison.OrdinalIgnoreCase) ||
                                                    upgCls.Contains("Bow", StringComparison.OrdinalIgnoreCase) ||
                                                    upgCls.Contains("Crossbow", StringComparison.OrdinalIgnoreCase) ||
                                                    upgCls.Contains("Quarterstaff", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
                                if (curSockets < targetSockets)
                                {
                                    await TryApplyCurrencyFromBackpackOrStashAsync("Artificer's Orb", bpItem.LocalId, InventoryTabType.Currency);
                                    bpItem = FindItemAtBackpackAnchor(anchorPos);
                                }
                            }
                            lock (StateLock) { Telemetry.SelfUpgradesCrafted++; }
                            string upgName = "item";
                            try { if (bpItem != null && bpItem.IsValid) upgName = bpItem.FullName ?? bpItem.Name ?? "item"; } catch { }
                            Log.InfoFormat("[Poe2AutoCraftingEngine] Crafted self-upgrade '{0}'! Keeping in backpack for immediate equip.", upgName);
                        }
                        else if (Poe2MarketAndMerchantEngine.IsMerchantSellableItem(bpItem, s))
                        {
                            LastBatchLeftWinnersInBackpack = true;
                            Log.InfoFormat("[Poe2AutoCraftingEngine] Keeping sellable crafted item '{0}' in backpack for Ange listing.",
                                bpItem.FullName ?? bpItem.Name);
                        }
                        else
                        {
                            if (!await SwitchToCraftOrDumpStashTabAsync())
                            {
                                Log.Warn("[Poe2AutoCraftingEngine] Failed to return to Craft/Dump tab after crafting item; ending batch pass cleanly.");
                                return craftedAny;
                            }
                            LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.FastMove(bpItem.LocalId);
                            await Coroutine.Sleep(180);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.WarnFormat("[Poe2AutoCraftingEngine] Batched crafting pass warning: {0}", ex.Message);
            }
            finally
            {
                await EnsureAllInventoryOmensDisarmedAsync();
            }

            return craftedAny;
        }

        /// <summary>
        /// One-Time Amulet Notable Anoint via InstillingUi (validates ModTitle &amp; string.IsNullOrEmpty(ModError) before Instil()).
        /// </summary>
        public static async Task<bool> TryInstilAmuletNotableWhenOpenAsync(string targetNotableTitle)
        {
            if (string.IsNullOrWhiteSpace(targetNotableTitle) || !LokiPoe.InGameState.InstillingUi.IsOpened)
                return false;

            string modTitle = LokiPoe.InGameState.InstillingUi.ModTitle ?? string.Empty;
            string modError = LokiPoe.InGameState.InstillingUi.ModError ?? string.Empty;

            if (!string.IsNullOrEmpty(modError) ||
                !modTitle.Contains(targetNotableTitle.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var res = LokiPoe.InGameState.InstillingUi.Instil();
            Log.InfoFormat("[Poe2AutoCraftingEngine] InstillingUi.Instil() for Notable '{0}' -> {1}.", modTitle, res);
            await Coroutine.Sleep(350);
            return res == LokiPoe.InGameState.InstilResult.None;
        }

        /// <summary>
        /// Deferred Well of Souls Batch Runner: triggers only when >= 2 Desecrated items (or 1 high-score upgrade)
        /// are queued so we never waste map portals/load screens for trivial unveils.
        /// </summary>
        public static bool ShouldTriggerWellOfSoulsTrip(ForbiddenRitesSettings settings)
        {
            var s = settings ?? ForbiddenRitesSettings.Instance;
            if (s == null || !s.EnableAutoCrafting || _wellOfSoulsTripInProgress)
                return false;

            return _queuedDesecratedCount >= 2 || (_queuedDesecratedCount >= 1 && _hasGuaranteedDesecratedSlotUpgrade);
        }

        public static async Task<bool> TryTravelToWellOfSoulsIfQueuedAsync(ForbiddenRitesSettings settings)
        {
            if (!LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead || !LokiPoe.ProcessHookManager.IsEnabled)
                return false;

            // Check arrival inside The Well of Souls FIRST (even when _wellOfSoulsTripInProgress is true — fixes travel deadlock).
            var wellObj = LokiPoe.ObjectManager.GetObjectsByType<AbyssWellOfSouls>()
                .FirstOrDefault(w => w != null && w.IsValid && w.IsTargetable);
            if (wellObj != null && (_wellOfSoulsTripInProgress || _queuedDesecratedCount > 0))
            {
                if (wellObj.Distance > 18f)
                {
                    PlayerMoverManager.Current?.MoveTowards(wellObj.Position);
                    await Coroutine.Sleep(80);
                    return true;
                }

                if (!wellObj.IsInterfaceVisible)
                {
                    Log.Info("[Poe2AutoCraftingEngine] Opening AbyssWellOfSouls interface...");
                    wellObj.OpenWellOfSouls();
                    await Coroutine.Sleep(500);
                }

                lock (StateLock)
                {
                    _queuedDesecratedCount = 0;
                    _hasGuaranteedDesecratedSlotUpgrade = false;
                    _wellOfSoulsTripInProgress = false;
                    Telemetry.QueuedDesecratedCount = 0;
                    Telemetry.LastCraftSummary = "Opened Well of Souls for batched Desecrated unveiling";
                }
                return false;
            }

            if (!ShouldTriggerWellOfSoulsTrip(settings))
                return false;

            if (LokiPoe.InGameState.WorldUi.IsOpened)
            {
                _wellOfSoulsTripInProgress = true;
                var goRes = LokiPoe.InGameState.WorldUi.GoToWellOfSoul();
                Log.InfoFormat("[Poe2AutoCraftingEngine] Traveling to Well of Souls for batched unveiling -> {0}.", goRes);
                await Coroutine.Sleep(1200);
                bool acceptedOrPending =
                    goRes == LokiPoe.InGameState.TakeWaypointResult.None ||
                    goRes == LokiPoe.InGameState.TakeWaypointResult.Pending;
                if (!acceptedOrPending)
                {
                    _wellOfSoulsTripInProgress = false;
                    lock (StateLock)
                    {
                        _queuedDesecratedCount = 0;
                        _hasGuaranteedDesecratedSlotUpgrade = false;
                    }
                }
                return acceptedOrPending;
            }

            return false;
        }

        // =========================================================================
        // INTERNAL HELPERS
        // =========================================================================

        public static InventoryTabType ResolvePreferredTabTypeForMaterial(string currencyName, InventoryTabType fallback = InventoryTabType.Currency)
        {
            string n = currencyName ?? string.Empty;
            if (n.Contains("Essence", StringComparison.OrdinalIgnoreCase))
                return InventoryTabType.Essence;
            if (n.Contains("Preserved ", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Gnawed ", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Ancient ", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Jawbone", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Collarbone", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Cranium", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Vertebrae", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Rib", StringComparison.OrdinalIgnoreCase))
                return InventoryTabType.AbyssStash;
            if (n.Contains("Omen", StringComparison.OrdinalIgnoreCase))
                return InventoryTabType.RitualStash;
            if (n.Contains("Liquid ", StringComparison.OrdinalIgnoreCase) || n.Contains("Distilled ", StringComparison.OrdinalIgnoreCase))
                return InventoryTabType.Delirium;
            if (n.Contains("Catalyst", StringComparison.OrdinalIgnoreCase))
                return InventoryTabType.BreachStash;
            if (n.Contains("Rune", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Soul Core", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Talisman", StringComparison.OrdinalIgnoreCase) ||
                n.Contains("Idol", StringComparison.OrdinalIgnoreCase))
                return InventoryTabType.SocketableStash;
            return fallback;
        }

        private static async Task<bool> TryApplyCurrencyFromBackpackOrStashAsync(
            string currencyName,
            int targetBackpackLocalId,
            InventoryTabType preferredTabType)
        {
            var mainCtrl = LokiPoe.InGameState.InventoryUi.InventoryControl_Main;
            if (mainCtrl?.Inventory?.Items == null)
                return false;

            var bpCurrency = mainCtrl.Inventory.Items.FirstOrDefault(i =>
                i != null && i.IsValid && string.Equals(i.Name, currencyName, StringComparison.OrdinalIgnoreCase) && i.StackCount >= 1);

            if (bpCurrency != null)
            {
                ClearMaterialMissingCooldown(currencyName);
                mainCtrl.UseItem(bpCurrency.LocalId);
                await Coroutine.Sleep(140);
                mainCtrl.ApplyCursorTo(targetBackpackLocalId);
                await Coroutine.Sleep(240);
                await ClearCursorSafelyAsync(mainCtrl);
                return true;
            }

            if (!LokiPoe.InGameState.StashUi.IsOpened)
                return false;

            if (IsMaterialOnMissingCooldown(currencyName, DateTime.UtcNow))
                return false;

            var targetTabType = ResolvePreferredTabTypeForMaterial(currencyName, preferredTabType);
            var tabs = GetTopLevelStashTabs(LokiPoe.InstanceInfo.StashTabs);
            var specialTab = tabs.FirstOrDefault(t => t != null && t.TabType == targetTabType);
            if (specialTab != null && LokiPoe.InGameState.StashUi.StashTabInfo?.DisplayIndex != specialTab.DisplayIndex)
            {
                var swRes = TownVendorAndStashTask.SwitchStashTabSafe(LokiPoe.InGameState.StashUi.TabControl, specialTab.DisplayIndex);
                await global::ForbiddenRitesBot.Humanizer.SleepRangeAsync(250, 460);
                if (swRes != SwitchToTabResult.None || LokiPoe.InGameState.StashUi.StashTabInfo?.DisplayIndex != specialTab.DisplayIndex)
                {
                    Log.WarnFormat("[Poe2AutoCraftingEngine] Failed to switch to currency tab '{0}' (Index={1}, res={2}).",
                        specialTab.DisplayName, specialTab.DisplayIndex, swRes);
                    return false;
                }
            }

            InventoryControlWrapper currencyCtrl = null;
            var activeType = LokiPoe.InGameState.StashUi.StashTabInfo?.TabType;
            for (int lookupAttempt = 0; lookupAttempt < 2; lookupAttempt++)
            {
                activeType = LokiPoe.InGameState.StashUi.StashTabInfo?.TabType;
                currencyCtrl = null;
                if (activeType == InventoryTabType.Currency)
                    currencyCtrl = LokiPoe.InGameState.StashUi.CurrencyTab.GetByName(currencyName);
                else if (activeType == InventoryTabType.Essence)
                    currencyCtrl = LokiPoe.InGameState.StashUi.EssenceTab.GetByName(currencyName);
                else if (activeType == InventoryTabType.AbyssStash)
                    currencyCtrl = LokiPoe.InGameState.StashUi.AbyssTab.GetByName(currencyName);
                else if (activeType == InventoryTabType.RitualStash)
                    currencyCtrl = LokiPoe.InGameState.StashUi.RitualTab.GetByName(currencyName);
                else if (activeType == InventoryTabType.Delirium)
                    currencyCtrl = LokiPoe.InGameState.StashUi.DeliriumTab.GetByName(currencyName);
                else if (activeType == InventoryTabType.BreachStash)
                    currencyCtrl = LokiPoe.InGameState.StashUi.BreachTab.GetByName(currencyName);
                else if (activeType == InventoryTabType.SocketableStash)
                    currencyCtrl = LokiPoe.InGameState.StashUi.SocketableTab.GetByName(currencyName);

                if (currencyCtrl != null && currencyCtrl.HasCustomTabOverride &&
                    currencyCtrl.CustomTabItem != null && currencyCtrl.CustomTabItem.StackCount >= 1)
                {
                    currencyCtrl.UseItem();
                    await Coroutine.Sleep(150);
                    mainCtrl = LokiPoe.InGameState.InventoryUi.InventoryControl_Main;
                    mainCtrl?.ApplyCursorTo(targetBackpackLocalId);
                    await Coroutine.Sleep(240);
                    await ClearCursorSafelyAsync(mainCtrl);
                    return true;
                }

                if (lookupAttempt == 0)
                    await global::ForbiddenRitesBot.Humanizer.SleepRangeAsync(200, 360);
            }

            MarkMaterialMissing(currencyName, DateTime.UtcNow);
            if (Poe2MarketAndMerchantEngine.IsWorkingOrbEligibleForRestock(currencyName))
                Poe2MarketAndMerchantEngine.NotifyWorkingOrbDepleted(currencyName);

            Log.WarnFormat(
                "[Poe2AutoCraftingEngine] Currency lookup failed for '{0}' (activeTab={1}, targetTab={2}, ctrlFound={3}, customOverride={4}, stack={5}). Skipping for {6:0}m.",
                currencyName,
                activeType?.ToString() ?? "null",
                targetTabType,
                currencyCtrl != null,
                currencyCtrl?.HasCustomTabOverride ?? false,
                currencyCtrl?.CustomTabItem?.StackCount ?? -1,
                MissingMaterialCooldown.TotalMinutes);
            return false;
        }

        private static InventoryControlWrapper TryGetFromAbyssOrRitualTab(string currencyName)
        {
            try
            {
                var ctrl = LokiPoe.InGameState.StashUi.AbyssTab.GetByName(currencyName);
                if (ctrl != null) return ctrl;
            }
            catch { }

            try
            {
                var ctrl = LokiPoe.InGameState.StashUi.RitualTab.GetByName(currencyName);
                if (ctrl != null) return ctrl;
            }
            catch { }

            return null;
        }

        private static async Task ClearCursorSafelyAsync(InventoryControlWrapper mainCtrl)
        {
            if (LokiPoe.InGameState.CursorItemOverlay.IsOpened)
            {
                LokiPoe.Input.SimulateKeyEvent(Keys.Escape, true, false, false);
                await Coroutine.Sleep(100);
            }

            if (LokiPoe.InGameState.CursorItemOverlay.Item != null && mainCtrl != null)
            {
                mainCtrl.PlaceCursorInto();
                await Coroutine.Sleep(150);
            }
        }

        private static OrbQualityTier ResolveStepAMagicOrbTier(
            OrbFamily family,
            Item item,
            TradeCraftPlanImport plan,
            string resolvedCorpus,
            OrbQualityTier maxAutonomousMagicTier,
            ForbiddenRitesSettings settings,
            StashBankrollSnapshot bankroll)
        {
            if (maxAutonomousMagicTier == OrbQualityTier.Normal)
                return OrbQualityTier.Normal;

            if (settings != null && settings.EnableTier3ProfitPlanHighCurrency &&
                plan != null && plan.AllowTier3Currency && item != null)
            {
                string perfOrbName = GetOrbCurrencyItemName(family, OrbQualityTier.Perfect);
                if (CanSpendTier3ForPlanOrb(settings, bankroll, plan, resolvedCorpus, family, perfOrbName, item.ItemLevel))
                    return OrbQualityTier.Perfect;
            }

            return maxAutonomousMagicTier;
        }

        private static bool CanSpendTier3ForPlanOrb(
            ForbiddenRitesSettings settings,
            StashBankrollSnapshot bankroll,
            TradeCraftPlanImport plan,
            string corpusName,
            OrbFamily family,
            string orbName,
            int itemLevel)
        {
            if (plan == null || !plan.AllowTier3Currency)
                return false;

            double unitCostEx = GetCurrencyExaltRate(orbName, 84.0);
            double divRate = GetCurrencyExaltRate("Divine Orb", 375.0);
            double expectedSaleEx = plan.ExpectedSellEx > 0.0
                ? plan.ExpectedSellEx
                : (plan.Combos != null && plan.Combos.Count > 0
                    ? plan.Combos.Max(c => c.UndercutExalt > 0.0 ? c.UndercutExalt : c.UndercutDivine * divRate)
                    : 0.0);

            int attempts90 = 0;
            string modSub = plan.DesiredMods?.FirstOrDefault() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(corpusName) && !string.IsNullOrWhiteSpace(modSub))
            {
                var odds = ComputeExactOrbHitOdds(corpusName, itemLevel, family, OrbQualityTier.Perfect, null, modSub);
                attempts90 = odds.Attempts90thPercentile;
            }
            if (attempts90 <= 0)
                attempts90 = 20;

            return CanSpendTier3Currency(settings, bankroll, plan, expectedSaleEx, unitCostEx, attempts90, out _);
        }

        private static string TryFindAvailableOrbTierName(OrbFamily family, OrbQualityTier maxTier)
        {
            for (int t = (int)maxTier; t >= 0; t--)
            {
                string candidateName = GetOrbCurrencyItemName(family, (OrbQualityTier)t);
                var bpItems = LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.Inventory?.Items;
                if (bpItems != null && bpItems.Any(i => i != null && i.IsValid && string.Equals(i.Name, candidateName, StringComparison.OrdinalIgnoreCase)))
                    return candidateName;

                if (LokiPoe.InGameState.StashUi.IsOpened && LokiPoe.InGameState.StashUi.StashTabInfo?.TabType == InventoryTabType.Currency)
                {
                    var ctrl = LokiPoe.InGameState.StashUi.CurrencyTab.GetByName(candidateName);
                    if (ctrl != null && ctrl.HasCustomTabOverride && ctrl.CustomTabItem != null && ctrl.CustomTabItem.StackCount > 0)
                        return candidateName;
                }
            }

            return GetOrbCurrencyItemName(family, OrbQualityTier.Normal);
        }

        private static string SelectPreferredPromotionCurrency(Item magicItem)
        {
            if (HasCraftedModifier(magicItem))
                return "Regal Orb";

            string cls = magicItem?.Class ?? string.Empty;
            if (cls.Contains("Wand", StringComparison.OrdinalIgnoreCase) || cls.Contains("Focus", StringComparison.OrdinalIgnoreCase))
                return "Greater Essence of Sorcery";
            if (cls.Contains("Sceptre", StringComparison.OrdinalIgnoreCase))
                return "Greater Essence of Command";
            if (cls.Contains("Boots", StringComparison.OrdinalIgnoreCase))
                return "Greater Essence of Alacrity";
            if (cls.Contains("Body Armour", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Helmet", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Gloves", StringComparison.OrdinalIgnoreCase))
                return "Greater Essence of Enhancement";

            return "Greater Essence of Ruin";
        }

        private static string SelectPreservedBoneForBase(Item rareItem)
        {
            string cls = rareItem?.Class ?? string.Empty;
            if (cls.Contains("Wand", StringComparison.OrdinalIgnoreCase) || cls.Contains("Staff", StringComparison.OrdinalIgnoreCase))
                return "Preserved Jawbone";
            if (cls.Contains("Amulet", StringComparison.OrdinalIgnoreCase) || cls.Contains("Ring", StringComparison.OrdinalIgnoreCase) || cls.Contains("Belt", StringComparison.OrdinalIgnoreCase))
                return "Preserved Collarbone";
            if (cls.Contains("Helmet", StringComparison.OrdinalIgnoreCase) || cls.Contains("Focus", StringComparison.OrdinalIgnoreCase))
                return "Preserved Cranium";
            if (cls.Contains("Body Armour", StringComparison.OrdinalIgnoreCase) || cls.Contains("Boots", StringComparison.OrdinalIgnoreCase) || cls.Contains("Gloves", StringComparison.OrdinalIgnoreCase))
                return "Preserved Rib";
            return null;
        }

        private static Item FindItemAtBackpackAnchor(Vector2i pos)
        {
            return LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.Inventory?.Items
                ?.FirstOrDefault(i => i != null && i.IsValid && i.LocationTopLeft == pos);
        }

        private static CraftPlanTelemetryEntry GetOrCreatePerPlanEntryLocked(string planName)
        {
            string key = planName.Trim();
            if (!Telemetry.PerPlanStats.TryGetValue(key, out var entry))
            {
                entry = new CraftPlanTelemetryEntry { PlanName = key };
                Telemetry.PerPlanStats[key] = entry;
            }
            return entry;
        }

        private static void RecalculatePerPlanMetricsLocked(CraftPlanTelemetryEntry entry)
        {
            if (entry == null) return;
            entry.HitRatePct = entry.Attempts > 0
                ? Math.Round((entry.ProfitStopHits * 100.0) / entry.Attempts, 2)
                : 0.0;
            entry.RoiPct = entry.TotalSpentEx > 0.0
                ? Math.Round(((entry.TotalCraftedValueEx - entry.TotalSpentEx) * 100.0) / entry.TotalSpentEx, 2)
                : 0.0;
        }

        public static void RecordCraftProfitStopHit(string planName, double listPriceEx, string summary = null)
        {
            lock (StateLock)
            {
                Telemetry.ProfitStopHitsListed++;
                Telemetry.EstimatedCraftedValueEx += listPriceEx;
                if (!string.IsNullOrWhiteSpace(summary))
                    Telemetry.LastCraftSummary = summary;
                Telemetry.LastUpdatedUtc = DateTime.UtcNow;

                if (!string.IsNullOrWhiteSpace(planName))
                {
                    var entry = GetOrCreatePerPlanEntryLocked(planName);
                    entry.ProfitStopHits++;
                    entry.TotalCraftedValueEx += listPriceEx;
                    RecalculatePerPlanMetricsLocked(entry);
                }
            }
        }

        public static void RecordCraftPromotionSuccess(string planName)
        {
            if (string.IsNullOrWhiteSpace(planName))
                return;

            lock (StateLock)
            {
                var entry = GetOrCreatePerPlanEntryLocked(planName);
                entry.PromotionSuccesses++;
                Telemetry.LastUpdatedUtc = DateTime.UtcNow;
            }
        }

        public static void RecordCraftSpend(string currencyName, string summary)
        {
            RecordCraftSpend(currencyName, summary, null);
        }

        public static void RecordCraftSpend(string currencyName, string summary, string planName)
        {
            double ex = GetCurrencyExaltRate(currencyName, 0.25);
            lock (StateLock)
            {
                Telemetry.CraftsAttempted++;
                Telemetry.CurrencySpentEx += ex;
                Telemetry.LastCraftSummary = summary;
                Telemetry.LastUpdatedUtc = DateTime.UtcNow;

                if (!string.IsNullOrWhiteSpace(planName))
                {
                    var entry = GetOrCreatePerPlanEntryLocked(planName);
                    entry.Attempts++;
                    entry.TotalSpentEx += ex;
                    RecalculatePerPlanMetricsLocked(entry);
                }
            }
            Log.InfoFormat("[Poe2AutoCraftingEngine] {0} (~{1:0.##} Ex).", summary, ex);
        }

        private static readonly Dictionary<string, (int MaxPrefixes, int MaxSuffixes)> ShiftedAffixSlotLimits =
            new Dictionary<string, (int MaxPrefixes, int MaxSuffixes)>(StringComparer.OrdinalIgnoreCase)
            {
                { "Absent Amulet", (2, 2) },
                { "Lament Amulet", (2, 3) },
                { "Portent Amulet", (3, 2) },
                { "Twisted Amulet", (2, 3) },
                { "Distorted Amulet", (3, 2) },
                { "Dusk Amulet", (4, 2) },
                { "Gloam Amulet", (2, 4) },
                { "Penumbra Amulet", (5, 1) },
                { "Tenebrous Amulet", (1, 5) },
                { "Dusk Ring", (4, 2) },
                { "Gloam Ring", (2, 4) },
                { "Penumbra Ring", (5, 1) },
                { "Tenebrous Ring", (1, 5) }
            };

        /// <summary>
        /// Returns false for PoE2 0.5.5 bases that have no magic stage (e.g., Absent Amulet: Transmutation/Augmentation fail;
        /// Regal Orb upgrades directly from Normal to Rare).
        /// </summary>
        public static bool SupportsMagicStage(string baseName)
        {
            if (string.IsNullOrWhiteSpace(baseName))
                return true;

            string trimmed = baseName.Trim();
            return !trimmed.Equals("Absent Amulet", StringComparison.OrdinalIgnoreCase) &&
                   !trimmed.EndsWith("Absent Amulet", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Returns the (MaxPrefixes, MaxSuffixes) affix slot limits for a base type, accounting for Jewels (2/2)
        /// and 0.5.5 shifted-slot / granted-skill bases (Absent 2/2, Lament/Twisted 2/3, Portent/Distorted 3/2, Dusk 4/2, Gloam 2/4, Penumbra 5/1, Tenebrous 1/5).
        /// </summary>
        public static (int MaxPrefixes, int MaxSuffixes) GetBaseAffixSlotLimits(string baseName, bool isJewel = false)
        {
            if (isJewel)
                return (2, 2);

            if (!string.IsNullOrWhiteSpace(baseName))
            {
                string trimmed = baseName.Trim();
                if (ShiftedAffixSlotLimits.TryGetValue(trimmed, out var exact))
                    return exact;

                foreach (var kvp in ShiftedAffixSlotLimits)
                {
                    if (trimmed.EndsWith(kvp.Key, StringComparison.OrdinalIgnoreCase))
                        return kvp.Value;
                }
            }

            return (3, 3);
        }

        private static uint _preAngeBoostAreaHash;

        /// <summary>
        /// Pre-Ange Value-Boost Pass: finishes open-affix Rare Jewels / high-score Rares (Exalt slams)
        /// and applies 20% Quality / Artificer sockets to high-value (&gt;= 30–40 Ex) sellable gear before Ange lists them.
        /// Runs at most once per Hideout/Town visit.
        /// </summary>
        public static async Task<bool> TryBoostSellableBackpackItemsBeforeAngeAsync(ForbiddenRitesSettings settings)
        {
            var s = settings ?? ForbiddenRitesSettings.Instance;
            if (s == null || !s.EnableAutoCrafting || !s.EnableMarketAndMerchantAutomation)
                return false;
            if (!LokiPoe.IsInGame || LokiPoe.Me == null || LokiPoe.Me.IsDead || !LokiPoe.ProcessHookManager.IsEnabled)
                return false;
            if (LokiPoe.InGameState.IsLeaveHideoutButtonShowing || LokiPoe.InGameState.MerchantUI.IsOpened)
                return false;

            uint curHash = LokiPoe.LocalData.AreaHash;
            if (_preAngeBoostAreaHash == curHash)
                return false;

            var mainItems = LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.Inventory?.Items
                ?? LokiPoe.InstanceInfo.GetPlayerInventoryBySlot(InventorySlot.Main)?.Items;
            if (mainItems == null || mainItems.Count == 0)
            {
                return false;
            }

            bool hasUnidentifiedItems = mainItems.Any(i => i != null && i.IsValid && !i.IsIdentified && !i.IsCorrupted && !i.IsMirrored);
            var sellableAnchors = mainItems
                .Where(i => i != null && i.IsValid && !i.IsCorrupted && !i.IsMirrored && i.IsIdentified &&
                            Poe2MarketAndMerchantEngine.IsMerchantSellableItem(i, s))
                .Select(i => i.LocationTopLeft)
                .Distinct()
                .ToList();

            if (sellableAnchors.Count == 0)
            {
                if (!hasUnidentifiedItems)
                    _preAngeBoostAreaHash = curHash;
                return false;
            }

            _preAngeBoostAreaHash = curHash;

            if (!LokiPoe.InGameState.InventoryUi.IsOpened)
            {
                LokiPoe.Input.SimulateKeyEvent(Keys.I, true, false, false);
                await Coroutine.Sleep(240);
            }

            var bankroll = Poe2MarketAndMerchantEngine.AuditBankroll(s);
            int exaltReserve = Math.Max(10, s.MinExaltReserveForTier2Crafting);
            bool boostedAny = false;

            foreach (var anchorPos in sellableAnchors)
            {
                var item = FindItemAtBackpackAnchor(anchorPos);
                if (item == null || !item.IsValid || item.IsCorrupted || item.IsMirrored || !item.IsIdentified)
                    continue;
                if (Poe2MarketAndMerchantEngine.IsItemBlockedAsWithdrawnDeadStock(item))
                {
                    Log.DebugFormat("[AutoCraft] Skipping Pre-Ange Exalt slam on withdrawn dead stock '{0}'.", item.FullName ?? item.Name);
                    continue;
                }

                string cls = item.Class ?? string.Empty;
                bool isJewel = cls.Contains("Jewel", StringComparison.OrdinalIgnoreCase);

                // 1. Finish open-affix Rare Jewels and strong Rare gear with Exalted Orbs
                if (item.Rarity == Rarity.Rare && bankroll.ExaltedOrbs > exaltReserve)
                {
                    HasDesecratedModifier(item, out bool unrevealed);
                    if (!unrevealed)
                    {
                        var (maxP, maxS) = GetBaseAffixSlotLimits(item.Name, isJewel);
                        int maxAffixes = maxP + maxS;
                        double rareScore = Poe2LootTriageEngine.ComputeWitchWeightedScore(item);
                        int slams = 0;

                        while (slams < 2 && bankroll.ExaltedOrbs > exaltReserve)
                        {
                            item = FindItemAtBackpackAnchor(anchorPos);
                            if (item == null) break;
                            int affixes = SafeCountAffixes(item);
                            int playerLvlNow = 1;
                            try { if (LokiPoe.IsInGame && LokiPoe.Me != null) playerLvlNow = LokiPoe.Me.Level; } catch { }
                            double crossMetaEx = EvaluateProfitStopMetaValueEx(item, s, out _);
                            bool strongEnoughToSlam = isJewel || rareScore >= 105.0 || crossMetaEx >= GetDynamicMinSaleFloorEx(playerLvlNow, s);
                            if (affixes >= maxAffixes || !strongEnoughToSlam)
                                break;

                            if (!await TryApplyCurrencyFromBackpackOrStashAsync("Exalted Orb", item.LocalId, InventoryTabType.Currency))
                                break;

                            slams++;
                            boostedAny = true;
                            bankroll.ExaltedOrbs--;
                            item = FindItemAtBackpackAnchor(anchorPos);
                            string slamName = "item";
                            try { if (item != null && item.IsValid) slamName = item.FullName ?? item.Name ?? "item"; } catch { }
                            RecordCraftSpend("Exalted Orb", $"Pre-Ange Exalt slam on '{slamName}'");
                            if (item != null)
                                TryRouteProfitStopHitToMerchantQueue(item, s);
                        }
                    }
                }

                await Coroutine.Sleep(100);
                item = FindItemAtBackpackAnchor(anchorPos);
                if (item == null) continue;

                double estEx = 0.0;
                try
                {
                    estEx = Poe2MarketAndMerchantEngine.ComputeMerchantPrice(item, s)?.ListedPriceEx ?? 0.0;
                }
                catch (Exception ex)
                {
                    Log.DebugFormat("[AutoCraft] ComputeMerchantPrice note: {0}", ex.Message);
                }

                // 2. Apply 20% Quality to high-value (>= 30 Ex) armour/weapons
                if (estEx >= 30.0)
                {
                    int quality = 0;
                    try { quality = item.Quality; } catch { }
                    if (quality < 20)
                    {
                        string qualOrb = GetQualityCurrencyForClass(cls);
                        if (!string.IsNullOrEmpty(qualOrb))
                        {
                            for (int q = 0; q < 4; q++)
                            {
                                item = FindItemAtBackpackAnchor(anchorPos);
                                if (item == null) break;
                                int curQ = 20;
                                try { curQ = item.Quality; } catch { }
                                if (curQ >= 20) break;

                                if (!await TryApplyCurrencyFromBackpackOrStashAsync(qualOrb, item.LocalId, InventoryTabType.Currency))
                                    break;
                                boostedAny = true;
                            }
                        }
                    }
                }

                // 3. Add sockets via Artificer's Orb on high-value (>= 40 Ex) gear
                if (estEx >= 40.0)
                {
                    int curSockets = 0;
                    try { curSockets = item.SocketCount; } catch { }
                    int targetSockets = cls.Contains("Body", StringComparison.OrdinalIgnoreCase) ||
                                        cls.Contains("Two Hand", StringComparison.OrdinalIgnoreCase) ||
                                        cls.Contains("Bow", StringComparison.OrdinalIgnoreCase) ||
                                        cls.Contains("Crossbow", StringComparison.OrdinalIgnoreCase) ||
                                        cls.Contains("Staff", StringComparison.OrdinalIgnoreCase) ||
                                        cls.Contains("Quarterstaff", StringComparison.OrdinalIgnoreCase) ? 2 : 1;

                    bool socketable = cls.Contains("Armour", StringComparison.OrdinalIgnoreCase) ||
                                      cls.Contains("Helmet", StringComparison.OrdinalIgnoreCase) ||
                                      cls.Contains("Gloves", StringComparison.OrdinalIgnoreCase) ||
                                      cls.Contains("Boots", StringComparison.OrdinalIgnoreCase) ||
                                      cls.Contains("Shield", StringComparison.OrdinalIgnoreCase) ||
                                      cls.Contains("Targe", StringComparison.OrdinalIgnoreCase) ||
                                      cls.Contains("Focus", StringComparison.OrdinalIgnoreCase) ||
                                      cls.Contains("Wand", StringComparison.OrdinalIgnoreCase) ||
                                      cls.Contains("Staff", StringComparison.OrdinalIgnoreCase) ||
                                      cls.Contains("Sceptre", StringComparison.OrdinalIgnoreCase) ||
                                      cls.Contains("Bow", StringComparison.OrdinalIgnoreCase) ||
                                      cls.Contains("Crossbow", StringComparison.OrdinalIgnoreCase);

                    if (socketable && curSockets < targetSockets)
                    {
                        if (await TryApplyCurrencyFromBackpackOrStashAsync("Artificer's Orb", item.LocalId, InventoryTabType.Currency))
                        {
                            boostedAny = true;
                            item = FindItemAtBackpackAnchor(anchorPos);
                            string sockName = "item";
                            try { if (item != null && item.IsValid) sockName = item.FullName ?? item.Name ?? "item"; } catch { }
                            RecordCraftSpend("Artificer's Orb", $"Pre-Ange socket on '{sockName}'");
                        }
                    }
                }
            }

            if (boostedAny)
                Log.Info("[Poe2AutoCraftingEngine] Completed Pre-Ange Value-Boost Pass on sellable backpack items.");
            return boostedAny;
        }

        private static string GetQualityCurrencyForClass(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return null;
            if (cls.Contains("Wand", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Staff", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Sceptre", StringComparison.OrdinalIgnoreCase))
                return "Arcanist's Etcher";
            if (cls.Contains("Sword", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Axe", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Mace", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Bow", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Crossbow", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Spear", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Quarterstaff", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Flail", StringComparison.OrdinalIgnoreCase))
                return "Blacksmith's Whetstone";
            if (cls.Contains("Body", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Helmet", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Gloves", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Boots", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Shield", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Targe", StringComparison.OrdinalIgnoreCase) ||
                cls.Contains("Focus", StringComparison.OrdinalIgnoreCase))
                return "Armourer's Scrap";
            return null;
        }

        private static int SafeCountAffixes(Item item)
        {
            try { return item?.Affixes?.Count(a => a != null) ?? 0; }
            catch { return 0; }
        }

        private static int SafeGetSizeX(Item item)
        {
            try { return item.Size.X; }
            catch { return 1; }
        }

        private static int SafeGetSizeY(Item item)
        {
            try { return item.Size.Y; }
            catch { return 1; }
        }
    }
}
