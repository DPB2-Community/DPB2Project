using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ForbiddenRitesMarketApp.Services
{
    public sealed class EoddbOpportunityRow
    {
        public string Strategy { get; set; } = string.Empty;
        public string Route { get; set; } = string.Empty;
        public string Risk { get; set; } = string.Empty;
        public double CostEx { get; set; }
        public double ExpectedValueEx { get; set; }
        public double ProfitEx { get; set; }
        public double RoiPct { get; set; }
        public string RuleOrThreshold { get; set; } = string.Empty;
        public string LiquidityNote { get; set; } = string.Empty;
        public string TradeUrl { get; set; } = string.Empty;
    }

    public sealed class EoddbRateSnapshot
    {
        public string League { get; set; } = "Conquerors of Wraeclast";
        public string GeneratedUtc { get; set; } = string.Empty;
        public double DivineExalt { get; set; }
        public double DivineChaos { get; set; }
        public double GreaterIronRuneEx { get; set; }
        public int GreaterIronRuneVol { get; set; }
        public double MasterworkRuneEx { get; set; }
        public int MasterworkRuneVol { get; set; }
        public double OrbOfExtractionEx { get; set; }
        public int OrbOfExtractionVol { get; set; }
        public double PerfectIronRuneEx { get; set; }
        public int PerfectIronRuneVol { get; set; }
        public Dictionary<string, EoddbReforgeFamily> Families { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class EoddbReforgeFamily
    {
        public string Name { get; set; } = string.Empty;
        public string Kind { get; set; } = "reforge";
        public string CheapestInput { get; set; } = string.Empty;
        public double CheapestInputEx { get; set; }
        public double CostPerAttemptEx { get; set; }
        public double EvEqualEx { get; set; }
        public double PnlEqualEx { get; set; }
        public double RoiEqualPct { get; set; }
        // Ladder (Delirium) fields
        public string BestRoute { get; set; } = string.Empty;
        public int Steps { get; set; }
        public int UnitsRequired { get; set; }
        public double LadderCostEx { get; set; }
        public double LadderSellEx { get; set; }
        public double LadderPnlEx { get; set; }
        public double LadderRoiPct { get; set; }
    }

    public sealed class CraftOrBuyInput
    {
        public int PoolSize { get; set; } = 197;
        public int PooledHitCount { get; set; } = 5;
        public int AttemptsPerItem { get; set; } = 1;
        public double BasePriceEx { get; set; } = 1.0;
        public double CostPerAttemptEx { get; set; } = 5.0;
        public double TargetSellPriceEx { get; set; } = 150.0;
        public double SalvageValueEx { get; set; } = 0.0;
    }

    public sealed class CraftOrBuyResult
    {
        public string Verdict { get; set; } = "SKIP";
        public double PooledHitProb { get; set; }
        public double ExpectedItemsPerHit { get; set; }
        public double ExpectedCraftCostEx { get; set; }
        public double NetProfitEx { get; set; }
        public double MarginPct { get; set; }
        public double MaxProfitableBaseEx { get; set; }
        public int StopAtBreakeven { get; set; }
        public int StopAt90Pct { get; set; }
        public int StopAt99Pct { get; set; }
    }

    /// <summary>
    /// Computes zero-gamble Extraction, 3-to-1 Reforge EV, Delirium 3^k compounding ladders,
    /// and pooled Craft-or-Buy break-even / walk-away stop points (inspired by eoddb.com/poe2/members).
    /// </summary>
    public sealed class EoddbOpportunitiesService
    {
        public const string LiveRatesUrl = "https://eoddb.com/poe2/eoddb_poe2_arbitrage_rates.json";
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(12) };

        /// <summary>
        /// Pulls live, zero-auth PoE2 economy rates directly from poe.ninja (no Cloudflare block),
        /// covering Currency, Runes, Delirium emotions, Breach catalysts, and SoulCores.
        /// </summary>
        public async Task<EoddbRateSnapshot> FetchLiveSnapshotAsync(string league = "Conquerors of Wraeclast", CancellationToken ct = default)
        {
            string enc = Uri.EscapeDataString(string.IsNullOrWhiteSpace(league) ? "Conquerors of Wraeclast" : league);
            var currTask = FetchNinjaCategoryAsync(enc, "Currency", ct);
            var runesTask = FetchNinjaCategoryAsync(enc, "Runes", ct);
            var delTask = FetchNinjaCategoryAsync(enc, "Delirium", ct);
            var breachTask = FetchNinjaCategoryAsync(enc, "Breach", ct);
            var coresTask = FetchNinjaCategoryAsync(enc, "SoulCores", ct);
            await Task.WhenAll(currTask, runesTask, delTask, breachTask, coresTask).ConfigureAwait(false);

            var curr = currTask.Result;
            var runes = runesTask.Result;
            var del = delTask.Result;
            var breach = breachTask.Result;
            var cores = coresTask.Result;

            double exInDiv = curr.TryGetValue("exalted", out var exInfo) && exInfo.PrimaryValue > 0 ? exInfo.PrimaryValue : (1.0 / 345.0);
            double divToEx = 1.0 / exInDiv;
            double chaosToEx = curr.TryGetValue("chaos", out var chInfo) ? chInfo.PrimaryValue * divToEx : 17.0;

            double ToEx(Dictionary<string, NinjaEntry> map, string id)
                => map.TryGetValue(id, out var e) ? e.PrimaryValue * divToEx : 0.0;
            int Vol(Dictionary<string, NinjaEntry> map, string id)
                => map.TryGetValue(id, out var e) ? (int)Math.Round(e.VolumePrimaryValue) : 0;

            var snap = new EoddbRateSnapshot
            {
                League = league,
                GeneratedUtc = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'"),
                DivineExalt = Math.Round(divToEx, 1),
                DivineChaos = chaosToEx > 0 ? Math.Round(divToEx / chaosToEx, 1) : 0,
                GreaterIronRuneEx = ToEx(runes, "greater-iron-rune"),
                GreaterIronRuneVol = Vol(runes, "greater-iron-rune"),
                MasterworkRuneEx = ToEx(runes, "masterwork-rune"),
                MasterworkRuneVol = Vol(runes, "masterwork-rune"),
                OrbOfExtractionEx = ToEx(curr, "orb-of-extraction"),
                OrbOfExtractionVol = Vol(curr, "orb-of-extraction"),
                PerfectIronRuneEx = ToEx(runes, "perfect-iron-rune"),
                PerfectIronRuneVol = Vol(runes, "perfect-iron-rune")
            };

            // 1. Catalysts (Breach) 3-to-1 Equal-Weight EV (standard non-refined catalysts)
            var catalysts = breach
                .Where(kv => kv.Key.EndsWith("-catalyst", StringComparison.OrdinalIgnoreCase) && kv.Value.PrimaryValue > 0)
                .Select(kv => new { Id = kv.Key, Ex = kv.Value.PrimaryValue * divToEx, Vol = kv.Value.VolumePrimaryValue })
                .ToList();
            var regularCats = catalysts.Where(c => !c.Id.StartsWith("refined-", StringComparison.OrdinalIgnoreCase)).ToList();
            var refinedCats = catalysts.Where(c => c.Id.StartsWith("refined-", StringComparison.OrdinalIgnoreCase)).ToList();
            AddReforgeFamily(snap, "catalysts", regularCats.Select(c => (c.Id, c.Ex)).ToList());
            AddReforgeFamily(snap, "refined_catalysts", refinedCats.Select(c => (c.Id, c.Ex)).ToList());

            // 2. Soul Cores 3-to-1 Equal-Weight EV (standard reforgeable Trial of Chaos cores only;
            // excludes boss/upgraded "<name>-soul-core-of-*" outliers, theses, and shards)
            var coreList = cores
                .Where(kv => IsReforgeableStandardSoulCoreId(kv.Key) && kv.Value.PrimaryValue > 0)
                .Select(kv => (kv.Key, kv.Value.PrimaryValue * divToEx))
                .ToList();
            AddReforgeFamily(snap, "soul_cores", coreList);

            // 3. Delirium Emotion 3^k Ladder (best pair across ordered tiers Ire -> Isolation)
            string[] emotionOrder =
            {
                "distilled-ire", "distilled-guilt", "distilled-greed", "distilled-paranoia", "distilled-envy",
                "distilled-disgust", "distilled-despair", "distilled-fear", "distilled-suffering", "distilled-isolation"
            };
            string[] emotionAlt =
            {
                "liquid-ire", "liquid-guilt", "liquid-greed", "liquid-paranoia", "liquid-envy",
                "liquid-disgust", "liquid-despair", "liquid-fear", "liquid-suffering", "liquid-isolation"
            };
            var tierPrices = new List<(string Name, double Ex)>();
            for (int i = 0; i < emotionOrder.Length; i++)
            {
                double px = ToEx(del, emotionOrder[i]);
                string nm = emotionOrder[i];
                if (px <= 0) { px = ToEx(del, emotionAlt[i]); nm = emotionAlt[i]; }
                tierPrices.Add((nm, px));
            }
            double bestPnl = double.MinValue;
            EoddbReforgeFamily bestLadder = null;
            for (int i = 0; i < tierPrices.Count; i++)
            {
                if (tierPrices[i].Ex <= 0) continue;
                for (int j = i + 1; j < tierPrices.Count; j++)
                {
                    if (tierPrices[j].Ex <= 0) continue;
                    int steps = j - i;
                    int units = (int)Math.Pow(3, steps);
                    double cost = units * tierPrices[i].Ex;
                    double sell = tierPrices[j].Ex;
                    double pnl = sell - cost;
                    if (pnl > bestPnl)
                    {
                        bestPnl = pnl;
                        bestLadder = new EoddbReforgeFamily
                        {
                            Name = "delirium",
                            Kind = "ladder",
                            Steps = steps,
                            UnitsRequired = units,
                            LadderCostEx = cost,
                            LadderSellEx = sell,
                            LadderPnlEx = pnl,
                            LadderRoiPct = cost > 0 ? (pnl / cost) * 100.0 : 0,
                            BestRoute = $"{units}x {tierPrices[i].Name} -> 1x {tierPrices[j].Name} ({steps} steps)"
                        };
                    }
                }
            }
            if (bestLadder != null) snap.Families["delirium"] = bestLadder;

            return snap;
        }

        public static bool IsReforgeableStandardSoulCoreId(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            return id.StartsWith("soul-core-of-", StringComparison.OrdinalIgnoreCase) &&
                   !id.Contains("thesis", StringComparison.OrdinalIgnoreCase) &&
                   !id.Contains("shard", StringComparison.OrdinalIgnoreCase);
        }

        private static void AddReforgeFamily(EoddbRateSnapshot snap, string name, List<(string Id, double Ex)> items)
        {
            if (items.Count < 2) return;
            var cheapest = items.OrderBy(x => x.Ex).First();
            double cost = cheapest.Ex * 3.0;
            double ev = items.Average(x => x.Ex);
            double pnl = ev - cost;
            snap.Families[name] = new EoddbReforgeFamily
            {
                Name = name,
                Kind = "reforge",
                CheapestInput = cheapest.Id,
                CheapestInputEx = cheapest.Ex,
                CostPerAttemptEx = cost,
                EvEqualEx = ev,
                PnlEqualEx = pnl,
                RoiEqualPct = cost > 0 ? (pnl / cost) * 100.0 : 0
            };
        }

        private sealed record NinjaEntry(double PrimaryValue, double VolumePrimaryValue);

        private static async Task<Dictionary<string, NinjaEntry>> FetchNinjaCategoryAsync(string encodedLeague, string type, CancellationToken ct)
        {
            var dict = new Dictionary<string, NinjaEntry>(StringComparer.OrdinalIgnoreCase);
            string url = $"https://poe.ninja/poe2/api/economy/exchange/current/overview?league={encodedLeague}&type={Uri.EscapeDataString(type)}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) ForbiddenRitesMarketApp/1.0");
            using var resp = await Http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return dict;
            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("lines", out var lines) || lines.ValueKind != JsonValueKind.Array) return dict;
            foreach (var line in lines.EnumerateArray())
            {
                string id = GetStr(line, "id", string.Empty);
                if (string.IsNullOrEmpty(id)) continue;
                double val = GetNum(line, "primaryValue", 0);
                double vol = GetNum(line, "volumePrimaryValue", 0);
                dict[id] = new NinjaEntry(val, vol);
            }
            return dict;
        }

        public static EoddbRateSnapshot ParseSnapshotJson(string json)
        {
            var snap = new EoddbRateSnapshot();
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("league", out var lg)) snap.League = lg.GetString() ?? snap.League;
            if (root.TryGetProperty("generated_utc", out var gen)) snap.GeneratedUtc = gen.GetString() ?? string.Empty;
            if (root.TryGetProperty("divine_exalt", out var de) && de.ValueKind == JsonValueKind.Number) snap.DivineExalt = de.GetDouble();
            if (root.TryGetProperty("divine_chaos", out var dc) && dc.ValueKind == JsonValueKind.Number) snap.DivineChaos = dc.GetDouble();

            if (root.TryGetProperty("socketables", out var sock) && sock.ValueKind == JsonValueKind.Object)
            {
                ReadSocketable(sock, "Greater Iron Rune", out double gir, out int girV);
                snap.GreaterIronRuneEx = gir; snap.GreaterIronRuneVol = girV;
                ReadSocketable(sock, "Masterwork Rune", out double mwr, out int mwrV);
                snap.MasterworkRuneEx = mwr; snap.MasterworkRuneVol = mwrV;
                ReadSocketable(sock, "Orb of Extraction", out double ext, out int extV);
                snap.OrbOfExtractionEx = ext; snap.OrbOfExtractionVol = extV;
                ReadSocketable(sock, "Perfect Iron Rune", out double pir, out int pirV);
                snap.PerfectIronRuneEx = pir; snap.PerfectIronRuneVol = pirV;
            }

            if (root.TryGetProperty("families", out var fams) && fams.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in fams.EnumerateObject())
                {
                    var obj = prop.Value;
                    var fam = new EoddbReforgeFamily { Name = prop.Name };
                    if (obj.TryGetProperty("kind", out var k)) fam.Kind = k.GetString() ?? "reforge";

                    if (string.Equals(fam.Kind, "ladder", StringComparison.OrdinalIgnoreCase) &&
                        obj.TryGetProperty("best_route", out var br) && br.ValueKind == JsonValueKind.Object)
                    {
                        string from = GetStr(br, "from", GetStr(br, "buy", string.Empty));
                        string to = GetStr(br, "to", GetStr(br, "sell", string.Empty));
                        fam.Steps = (int)GetNum(br, "steps", 0);
                        fam.UnitsRequired = (int)GetNum(br, "units", fam.Steps > 0 ? Math.Pow(3, fam.Steps) : 0);
                        fam.LadderCostEx = GetNum(br, "cost_exalt", 0);
                        fam.LadderPnlEx = GetNum(br, "pnl_exalt", 0);
                        fam.LadderSellEx = GetNum(br, "sell_exalt", fam.LadderCostEx + fam.LadderPnlEx);
                        fam.LadderRoiPct = GetNum(br, "roi_pct", fam.LadderCostEx > 0 ? (fam.LadderPnlEx / fam.LadderCostEx) * 100.0 : 0);
                        fam.BestRoute = !string.IsNullOrEmpty(from) && !string.IsNullOrEmpty(to)
                            ? $"{fam.UnitsRequired}x {from} -> 1x {to} ({fam.Steps} steps)"
                            : GetStr(br, "route", "Best Ladder");
                    }
                    else
                    {
                        fam.CheapestInput = GetStr(obj, "cheapest_input", string.Empty);
                        fam.CheapestInputEx = GetNum(obj, "cheapest_input_exalt", 0);
                        fam.CostPerAttemptEx = GetNum(obj, "cost_per_attempt_exalt", fam.CheapestInputEx * 3.0);
                        fam.EvEqualEx = GetNum(obj, "ev_equal", 0);
                        fam.PnlEqualEx = GetNum(obj, "pnl_equal", fam.EvEqualEx - fam.CostPerAttemptEx);
                        fam.RoiEqualPct = GetNum(obj, "roi_equal_pct", fam.CostPerAttemptEx > 0 ? (fam.PnlEqualEx / fam.CostPerAttemptEx) * 100.0 : 0);
                    }
                    snap.Families[prop.Name] = fam;
                }
            }

            return snap;
        }

        public static List<EoddbOpportunityRow> EvaluateOpportunities(
            EoddbRateSnapshot snapshot,
            double extractionBasePriceEx = 10.0,
            int socketCount = 4)
        {
            var rows = new List<EoddbOpportunityRow>();
            if (snapshot == null) return rows;

            // 1. Deterministic Zero-Gamble Rune Extraction
            if (snapshot.GreaterIronRuneEx > 0 && snapshot.MasterworkRuneEx > 0 &&
                snapshot.OrbOfExtractionEx > 0 && snapshot.PerfectIronRuneEx > 0 && socketCount >= 2)
            {
                double cost = extractionBasePriceEx
                    + (socketCount * snapshot.GreaterIronRuneEx)
                    + (socketCount * snapshot.MasterworkRuneEx)
                    + snapshot.OrbOfExtractionEx;
                double revenue = socketCount * snapshot.PerfectIronRuneEx;
                double profit = revenue - cost;
                double roi = cost > 0 ? (profit / cost) * 100.0 : 0;
                double perRune = profit / socketCount;

                rows.Add(new EoddbOpportunityRow
                {
                    Strategy = "Extraction (0-RNG)",
                    Route = $"{socketCount}-sock base + {socketCount}x Greater Iron + {socketCount}x Masterwork + Extraction -> {socketCount}x Perfect Iron",
                    Risk = "Minimal",
                    CostEx = Math.Round(cost, 1),
                    ExpectedValueEx = Math.Round(revenue, 1),
                    ProfitEx = Math.Round(profit, 1),
                    RoiPct = Math.Round(roi, 1),
                    RuleOrThreshold = $"+{Math.Round(perRune, 1)} Ex / rune (zero gamble)",
                    LiquidityNote = $"Ext vol={snapshot.OrbOfExtractionVol}, Perf vol={snapshot.PerfectIronRuneVol}",
                    TradeUrl = BuildTrade2SecurableUrl(snapshot.League, runeSockets: socketCount)
                });
            }

            // 2. 3-to-1 Reforge & Delirium 3^k Ladder Families
            foreach (var fam in snapshot.Families.Values)
            {
                if (string.Equals(fam.Kind, "ladder", StringComparison.OrdinalIgnoreCase))
                {
                    if (fam.LadderCostEx <= 0) continue;
                    rows.Add(new EoddbOpportunityRow
                    {
                        Strategy = "Delirium Ladder (3^k)",
                        Route = fam.BestRoute,
                        Risk = "Minimal",
                        CostEx = Math.Round(fam.LadderCostEx, 1),
                        ExpectedValueEx = Math.Round(fam.LadderSellEx, 1),
                        ProfitEx = Math.Round(fam.LadderPnlEx, 1),
                        RoiPct = Math.Round(fam.LadderRoiPct, 1),
                        RuleOrThreshold = "Use Forgemaster's Bench; buy via Faustus",
                        LiquidityNote = "Currency Exchange",
                        TradeUrl = $"https://www.pathofexile.com/trade2/exchange/poe2/{Uri.EscapeDataString(snapshot.League)}"
                    });
                }
                else
                {
                    if (fam.CostPerAttemptEx <= 0) continue;
                    double sellCutoff = ComputeReforgeSellCutoffEx(fam.CostPerAttemptEx, fam.EvEqualEx);
                    rows.Add(new EoddbOpportunityRow
                    {
                        Strategy = $"3-to-1 Reforge ({fam.Name.Replace('_', ' ')})",
                        Route = $"3x {fam.CheapestInput} ({Math.Round(fam.CheapestInputEx, 2)} Ex ea) -> Random",
                        Risk = "Low",
                        CostEx = Math.Round(fam.CostPerAttemptEx, 2),
                        ExpectedValueEx = Math.Round(fam.EvEqualEx, 2),
                        ProfitEx = Math.Round(fam.PnlEqualEx, 2),
                        RoiPct = Math.Round(fam.RoiEqualPct, 1),
                        RuleOrThreshold = $"Sell > {Math.Round(sellCutoff, 2)} Ex; re-feed below",
                        LiquidityNote = "Equal-weight EV",
                        TradeUrl = $"https://www.pathofexile.com/trade2/exchange/poe2/{Uri.EscapeDataString(snapshot.League)}"
                    });
                }
            }

            return rows.OrderByDescending(r => r.ProfitEx).ToList();
        }

        /// <summary>
        /// Any reforge outcome priced above (ev_equal - cost_per_attempt / 2) is better sold than re-fed into 3-to-1.
        /// </summary>
        public static double ComputeReforgeSellCutoffEx(double costPerAttemptEx, double evEqualEx)
        {
            if (evEqualEx <= 0) return Math.Max(0, costPerAttemptEx / 3.0);
            // Simple optimal stopping baseline: sell when value exceeds 1/3 of expected outcome value
            double inputFloor = costPerAttemptEx / 3.0;
            return Math.Max(inputFloor, evEqualEx / 3.0);
        }

        /// <summary>
        /// Pooled Craft-or-Buy EV, break-even solver, and 90%/99% walk-away stop-point calculator.
        /// </summary>
        public static CraftOrBuyResult SolveCraftOrBuy(CraftOrBuyInput input)
        {
            var res = new CraftOrBuyResult();
            if (input == null || input.PoolSize <= 0 || input.PooledHitCount <= 0 || input.AttemptsPerItem <= 0)
                return res;

            double pSingle = Math.Min(1.0, (double)input.PooledHitCount / input.PoolSize);
            double pPerItem = 1.0 - Math.Pow(1.0 - pSingle, input.AttemptsPerItem);
            double expectedItems = 1.0 / pPerItem;
            double costPerItem = Math.Max(0.0, input.BasePriceEx + (input.CostPerAttemptEx * input.AttemptsPerItem) - input.SalvageValueEx);
            double expectedCraftCost = expectedItems * costPerItem;
            double netProfit = input.TargetSellPriceEx - expectedCraftCost;
            double marginPct = expectedCraftCost > 0 ? (netProfit / expectedCraftCost) * 100.0 : 0.0;
            double maxBase = (input.TargetSellPriceEx / expectedItems) - (input.CostPerAttemptEx * input.AttemptsPerItem) + input.SalvageValueEx;

            res.PooledHitProb = pPerItem;
            res.ExpectedItemsPerHit = Math.Round(expectedItems, 2);
            res.ExpectedCraftCostEx = Math.Round(expectedCraftCost, 2);
            res.NetProfitEx = Math.Round(netProfit, 2);
            res.MarginPct = Math.Round(marginPct, 1);
            res.MaxProfitableBaseEx = Math.Round(maxBase, 2);
            res.Verdict = netProfit > 0 ? "CRAFT" : "BUY";
            res.StopAtBreakeven = costPerItem > 0 ? Math.Max(1, (int)Math.Floor(input.TargetSellPriceEx / costPerItem)) : 0;
            res.StopAt90Pct = pPerItem < 1.0 ? (int)Math.Ceiling(Math.Log(1.0 - 0.90) / Math.Log(1.0 - pPerItem)) : 1;
            res.StopAt99Pct = pPerItem < 1.0 ? (int)Math.Ceiling(Math.Log(1.0 - 0.99) / Math.Log(1.0 - pPerItem)) : 1;
            return res;
        }

        public static string BuildTrade2SecurableUrl(
            string league,
            int? runeSockets = null,
            int? maxAffixes = null,
            bool cleanCraftBase = false)
        {
            var filters = new Dictionary<string, object>();
            if (runeSockets.HasValue && runeSockets.Value > 0)
            {
                filters["equipment_filters"] = new
                {
                    filters = new { rune_sockets = new { min = runeSockets.Value } }
                };
                if (runeSockets.Value >= 4)
                {
                    // Exclude locked uniques like Atziri's Splendour ("Only Soul Cores can be socketed").
                    filters["type_filters"] = new
                    {
                        filters = new { rarity = new { option = "nonunique" } }
                    };
                }
            }
            if (cleanCraftBase)
            {
                // 4-socket PoE2 Extraction bases are corrupted via Vaal Orb; never emit corrupted:false when runeSockets >= 4.
                bool allowCorruptedBase = runeSockets.HasValue && runeSockets.Value >= 4;
                if (allowCorruptedBase)
                {
                    filters["misc_filters"] = new
                    {
                        filters = new
                        {
                            sanctified = new { option = "false" },
                            fractured_item = new { option = "false" }
                        }
                    };
                }
                else
                {
                    filters["misc_filters"] = new
                    {
                        filters = new
                        {
                            corrupted = new { option = "false" },
                            sanctified = new { option = "false" },
                            fractured_item = new { option = "false" }
                        }
                    };
                }
            }

            var stats = new List<object>();
            if (maxAffixes.HasValue && maxAffixes.Value > 0)
            {
                stats.Add(new
                {
                    type = "and",
                    filters = new[]
                    {
                        new { id = "pseudo.pseudo_number_of_affix_mods", value = new { max = maxAffixes.Value } }
                    }
                });
            }

            var payload = new
            {
                query = new
                {
                    status = new { option = "securable" },
                    stats,
                    filters
                },
                sort = new { price = "asc" }
            };
            string qJson = JsonSerializer.Serialize(payload);
            return $"https://www.pathofexile.com/trade2/search/poe2/{Uri.EscapeDataString(league)}?q={Uri.EscapeDataString(qJson)}";
        }

        private static void ReadSocketable(JsonElement sockObj, string name, out double priceEx, out int vol)
        {
            priceEx = 0; vol = 0;
            if (!sockObj.TryGetProperty(name, out var entry) || entry.ValueKind != JsonValueKind.Object) return;
            priceEx = GetNum(entry, "price_exalt", GetNum(entry, "price", 0));
            vol = (int)GetNum(entry, "volume_traded", 0);
        }

        private static double GetNum(JsonElement obj, string prop, double fallback)
            => obj.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : fallback;

        private static string GetStr(JsonElement obj, string prop, string fallback)
            => obj.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? fallback) : fallback;
    }
}
