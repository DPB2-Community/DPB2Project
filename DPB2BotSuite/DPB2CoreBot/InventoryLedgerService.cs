using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace DPB2BotSuite.Bot
{
    /// <summary>
    /// Unified Shadow State Index (StashAndInventoryState.json) + Append-Only Event Ledger (InventoryLedger.jsonl).
    /// Pure, DreamPoeBot.dll-free core service so reconciliation, querying, net-worth math, and persistence
    /// can be thoroughly unit-tested offline.
    /// </summary>
    public static class InventoryLedgerService
    {
        public const string StateFileName = "StashAndInventoryState.json";
        public const string LedgerFileName = "InventoryLedger.jsonl";
        private const int MaxPendingEvents = 4096;
        private const long MaxLedgerBytesBeforeRotate = 50L * 1024 * 1024;
        private const int DefaultBotCorrelationWindowSeconds = 15;
        private const int MinSaveIntervalMs = 2000;

        private static readonly object SyncLock = new object();
        private static readonly ConcurrentQueue<InventoryLedgerEvent> PendingEvents = new ConcurrentQueue<InventoryLedgerEvent>();
        private static readonly List<PendingBotExpectation> BotExpectations = new List<PendingBotExpectation>();
        private static readonly Stopwatch SaveDebounceSw = Stopwatch.StartNew();

        private static string _stateDirOverride;
        private static StashAndInventoryStateDocument _doc;
        private static bool _dirtyState;
        private static volatile bool _fullScanRequested;
        private static DateTime _lastFullScanRequestedUtc = DateTime.MinValue;
        private static DateTime _lastFullScanCompletedUtc = DateTime.MinValue;

        private sealed class PendingBotExpectation
        {
            public string StorageId { get; set; } = string.Empty;
            public string ItemName { get; set; } = string.Empty;
            public int SignedDelta { get; set; }
            public DateTime ExpiresUtc { get; set; }
        }

        public static bool IsFullScanRequested => _fullScanRequested;
        public static DateTime LastFullScanCompletedUtc => _lastFullScanCompletedUtc;

        public static void RequestFullStashScan()
        {
            _fullScanRequested = true;
            _lastFullScanRequestedUtc = DateTime.UtcNow;
        }

        public static void MarkFullStashScanCompleted()
        {
            _fullScanRequested = false;
            _lastFullScanCompletedUtc = DateTime.UtcNow;
        }

        public static string GetStateDirectory()
        {
            if (!string.IsNullOrWhiteSpace(_stateDirOverride))
                return _stateDirOverride;

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            if (string.IsNullOrWhiteSpace(baseDir))
                baseDir = Path.GetDirectoryName(typeof(InventoryLedgerService).Assembly.Location) ?? ".";
            return Path.Combine(baseDir, "Plugins", "DPB2CoreBot", "state");
        }

        public static void Initialize(string stateDirectory = null)
        {
            lock (SyncLock)
            {
                if (!string.IsNullOrWhiteSpace(stateDirectory))
                    _stateDirOverride = stateDirectory;
                _doc = null;
                EnsureLoadedLocked();
            }
        }

        public static void ResetForTests(string tempStateDirectory)
        {
            lock (SyncLock)
            {
                while (PendingEvents.TryDequeue(out _)) { }
                BotExpectations.Clear();
                _stateDirOverride = tempStateDirectory;
                _doc = new StashAndInventoryStateDocument();
                _dirtyState = false;
                _fullScanRequested = false;
                _lastFullScanRequestedUtc = DateTime.MinValue;
                _lastFullScanCompletedUtc = DateTime.MinValue;
                SaveDebounceSw.Restart();
            }
        }

        private static string StatePath => Path.Combine(GetStateDirectory(), StateFileName);
        private static string LedgerPath => Path.Combine(GetStateDirectory(), LedgerFileName);

        private static void EnsureLoadedLocked()
        {
            if (_doc != null)
                return;

            _doc = new StashAndInventoryStateDocument();
            try
            {
                string path = StatePath;
                if (File.Exists(path))
                {
                    var loaded = JsonConvert.DeserializeObject<StashAndInventoryStateDocument>(File.ReadAllText(path));
                    if (loaded != null && loaded.Containers != null)
                    {
                        _doc = loaded;
                        foreach (var snap in _doc.Containers.Values)
                        {
                            if (snap != null)
                            {
                                snap.Items ??= new List<InventoryItemRecord>();
                                snap.RebuildTotals();
                            }
                        }
                        _doc.GoldByCharacter ??= new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                    }
                }
            }
            catch
            {
                _doc = new StashAndInventoryStateDocument();
            }
        }

        public static string ComputeFingerprint(InventoryItemRecord item)
        {
            if (item == null) return string.Empty;

            if (item.IsStackable)
            {
                string stackKey = $"S|{item.Name?.Trim()}|{item.ItemClass?.Trim()}|{item.Rarity?.Trim()}|{item.IsCorrupted}";
                return ShortSha256(stackKey);
            }

            var sb = new StringBuilder(256);
            sb.Append("N|").Append(item.BaseType ?? item.Name ?? string.Empty)
              .Append('|').Append(item.FullName ?? string.Empty)
              .Append('|').Append(item.ItemClass ?? string.Empty)
              .Append('|').Append(item.Rarity ?? string.Empty)
              .Append('|').Append(item.ItemLevel)
              .Append('|').Append(item.Quality)
              .Append('|').Append(item.Sockets)
              .Append('|').Append(item.IsIdentified ? 1 : 0)
              .Append('|').Append(item.IsCorrupted ? 1 : 0)
              .Append('|').Append(item.WaystoneTier)
              .Append('|').Append(item.TabletType ?? string.Empty)
              .Append('|').Append(item.RenderArt ?? string.Empty);

            if (item.Affixes != null && item.Affixes.Count > 0)
            {
                sb.Append('|');
                foreach (var af in item.Affixes.OrderBy(a => a, StringComparer.OrdinalIgnoreCase))
                    sb.Append(af).Append(';');
            }
            else if (item.StatSummary != null && item.StatSummary.Count > 0)
            {
                sb.Append('|');
                foreach (var kv in item.StatSummary.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                    sb.Append(kv.Key).Append('=').Append(kv.Value.ToString("0.###")).Append(';');
            }

            return ShortSha256(sb.ToString());
        }

        private static string ShortSha256(string input)
        {
            using var sha = SHA256.Create();
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(input ?? string.Empty));
            var hex = new StringBuilder(16);
            for (int i = 0; i < 8; i++)
                hex.Append(hash[i].ToString("x2"));
            return hex.ToString();
        }

        public static void SetCharacterGold(string league, string characterName, long gold)
        {
            if (string.IsNullOrWhiteSpace(characterName)) return;
            lock (SyncLock)
            {
                EnsureLoadedLocked();
                string key = $"{(string.IsNullOrWhiteSpace(league) ? "Standard" : league.Trim())}|{characterName.Trim()}";
                if (!_doc.GoldByCharacter.TryGetValue(key, out long prev) || prev != gold)
                {
                    _doc.GoldByCharacter[key] = Math.Max(0, gold);
                    _dirtyState = true;
                }
            }
        }

        /// <summary>
        /// Records an immutable event into the append-only ledger queue and registers a short correlation
        /// expectation so the next opportunistic container reconcile does not emit duplicate ManualReconcile events.
        /// </summary>
        public static void RecordEvent(InventoryLedgerEvent evt, string sourceStorageId = null, string targetStorageId = null)
        {
            if (evt == null) return;
            if (string.IsNullOrWhiteSpace(evt.EventId))
                evt.EventId = Guid.NewGuid().ToString("N");
            if (evt.TimestampUtc == default)
                evt.TimestampUtc = DateTime.UtcNow;

            PendingEvents.Enqueue(evt);
            while (PendingEvents.Count > MaxPendingEvents && PendingEvents.TryDequeue(out _)) { }

            int absQty = Math.Abs(evt.QuantityDelta) > 0 ? Math.Abs(evt.QuantityDelta) : 1;
            if (!string.IsNullOrWhiteSpace(evt.ItemName))
            {
                lock (SyncLock)
                {
                    DateTime exp = DateTime.UtcNow.AddSeconds(DefaultBotCorrelationWindowSeconds);
                    PruneExpectationsLocked();
                    if (!string.IsNullOrWhiteSpace(sourceStorageId))
                    {
                        BotExpectations.Add(new PendingBotExpectation
                        {
                            StorageId = sourceStorageId,
                            ItemName = evt.ItemName,
                            SignedDelta = -absQty,
                            ExpiresUtc = exp
                        });
                    }
                    if (!string.IsNullOrWhiteSpace(targetStorageId))
                    {
                        BotExpectations.Add(new PendingBotExpectation
                        {
                            StorageId = targetStorageId,
                            ItemName = evt.ItemName,
                            SignedDelta = absQty,
                            ExpiresUtc = exp
                        });
                    }

                    // Optimistic stock adjustment on source/target snapshots when already tracked
                    EnsureLoadedLocked();
                    if (!string.IsNullOrWhiteSpace(sourceStorageId) && _doc.Containers.TryGetValue(sourceStorageId, out var srcSnap))
                    {
                        ApplyOptimisticDeltaLocked(srcSnap, evt.ItemName, -absQty);
                        _dirtyState = true;
                    }
                    if (!string.IsNullOrWhiteSpace(targetStorageId) && _doc.Containers.TryGetValue(targetStorageId, out var dstSnap) &&
                        evt.Kind != InventoryLedgerEventKind.CraftConsume)
                    {
                        dstSnap.LastMutatedUtc = DateTime.UtcNow;
                        _dirtyState = true;
                    }
                }
            }
        }

        private static void ApplyOptimisticDeltaLocked(InventoryContainerSnapshot snap, string itemName, int signedDelta)
        {
            if (snap == null || string.IsNullOrWhiteSpace(itemName) || signedDelta == 0) return;
            snap.LastMutatedUtc = DateTime.UtcNow;
            if (signedDelta < 0)
            {
                int remaining = -signedDelta;
                for (int i = snap.Items.Count - 1; i >= 0 && remaining > 0; i--)
                {
                    var it = snap.Items[i];
                    if (it == null || !string.Equals(it.Name, itemName, StringComparison.OrdinalIgnoreCase))
                        continue;
                    int cur = Math.Max(1, it.StackCount);
                    if (cur <= remaining)
                    {
                        remaining -= cur;
                        snap.Items.RemoveAt(i);
                    }
                    else
                    {
                        it.StackCount = cur - remaining;
                        remaining = 0;
                    }
                }
                snap.RebuildTotals();
            }
        }

        private static void PruneExpectationsLocked()
        {
            DateTime now = DateTime.UtcNow;
            BotExpectations.RemoveAll(e => e.ExpiresUtc <= now || e.SignedDelta == 0);
        }

        private static bool ConsumeMatchingExpectationLocked(string storageId, string itemName, int observedDelta)
        {
            if (observedDelta == 0) return false;
            PruneExpectationsLocked();
            var match = BotExpectations.FirstOrDefault(e =>
                string.Equals(e.StorageId, storageId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.ItemName, itemName, StringComparison.OrdinalIgnoreCase) &&
                Math.Sign(e.SignedDelta) == Math.Sign(observedDelta));
            if (match == null)
                return false;

            if (Math.Abs(match.SignedDelta) >= Math.Abs(observedDelta))
                match.SignedDelta -= observedDelta;
            else
                match.SignedDelta = 0;

            if (match.SignedDelta == 0)
                BotExpectations.Remove(match);
            return true;
        }

        /// <summary>
        /// Opportunistically reconciles a live container snapshot against cached shadow state.
        /// Emits ManualReconcile* events only for unexpected deltas not explained by recent bot actions.
        /// </summary>
        public static ContainerReconcileDiff ReconcileContainer(
            InventoryContainerKey key,
            IReadOnlyList<InventoryItemRecord> liveItems,
            bool isAuthoritativeComplete = true,
            int totalCells = 0,
            string characterName = null,
            string areaName = null)
        {
            var diff = new ContainerReconcileDiff();
            if (key == null) return diff;

            string storageId = key.BuildStorageId();
            var normalized = new List<InventoryItemRecord>();
            if (liveItems != null)
            {
                foreach (var it in liveItems)
                {
                    if (it == null || string.IsNullOrWhiteSpace(it.Name)) continue;
                    if (string.IsNullOrWhiteSpace(it.Fingerprint))
                        it.Fingerprint = ComputeFingerprint(it);
                    if (it.StackCount <= 0)
                        it.StackCount = 1;
                    normalized.Add(it);
                }
            }

            var newTotals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var it in normalized)
            {
                newTotals.TryGetValue(it.Name, out int cur);
                newTotals[it.Name] = cur + it.StackCount;
            }

            int usedCells = normalized.Sum(i => Math.Max(1, i.Width) * Math.Max(1, i.Height));
            DateTime now = DateTime.UtcNow;

            lock (SyncLock)
            {
                EnsureLoadedLocked();
                bool existed = _doc.Containers.TryGetValue(storageId, out var prev);
                if (!existed || prev == null)
                {
                    diff.WasFirstScan = true;
                    diff.Added.AddRange(normalized);
                }
                else
                {
                    var oldTotals = prev.TotalsByName ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    var allNames = new HashSet<string>(oldTotals.Keys, StringComparer.OrdinalIgnoreCase);
                    allNames.UnionWith(newTotals.Keys);

                    foreach (var name in allNames)
                    {
                        oldTotals.TryGetValue(name, out int oldQty);
                        newTotals.TryGetValue(name, out int newQty);
                        int delta = newQty - oldQty;
                        if (delta == 0) continue;

                        if (ConsumeMatchingExpectationLocked(storageId, name, delta))
                        {
                            diff.SuppressedBotMatchedChanges++;
                            continue;
                        }

                        var sampleItem = normalized.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))
                                         ?? prev.Items?.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));

                        InventoryLedgerEventKind kind;
                        if (oldQty == 0 && newQty > 0)
                        {
                            kind = InventoryLedgerEventKind.ManualReconcileAdded;
                            if (sampleItem != null) diff.Added.Add(sampleItem);
                        }
                        else if (oldQty > 0 && newQty == 0)
                        {
                            kind = InventoryLedgerEventKind.ManualReconcileRemoved;
                            if (sampleItem != null) diff.Removed.Add(sampleItem);
                        }
                        else
                        {
                            kind = InventoryLedgerEventKind.ManualReconcileDelta;
                            diff.QuantityDeltas.Add((name, oldQty, newQty));
                        }

                        diff.EmittedManualEvents++;
                        PendingEvents.Enqueue(new InventoryLedgerEvent
                        {
                            TimestampUtc = now,
                            League = key.League ?? "Standard",
                            CharacterName = characterName ?? key.CharacterName ?? string.Empty,
                            AreaName = areaName ?? string.Empty,
                            Kind = kind,
                            SourceContainer = delta < 0 ? key.BuildDisplayLabel() : string.Empty,
                            TargetContainer = delta > 0 ? key.BuildDisplayLabel() : string.Empty,
                            ItemName = name,
                            FullName = sampleItem?.DisplayName ?? name,
                            ItemClass = sampleItem?.ItemClass ?? string.Empty,
                            Rarity = sampleItem?.Rarity ?? string.Empty,
                            Fingerprint = sampleItem?.Fingerprint ?? string.Empty,
                            QuantityDelta = delta,
                            EstimatedValueEx = sampleItem != null ? sampleItem.EstimatedEx * Math.Abs(delta) : 0.0,
                            Notes = "Opportunistic container reconcile diff"
                        });
                    }
                }

                var updated = new InventoryContainerSnapshot
                {
                    StorageId = storageId,
                    Key = key,
                    LastScannedUtc = now,
                    LastMutatedUtc = now,
                    IsComplete = isAuthoritativeComplete,
                    IsStale = false,
                    TotalCells = totalCells > 0 ? totalCells : (prev?.TotalCells ?? 0),
                    UsedCells = usedCells,
                    Items = normalized
                };
                updated.RebuildTotals();
                _doc.Containers[storageId] = updated;
                _doc.UpdatedAtUtc = now;
                _dirtyState = true;
            }

            return diff;
        }

        public static void MarkContainerStale(InventoryContainerKey key)
        {
            if (key == null) return;
            lock (SyncLock)
            {
                EnsureLoadedLocked();
                if (_doc.Containers.TryGetValue(key.BuildStorageId(), out var snap) && snap != null)
                {
                    snap.IsStale = true;
                    _dirtyState = true;
                }
            }
        }

        public static void MarkTabTypeStale(string league, string tabType)
        {
            if (string.IsNullOrWhiteSpace(tabType)) return;
            lock (SyncLock)
            {
                EnsureLoadedLocked();
                foreach (var snap in _doc.Containers.Values)
                {
                    if (snap?.Key != null &&
                        string.Equals(snap.Key.League, league, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(snap.Key.TabType, tabType, StringComparison.OrdinalIgnoreCase))
                    {
                        snap.IsStale = true;
                        _dirtyState = true;
                    }
                }
            }
        }

        public static bool IsTabFresh(string league, string tabType, TimeSpan maxAge)
        {
            lock (SyncLock)
            {
                EnsureLoadedLocked();
                DateTime cutoff = DateTime.UtcNow - maxAge;
                var matches = _doc.Containers.Values
                    .Where(s => s?.Key != null &&
                                s.Key.Kind == InventoryContainerKind.StashTab &&
                                string.Equals(s.Key.League, league, StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(s.Key.TabType, tabType, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                return matches.Count > 0 && matches.All(m => m.IsComplete && !m.IsStale && m.LastScannedUtc >= cutoff);
            }
        }

        public static bool IsContainerFresh(InventoryContainerKey key, TimeSpan maxAge)
        {
            if (key == null) return false;
            lock (SyncLock)
            {
                EnsureLoadedLocked();
                if (!_doc.Containers.TryGetValue(key.BuildStorageId(), out var snap) || snap == null)
                    return false;
                return snap.IsComplete && !snap.IsStale && (DateTime.UtcNow - snap.LastScannedUtc) <= maxAge;
            }
        }

        public static int GetTotalStock(string league, string itemName, out Dictionary<string, int> byContainer)
        {
            byContainer = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(itemName)) return 0;

            int total = 0;
            lock (SyncLock)
            {
                EnsureLoadedLocked();
                foreach (var snap in _doc.Containers.Values)
                {
                    if (snap?.Key == null || !string.Equals(snap.Key.League, league, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (snap.TotalsByName != null && snap.TotalsByName.TryGetValue(itemName, out int qty) && qty > 0)
                    {
                        string label = snap.Key.BuildDisplayLabel();
                        byContainer.TryGetValue(label, out int existing);
                        byContainer[label] = existing + qty;
                        total += qty;
                    }
                }
            }
            return total;
        }

        public static int GetStashStock(string league, string itemName)
        {
            if (string.IsNullOrWhiteSpace(itemName)) return 0;
            int total = 0;
            lock (SyncLock)
            {
                EnsureLoadedLocked();
                foreach (var snap in _doc.Containers.Values)
                {
                    if (snap?.Key == null || snap.Key.Kind != InventoryContainerKind.StashTab)
                        continue;
                    if (!string.Equals(snap.Key.League, league, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (snap.TotalsByName != null && snap.TotalsByName.TryGetValue(itemName, out int qty))
                        total += qty;
                }
            }
            return total;
        }

        public static Dictionary<int, int> GetWaystoneCountsByTier(string league)
        {
            var counts = new Dictionary<int, int>();
            lock (SyncLock)
            {
                EnsureLoadedLocked();
                foreach (var snap in _doc.Containers.Values)
                {
                    if (snap?.Key == null || snap.Key.Kind != InventoryContainerKind.StashTab)
                        continue;
                    if (!string.Equals(snap.Key.League, league, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (snap.Items == null) continue;
                    foreach (var it in snap.Items)
                    {
                        if (it != null && it.WaystoneTier > 0)
                        {
                            counts.TryGetValue(it.WaystoneTier, out int cur);
                            counts[it.WaystoneTier] = cur + Math.Max(1, it.StackCount);
                        }
                    }
                }
            }
            return counts;
        }

        public static int GetHighestAvailableWaystoneTier(string league, int maxCap = 16)
        {
            var counts = GetWaystoneCountsByTier(league);
            return counts
                .Where(kv => kv.Key >= 1 && kv.Key <= maxCap && kv.Value > 0)
                .Select(kv => kv.Key)
                .DefaultIfEmpty(0)
                .Max();
        }

        public static Dictionary<string, int> GetTabletCountsByType(string league)
        {
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            lock (SyncLock)
            {
                EnsureLoadedLocked();
                foreach (var snap in _doc.Containers.Values)
                {
                    if (snap?.Key == null || snap.Key.Kind != InventoryContainerKind.StashTab)
                        continue;
                    if (!string.Equals(snap.Key.League, league, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (snap.Items == null) continue;
                    foreach (var it in snap.Items)
                    {
                        if (it != null && !string.IsNullOrWhiteSpace(it.TabletType))
                        {
                            counts.TryGetValue(it.TabletType, out int cur);
                            counts[it.TabletType] = cur + Math.Max(1, it.StackCount);
                        }
                    }
                }
            }
            return counts;
        }

        public static List<InventoryItemLocation> FindItems(string league, Func<InventoryContainerKey, InventoryItemRecord, bool> predicate, int limit = 500)
        {
            var results = new List<InventoryItemLocation>();
            if (predicate == null) return results;

            lock (SyncLock)
            {
                EnsureLoadedLocked();
                foreach (var snap in _doc.Containers.Values)
                {
                    if (snap?.Key == null || !string.Equals(snap.Key.League, league, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (snap.Items == null) continue;
                    foreach (var it in snap.Items)
                    {
                        if (it == null) continue;
                        if (predicate(snap.Key, it))
                        {
                            results.Add(new InventoryItemLocation
                            {
                                Container = snap.Key,
                                Item = it,
                                LastScannedUtc = snap.LastScannedUtc,
                                IsStale = snap.IsStale
                            });
                            if (results.Count >= limit)
                                return results;
                        }
                    }
                }
            }
            return results;
        }

        public static HashSet<int> FindStashTabIndicesMatching(string league, Func<InventoryItemRecord, bool> predicate)
        {
            var indices = new HashSet<int>();
            if (predicate == null) return indices;

            lock (SyncLock)
            {
                EnsureLoadedLocked();
                foreach (var snap in _doc.Containers.Values)
                {
                    if (snap?.Key == null || snap.Key.Kind != InventoryContainerKind.StashTab)
                        continue;
                    if (!string.Equals(snap.Key.League, league, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (snap.IsStale || !snap.IsComplete)
                    {
                        indices.Add(snap.Key.TabDisplayIndex);
                        continue;
                    }
                    if (snap.Items != null && snap.Items.Any(it => it != null && predicate(it)))
                        indices.Add(snap.Key.TabDisplayIndex);
                }
            }
            return indices;
        }

        public static List<InventoryContainerSnapshot> GetContainerSnapshots(string league, InventoryContainerKind? kind = null, string characterName = null)
        {
            lock (SyncLock)
            {
                EnsureLoadedLocked();
                return _doc.Containers.Values
                    .Where(s => s?.Key != null &&
                                (string.IsNullOrWhiteSpace(league) || string.Equals(s.Key.League, league, StringComparison.OrdinalIgnoreCase)) &&
                                (!kind.HasValue || s.Key.Kind == kind.Value) &&
                                (string.IsNullOrWhiteSpace(characterName) || !s.Key.IsCharacterScoped ||
                                 string.Equals(s.Key.CharacterName, characterName, StringComparison.OrdinalIgnoreCase)))
                    .OrderBy(s => s.Key.Kind)
                    .ThenBy(s => s.Key.TabDisplayIndex)
                    .ThenBy(s => s.Key.SubCategory)
                    .ThenBy(s => s.Key.PageIndex)
                    .ToList();
            }
        }

        public static Dictionary<string, int> GetStockByNameInStash(string league, IEnumerable<string> tabTypes = null)
        {
            var filter = tabTypes != null
                ? new HashSet<string>(tabTypes.Where(t => !string.IsNullOrWhiteSpace(t)), StringComparer.OrdinalIgnoreCase)
                : null;
            var totals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            lock (SyncLock)
            {
                EnsureLoadedLocked();
                foreach (var snap in _doc.Containers.Values)
                {
                    if (snap?.Key == null || snap.Key.Kind != InventoryContainerKind.StashTab)
                        continue;
                    if (!string.Equals(snap.Key.League, league, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (filter != null && !filter.Contains(snap.Key.TabType ?? string.Empty))
                        continue;
                    if (snap.TotalsByName == null) continue;
                    foreach (var kv in snap.TotalsByName)
                    {
                        totals.TryGetValue(kv.Key, out int cur);
                        totals[kv.Key] = cur + kv.Value;
                    }
                }
            }
            return totals;
        }

        public static NetWorthSummary ComputeNetWorthSummary(
            string league,
            string characterName,
            Func<string, double> exaltPriceLookup = null,
            DateTime? sessionSinceUtc = null)
        {
            var summary = new NetWorthSummary
            {
                League = league ?? "Standard",
                CharacterName = characterName ?? string.Empty,
                ComputedAtUtc = DateTime.UtcNow
            };

            double PriceItem(InventoryItemRecord it)
            {
                if (it == null) return 0.0;
                if (it.EstimatedEx > 0.0)
                    return it.EstimatedEx * Math.Max(1, it.StackCount);
                if (exaltPriceLookup != null && !string.IsNullOrWhiteSpace(it.Name))
                {
                    double unit = exaltPriceLookup(it.Name);
                    if (unit > 0.0)
                        return unit * Math.Max(1, it.StackCount);
                }
                return 0.0;
            }

            var seenTabs = new HashSet<int>();
            var staleTabs = new HashSet<int>();

            lock (SyncLock)
            {
                EnsureLoadedLocked();
                string goldKey = $"{summary.League}|{summary.CharacterName}";
                if (_doc.GoldByCharacter.TryGetValue(goldKey, out long gold))
                    summary.Gold = gold;

                foreach (var snap in _doc.Containers.Values)
                {
                    if (snap?.Key == null || !string.Equals(snap.Key.League, summary.League, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (snap.Key.IsCharacterScoped &&
                        !string.IsNullOrWhiteSpace(summary.CharacterName) &&
                        !string.Equals(snap.Key.CharacterName, summary.CharacterName, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (snap.Key.Kind == InventoryContainerKind.StashTab)
                    {
                        seenTabs.Add(snap.Key.TabDisplayIndex);
                        if (snap.IsStale || !snap.IsComplete)
                            staleTabs.Add(snap.Key.TabDisplayIndex);
                    }

                    if (snap.Items == null) continue;
                    summary.TotalItemEntries += snap.Items.Count;

                    foreach (var it in snap.Items)
                    {
                        double val = PriceItem(it);
                        if (snap.Key.Kind == InventoryContainerKind.Equipped ||
                            snap.Key.Kind == InventoryContainerKind.Flask ||
                            snap.Key.Kind == InventoryContainerKind.Charm)
                        {
                            summary.EquippedGearEx += val;
                        }
                        else if (snap.Key.Kind == InventoryContainerKind.AngeTab)
                        {
                            summary.AngeListedEx += val;
                        }
                        else if (it.WaystoneTier > 0 || !string.IsNullOrWhiteSpace(it.TabletType))
                        {
                            summary.WaystonesAndTabletsEx += val;
                        }
                        else if (string.Equals(snap.Key.TabType, "Currency", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(it.ItemClass, "Currency", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(it.ItemClass, "StackableCurrency", StringComparison.OrdinalIgnoreCase))
                        {
                            summary.LiquidCurrencyEx += val;
                        }
                        else if (string.Equals(snap.Key.TabType, "Essence", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(snap.Key.TabType, "Delirium", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(snap.Key.TabType, "SocketableStash", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(snap.Key.TabType, "BreachStash", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(snap.Key.TabType, "RitualStash", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(snap.Key.TabType, "AbyssStash", StringComparison.OrdinalIgnoreCase))
                        {
                            summary.MaterialsEx += val;
                        }
                        else
                        {
                            summary.OtherStashEx += val;
                        }
                    }
                }
            }

            summary.TrackedStashTabs = seenTabs.Count;
            summary.StaleStashTabs = staleTabs.Count;
            summary.LiquidCurrencyEx = Math.Round(summary.LiquidCurrencyEx, 2);
            summary.MaterialsEx = Math.Round(summary.MaterialsEx, 2);
            summary.WaystonesAndTabletsEx = Math.Round(summary.WaystonesAndTabletsEx, 2);
            summary.EquippedGearEx = Math.Round(summary.EquippedGearEx, 2);
            summary.AngeListedEx = Math.Round(summary.AngeListedEx, 2);
            summary.OtherStashEx = Math.Round(summary.OtherStashEx, 2);

            if (sessionSinceUtc.HasValue)
            {
                var recent = QueryEvents(kind: null, itemQuery: null, sinceUtc: sessionSinceUtc, limit: 2000);
                foreach (var ev in recent)
                {
                    if (ev.Kind == InventoryLedgerEventKind.LootPickup)
                        summary.SessionLootedEx += ev.EstimatedValueEx;
                    else if (ev.Kind == InventoryLedgerEventKind.CraftConsume)
                        summary.SessionCraftSpentEx += ev.EstimatedValueEx;
                    else if (ev.Kind == InventoryLedgerEventKind.CraftProduce)
                        summary.SessionCraftProducedEx += ev.EstimatedValueEx;
                    else if (ev.Kind == InventoryLedgerEventKind.TradeSell || ev.Kind == InventoryLedgerEventKind.AngeCollectEarnings)
                        summary.SessionTradeNetEx += ev.EstimatedValueEx;
                    else if (ev.Kind == InventoryLedgerEventKind.TradeBuy)
                        summary.SessionTradeNetEx -= ev.EstimatedValueEx;
                }
                summary.SessionLootedEx = Math.Round(summary.SessionLootedEx, 2);
                summary.SessionCraftSpentEx = Math.Round(summary.SessionCraftSpentEx, 2);
                summary.SessionCraftProducedEx = Math.Round(summary.SessionCraftProducedEx, 2);
                summary.SessionTradeNetEx = Math.Round(summary.SessionTradeNetEx, 2);
            }

            return summary;
        }

        public static List<InventoryLedgerEvent> QueryEvents(
            InventoryLedgerEventKind? kind = null,
            string itemQuery = null,
            DateTime? sinceUtc = null,
            int limit = 200)
        {
            limit = Math.Clamp(limit, 1, 2000);
            var matched = new List<InventoryLedgerEvent>();

            // Include queued (not yet flushed) events first
            foreach (var ev in PendingEvents.ToArray())
            {
                if (MatchesEventFilter(ev, kind, itemQuery, sinceUtc))
                    matched.Add(ev);
            }

            try
            {
                string path = LedgerPath;
                if (File.Exists(path))
                {
                    string[] lines = File.ReadAllLines(path);
                    for (int i = lines.Length - 1; i >= 0 && matched.Count < limit; i--)
                    {
                        if (string.IsNullOrWhiteSpace(lines[i])) continue;
                        try
                        {
                            var ev = JsonConvert.DeserializeObject<InventoryLedgerEvent>(lines[i]);
                            if (ev != null && MatchesEventFilter(ev, kind, itemQuery, sinceUtc))
                                matched.Add(ev);
                        }
                        catch { }
                    }
                }
            }
            catch { }

            return matched
                .OrderByDescending(e => e.TimestampUtc)
                .Take(limit)
                .ToList();
        }

        private static bool MatchesEventFilter(InventoryLedgerEvent ev, InventoryLedgerEventKind? kind, string itemQuery, DateTime? sinceUtc)
        {
            if (ev == null) return false;
            if (kind.HasValue && ev.Kind != kind.Value) return false;
            if (sinceUtc.HasValue && ev.TimestampUtc < sinceUtc.Value) return false;
            if (!string.IsNullOrWhiteSpace(itemQuery))
            {
                bool hit = (ev.ItemName?.IndexOf(itemQuery, StringComparison.OrdinalIgnoreCase) >= 0) ||
                           (ev.FullName?.IndexOf(itemQuery, StringComparison.OrdinalIgnoreCase) >= 0) ||
                           (ev.Fingerprint?.Equals(itemQuery, StringComparison.OrdinalIgnoreCase) == true);
                if (!hit) return false;
            }
            return true;
        }

        /// <summary>
        /// Debounced flush safe to call periodically from bot tick / town chores.
        /// </summary>
        public static void FlushIfDue()
        {
            if (!_dirtyState && PendingEvents.IsEmpty)
                return;
            if (SaveDebounceSw.ElapsedMilliseconds < MinSaveIntervalMs)
                return;
            Flush();
        }

        /// <summary>
        /// Atomically persists StashAndInventoryState.json and drains queued InventoryLedger.jsonl events.
        /// </summary>
        public static void Flush()
        {
            string dir = GetStateDirectory();
            try { Directory.CreateDirectory(dir); } catch { return; }

            // 1. Drain append-only event ledger
            var batch = new List<InventoryLedgerEvent>();
            while (PendingEvents.TryDequeue(out var ev))
                batch.Add(ev);

            if (batch.Count > 0)
            {
                try
                {
                    string ledgerPath = LedgerPath;
                    RotateLedgerIfOversized(ledgerPath);
                    var sb = new StringBuilder(batch.Count * 220);
                    foreach (var ev in batch)
                        sb.AppendLine(JsonConvert.SerializeObject(ev, Formatting.None));
                    File.AppendAllText(ledgerPath, sb.ToString(), Encoding.UTF8);
                }
                catch { }
            }

            // 2. Atomic snapshot write
            string jsonToWrite = null;
            lock (SyncLock)
            {
                if (_dirtyState && _doc != null)
                {
                    try
                    {
                        jsonToWrite = JsonConvert.SerializeObject(_doc, Formatting.Indented);
                        _dirtyState = false;
                        SaveDebounceSw.Restart();
                    }
                    catch { }
                }
            }

            if (jsonToWrite != null)
            {
                try
                {
                    string target = StatePath;
                    string tmp = target + ".tmp";
                    File.WriteAllText(tmp, jsonToWrite, Encoding.UTF8);
                    if (File.Exists(target))
                        File.Replace(tmp, target, destinationBackupFileName: null, ignoreMetadataErrors: true);
                    else
                        File.Move(tmp, target);
                }
                catch { }
            }
        }

        private static void RotateLedgerIfOversized(string ledgerPath)
        {
            try
            {
                var fi = new FileInfo(ledgerPath);
                if (!fi.Exists || fi.Length < MaxLedgerBytesBeforeRotate)
                    return;

                string archiveName = $"InventoryLedger-{DateTime.UtcNow:yyyyMMdd-HHmmss}.jsonl";
                string archivePath = Path.Combine(Path.GetDirectoryName(ledgerPath) ?? ".", archiveName);
                File.Move(ledgerPath, archivePath);
            }
            catch { }
        }
    }
}
