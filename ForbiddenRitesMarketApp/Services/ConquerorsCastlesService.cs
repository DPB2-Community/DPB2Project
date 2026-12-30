using System.Net.Http;
using Newtonsoft.Json.Linq;

namespace ForbiddenRitesMarketApp.Services
{
    public sealed class CastleRecord
    {
        public int Index { get; set; }
        public int BlockX { get; set; }
        public int BlockY { get; set; }
        public string Faction { get; set; } = string.Empty;
        public string Account { get; set; } = string.Empty;
        public string Captured { get; set; } = string.Empty;
        public double RelativeStrength { get; set; }
        public int Commanders { get; set; }
        public List<int> AdjacentIndices { get; set; } = new();
        public bool UnderAttack { get; set; }
        public bool Destroyed { get; set; }
        public bool BloodMoon { get; set; }
    }

    public sealed class ConquerorsSnapshot
    {
        public string League { get; set; } = "Conquerors of Wraeclast";
        public string LastUpdate { get; set; } = string.Empty;
        public DateTime FetchedUtc { get; set; } = DateTime.UtcNow;
        public List<CastleRecord> Castles { get; set; } = new();
        public Dictionary<string, int> FactionCounts { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, int> FactionCommanders { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public int UnderAttackCount { get; set; }
        public int DestroyedCount { get; set; }
        public int BloodMoonCount { get; set; }
        public string Error { get; set; } = string.Empty;

        public static bool IsFrontline(CastleRecord castle, IReadOnlyDictionary<int, CastleRecord> byIndex)
        {
            if (castle == null || byIndex == null) return false;
            foreach (int adj in castle.AdjacentIndices)
            {
                if (byIndex.TryGetValue(adj, out var other) &&
                    !string.Equals(other.Faction, castle.Faction, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// Client for GGG's official unauthenticated Conquerors of Wraeclast live castle war API:
    /// GET https://web.poecdn.com/api/endgame-castles/{League} (GGG News #13210).
    /// </summary>
    public sealed class ConquerorsCastlesService
    {
        public const string DefaultLeague = "Conquerors of Wraeclast";
        private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };
        private ConquerorsSnapshot _cached;
        private DateTime _cachedUntilUtc = DateTime.MinValue;

        public static string BuildApiUrl(string league)
        {
            string resolved = !string.IsNullOrWhiteSpace(league) &&
                              league.Contains("conquerors of wraeclast", StringComparison.OrdinalIgnoreCase)
                ? league.Trim()
                : DefaultLeague;
            return $"https://web.poecdn.com/api/endgame-castles/{Uri.EscapeDataString(resolved)}";
        }

        public async Task<ConquerorsSnapshot> FetchSnapshotAsync(string league = DefaultLeague, bool force = false, CancellationToken ct = default)
        {
            string resolved = !string.IsNullOrWhiteSpace(league) &&
                              league.Contains("conquerors of wraeclast", StringComparison.OrdinalIgnoreCase)
                ? league.Trim()
                : DefaultLeague;

            if (!force && _cached != null && DateTime.UtcNow < _cachedUntilUtc &&
                string.Equals(_cached.League, resolved, StringComparison.OrdinalIgnoreCase))
            {
                return _cached;
            }

            try
            {
                string url = BuildApiUrl(resolved);
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.UserAgent.ParseAdd("ForbiddenRitesMarketApp/1.0");
                using var resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                {
                    return new ConquerorsSnapshot
                    {
                        League = resolved,
                        Error = $"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}"
                    };
                }

                string body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                var snap = ParsePayload(body, resolved);
                _cached = snap;
                _cachedUntilUtc = DateTime.UtcNow.AddMinutes(5);
                return snap;
            }
            catch (Exception ex)
            {
                return new ConquerorsSnapshot { League = resolved, Error = ex.Message };
            }
        }

        public static ConquerorsSnapshot ParsePayload(string json, string league = DefaultLeague)
        {
            var snap = new ConquerorsSnapshot { League = league, FetchedUtc = DateTime.UtcNow };
            if (string.IsNullOrWhiteSpace(json))
            {
                snap.Error = "Empty payload";
                return snap;
            }

            var root = JObject.Parse(json);
            snap.LastUpdate = root["lastUpdate"]?.ToString() ?? root["last_update"]?.ToString() ?? string.Empty;
            var castlesArr = root["castles"] as JArray;
            if (castlesArr == null)
                return snap;

            int idx = 0;
            foreach (var obj in castlesArr.OfType<JObject>())
            {
                var adj = new List<int>();
                if (obj["adjacent"] is JArray adjArr)
                {
                    foreach (var a in adjArr)
                    {
                        if (int.TryParse(a?.ToString(), out int ai))
                            adj.Add(ai);
                    }
                }

                var flags = obj["flags"] as JObject;
                bool underAttack = ReadBool(obj, flags, "underAttack", "under_attack");
                bool destroyed = ReadBool(obj, flags, "destroyed");
                bool bloodMoon = ReadBool(obj, flags, "bloodMoon", "blood_moon");

                var rec = new CastleRecord
                {
                    Index = obj["index"]?.Value<int?>() ?? idx,
                    BlockX = obj["blockX"]?.Value<int?>() ?? obj["block_x"]?.Value<int?>() ?? 0,
                    BlockY = obj["blockY"]?.Value<int?>() ?? obj["block_y"]?.Value<int?>() ?? 0,
                    Faction = obj["faction"]?.ToString() ?? string.Empty,
                    Account = obj["account"]?.ToString() ?? string.Empty,
                    Captured = obj["captured"]?.ToString() ?? string.Empty,
                    RelativeStrength = obj["relativeStrength"]?.Value<double?>() ?? obj["relative_strength"]?.Value<double?>() ?? 0,
                    Commanders = obj["commanders"]?.Value<int?>() ?? 0,
                    AdjacentIndices = adj,
                    UnderAttack = underAttack,
                    Destroyed = destroyed,
                    BloodMoon = bloodMoon
                };
                idx++;

                snap.Castles.Add(rec);
                if (!string.IsNullOrWhiteSpace(rec.Faction))
                {
                    snap.FactionCounts[rec.Faction] = snap.FactionCounts.GetValueOrDefault(rec.Faction) + 1;
                    snap.FactionCommanders[rec.Faction] = snap.FactionCommanders.GetValueOrDefault(rec.Faction) + rec.Commanders;
                }
                if (rec.UnderAttack) snap.UnderAttackCount++;
                if (rec.Destroyed) snap.DestroyedCount++;
                if (rec.BloodMoon) snap.BloodMoonCount++;
            }

            return snap;
        }

        private static bool ReadBool(JObject obj, JObject flags, params string[] keys)
        {
            foreach (string k in keys)
            {
                if (obj[k]?.Type == JTokenType.Boolean && obj[k]!.Value<bool>()) return true;
                if (flags?[k]?.Type == JTokenType.Boolean && flags[k]!.Value<bool>()) return true;
            }
            return false;
        }
    }
}
