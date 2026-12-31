using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DreamPoeBot.Loki.Common;
using DreamPoeBot.Loki.Coroutine;
using DreamPoeBot.Loki.Game;
using DreamPoeBot.Loki.Game.GameData;
using DreamPoeBot.Loki.Game.Objects;
using log4net;

namespace DPB2BotSuite.Bot
{
    /// <summary>
    /// Thin DPB2 memory adapter bridging live PoE2 UI/Inventory state into InventoryLedgerService.
    /// Zero-hover memory reads only; never calls Thread.Sleep or Task.Run.
    /// </summary>
    public static class InventoryLedgerGameAdapter
    {
        private static readonly ILog Log = Logger.GetLoggerInstanceForType();
        private static string _lastOpenStashTabKey = string.Empty;

        public static string GetCurrentLeague()
        {
            try
            {
                string league = DPB2CoreSettings.Instance?.ActiveTrade2League;
                if (!string.IsNullOrWhiteSpace(league))
                    return league.Trim();
            }
            catch { }
            return "Standard";
        }

        public static string GetCurrentCharacterName()
        {
            try { return LokiPoe.Me?.Name ?? string.Empty; }
            catch { return string.Empty; }
        }

        public static string GetCurrentAreaName()
        {
            try { return LokiPoe.CurrentWorldArea?.Name ?? string.Empty; }
            catch { return string.Empty; }
        }

        public static InventoryItemRecord MapItem(Item item, string slotName = null, bool includeDetailedStats = true)
        {
            if (item == null || !item.IsValid)
                return null;

            string baseName = item.Name ?? string.Empty;
            string fullName = item.FullName ?? baseName;
            string itemClass = string.Empty;
            string rarity = string.Empty;
            int stack = 1, ilvl = 0, reqLvl = 0, qual = 0, sockets = 0, x = 0, y = 0, w = 1, h = 1;
            bool isId = true, isCorr = false;
            string renderArt = string.Empty, displayNote = string.Empty;
            int wsTier = 0, remUses = 0;
            string tabletType = string.Empty;
            double estEx = 0.0;

            try { itemClass = item.Class ?? string.Empty; } catch { }
            try { rarity = item.Rarity.ToString(); } catch { }
            try { stack = Math.Max(1, item.StackCount); } catch { }
            try { ilvl = item.ItemLevel; } catch { }
            try { reqLvl = item.RequiredLevel; } catch { }
            try { qual = item.Quality; } catch { }
            try { sockets = item.SocketCount; } catch { }
            try { isId = item.IsIdentified; } catch { }
            try { isCorr = item.IsCorrupted; } catch { }
            try { x = item.LocationTopLeft.X; y = item.LocationTopLeft.Y; } catch { }
            try { w = Math.Max(1, item.Size.X); h = Math.Max(1, item.Size.Y); } catch { }
            try { renderArt = item.RenderArt ?? string.Empty; } catch { }
            try { displayNote = item.DisplayNote ?? string.Empty; } catch { }

            try
            {
                if (WaystoneManager.IsWaystone(item))
                    wsTier = WaystoneManager.GetWaystoneTier(item);
            }
            catch { }

            try
            {
                if (TabletManager.IsTablet(item))
                {
                    tabletType = TabletManager.GetTabletTypeKey(item) ?? string.Empty;
                    remUses = TabletManager.GetRemainingUses(item);
                }
            }
            catch { }

            try
            {
                estEx = Poe2AutoCraftingEngine.GetCurrencyExaltRate(baseName, 0.0);
                if (estEx <= 0.0)
                    estEx = Poe2MarketAndMerchantEngine.EstimateNonGearExaltValue(item, out _);
            }
            catch { }

            var rec = new InventoryItemRecord
            {
                LocalId = item.LocalId,
                SlotName = slotName ?? string.Empty,
                Name = baseName,
                FullName = fullName,
                BaseType = baseName,
                ItemClass = itemClass,
                Rarity = rarity,
                StackCount = stack,
                ItemLevel = ilvl,
                RequiredLevel = reqLvl,
                Quality = qual,
                Sockets = sockets,
                IsIdentified = isId,
                IsCorrupted = isCorr,
                RenderArt = renderArt,
                DisplayNote = displayNote,
                WaystoneTier = wsTier,
                TabletType = tabletType,
                RemainingUses = remUses,
                EstimatedEx = Math.Round(estEx, 4),
                X = x,
                Y = y,
                Width = w,
                Height = h
            };

            if (includeDetailedStats && !rec.IsStackable)
            {
                try
                {
                    if (item.Stats != null)
                    {
                        foreach (var kv in item.Stats.Take(24))
                            rec.StatSummary[kv.Key.ToString()] = kv.Value;
                    }
                }
                catch { }

                try
                {
                    if (item.Affixes != null)
                    {
                        foreach (var af in item.Affixes.Take(12))
                        {
                            string afName = !string.IsNullOrWhiteSpace(af?.DisplayName) ? af.DisplayName : af?.InternalName;
                            if (!string.IsNullOrWhiteSpace(afName))
                                rec.Affixes.Add(afName);
                        }
                    }
                }
                catch { }
            }

            rec.Fingerprint = InventoryLedgerService.ComputeFingerprint(rec);
            return rec;
        }

        public static void RecordActionEvent(
            InventoryLedgerEventKind kind,
            Item item,
            int quantityDelta,
            string sourceContainer = null,
            string targetContainer = null,
            string sourceStorageId = null,
            string targetStorageId = null,
            double estimatedValueEx = 0.0,
            int goldDelta = 0,
            string correlationId = null,
            string notes = null)
        {
            if (item == null) return;
            try
            {
                var mapped = MapItem(item, includeDetailedStats: false);
                double val = estimatedValueEx > 0.0
                    ? estimatedValueEx
                    : (mapped != null ? mapped.EstimatedEx * Math.Max(1, Math.Abs(quantityDelta)) : 0.0);
                InventoryLedgerService.RecordEvent(new InventoryLedgerEvent
                {
                    League = GetCurrentLeague(),
                    CharacterName = GetCurrentCharacterName(),
                    AreaName = GetCurrentAreaName(),
                    Kind = kind,
                    SourceContainer = sourceContainer ?? string.Empty,
                    TargetContainer = targetContainer ?? string.Empty,
                    ItemName = mapped?.Name ?? string.Empty,
                    FullName = mapped?.DisplayName ?? string.Empty,
                    ItemClass = mapped?.ItemClass ?? string.Empty,
                    Rarity = mapped?.Rarity ?? string.Empty,
                    Fingerprint = mapped?.Fingerprint ?? string.Empty,
                    QuantityDelta = quantityDelta,
                    EstimatedValueEx = Math.Round(val, 4),
                    GoldDelta = goldDelta,
                    CorrelationId = correlationId ?? string.Empty,
                    Notes = notes ?? string.Empty
                }, sourceStorageId, targetStorageId);
            }
            catch { }
        }

        public static void RecordNamedEvent(
            InventoryLedgerEventKind kind,
            string itemName,
            string itemClass,
            string rarity,
            int quantityDelta,
            string sourceContainer = null,
            string targetContainer = null,
            string sourceStorageId = null,
            string targetStorageId = null,
            double estimatedValueEx = 0.0,
            int goldDelta = 0,
            string correlationId = null,
            string notes = null)
        {
            if (string.IsNullOrWhiteSpace(itemName)) return;
            try
            {
                InventoryLedgerService.RecordEvent(new InventoryLedgerEvent
                {
                    League = GetCurrentLeague(),
                    CharacterName = GetCurrentCharacterName(),
                    AreaName = GetCurrentAreaName(),
                    Kind = kind,
                    SourceContainer = sourceContainer ?? string.Empty,
                    TargetContainer = targetContainer ?? string.Empty,
                    ItemName = itemName,
                    FullName = itemName,
                    ItemClass = itemClass ?? string.Empty,
                    Rarity = rarity ?? string.Empty,
                    QuantityDelta = quantityDelta,
                    EstimatedValueEx = Math.Round(estimatedValueEx, 4),
                    GoldDelta = goldDelta,
                    CorrelationId = correlationId ?? string.Empty,
                    Notes = notes ?? string.Empty
                }, sourceStorageId, targetStorageId);
            }
            catch { }
        }

        public static InventoryContainerKey BuildOpenStashContainerKey(string subCategory = null, int pageIndex = 0)
        {
            var tabInfo = LokiPoe.InGameState.StashUi.StashTabInfo;
            if (tabInfo == null) return null;

            return new InventoryContainerKey
            {
                League = GetCurrentLeague(),
                Kind = InventoryContainerKind.StashTab,
                TabDisplayIndex = tabInfo.DisplayIndex,
                TabName = tabInfo.DisplayName ?? string.Empty,
                TabType = tabInfo.TabType.ToString(),
                SubCategory = subCategory ?? string.Empty,
                PageIndex = pageIndex
            };
        }

        public static InventoryContainerKey BuildBackpackContainerKey() => new InventoryContainerKey
        {
            League = GetCurrentLeague(),
            CharacterName = GetCurrentCharacterName(),
            Kind = InventoryContainerKind.Backpack
        };

        /// <summary>
        /// Opportunistically reconciles whichever stash tab/sub-page is currently open in StashUi.
        /// Zero extra tab switches.
        /// </summary>
        public static ContainerReconcileDiff ReconcileOpenStashTab(bool forceSameTab = false)
        {
            if (!LokiPoe.IsInGame || LokiPoe.Me == null || !LokiPoe.InGameState.StashUi.IsOpened)
                return null;

            var tabInfo = LokiPoe.InGameState.StashUi.StashTabInfo;
            if (tabInfo == null)
                return null;

            try
            {
                string subCat = string.Empty;
                int pageIdx = 0;
                int totalCells = 0;
                var items = new List<InventoryItemRecord>();
                // Specialty tabs (Currency, Essence, Delirium, SocketableStash) expose N slot wrappers
                // whose Inventory.Items often point to the SAME backing Inventory object.
                // Deduplicate by native Item.Address and LocalId so each slot is recorded once.
                var seenItemAddresses = new HashSet<long>();
                var seenItemLocalIds = new HashSet<int>();

                bool TryTrackUniqueItem(Item it)
                {
                    if (it == null || !it.IsValid) return false;
                    long addr = 0;
                    try { addr = it.Address; } catch { }
                    if (addr != 0 && !seenItemAddresses.Add(addr))
                        return false;
                    int localId = 0;
                    try { localId = it.LocalId; } catch { }
                    if (localId != 0 && !seenItemLocalIds.Add(localId))
                        return false;
                    return true;
                }

                void AddFromControl(InventoryControlWrapper ctrl)
                {
                    if (ctrl == null) return;
                    try
                    {
                        if (ctrl.HasCustomTabOverride && ctrl.CustomTabItem != null && ctrl.CustomTabItem.IsValid)
                        {
                            if (!TryTrackUniqueItem(ctrl.CustomTabItem))
                                return;
                            var rec = MapItem(ctrl.CustomTabItem);
                            if (rec != null) items.Add(rec);
                            return;
                        }
                    }
                    catch { }

                    try
                    {
                        var inv = ctrl.Inventory;
                        if (inv?.Items == null) return;
                        if (totalCells == 0 && inv.Rows > 0 && inv.Cols > 0)
                            totalCells = inv.Rows * inv.Cols;
                        foreach (var it in inv.Items)
                        {
                            if (!TryTrackUniqueItem(it))
                                continue;
                            var rec = MapItem(it);
                            if (rec != null) items.Add(rec);
                        }
                    }
                    catch { }
                }

                switch (tabInfo.TabType)
                {
                    case InventoryTabType.Currency:
                        try
                        {
                            var allCurr = LokiPoe.InGameState.StashUi.CurrencyTab.All;
                            if (allCurr != null)
                                foreach (var c in allCurr) AddFromControl(c);
                        }
                        catch { }
                        break;

                    case InventoryTabType.Essence:
                        try
                        {
                            var allEss = LokiPoe.InGameState.StashUi.EssenceTab.OnlyEssences;
                            if (allEss != null)
                                foreach (var c in allEss) AddFromControl(c);
                        }
                        catch { }
                        break;

                    case InventoryTabType.Delirium:
                        try
                        {
                            var allDel = LokiPoe.InGameState.StashUi.DeliriumTab.AllCurrency;
                            if (allDel != null)
                                foreach (var c in allDel) AddFromControl(c);
                        }
                        catch { }
                        break;

                    case InventoryTabType.SocketableStash:
                        try
                        {
                            var runes = LokiPoe.InGameState.StashUi.SocketableTab.Runes;
                            if (runes != null) foreach (var c in runes) AddFromControl(c);
                        }
                        catch { }
                        try
                        {
                            var cores = LokiPoe.InGameState.StashUi.SocketableTab.SoulCores;
                            if (cores != null) foreach (var c in cores) AddFromControl(c);
                        }
                        catch { }
                        break;

                    case InventoryTabType.Map:
                        try
                        {
                            var pg = LokiPoe.InGameState.StashUi.MapsTab.ReadCurrentPage();
                            if (pg == null || pg.State != MapStashPageState.Ready)
                                return null;
                            subCat = $"T{pg.Tier}";
                            pageIdx = Math.Max(0, pg.PageIndex);
                            if (pg.Items != null)
                            {
                                foreach (var it in pg.Items)
                                {
                                    var rec = MapItem(it);
                                    if (rec != null) items.Add(rec);
                                }
                            }
                            else
                            {
                                AddFromControl(pg.InventoryControl ?? LokiPoe.InGameState.StashUi.MapsTab.InventoryControl);
                            }
                        }
                        catch { return null; }
                        break;

                    case InventoryTabType.Fragment:
                        try
                        {
                            var fpg = LokiPoe.InGameState.StashUi.FragmentTab.ReadCurrentPage();
                            if (fpg == null || fpg.State != FragmentStashPageState.Ready)
                                return null;
                            subCat = string.IsNullOrWhiteSpace(fpg.SubCategory) ? fpg.Category.ToString() : fpg.SubCategory;
                            pageIdx = Math.Max(0, fpg.PageIndex);
                            if (fpg.Items != null)
                            {
                                foreach (var it in fpg.Items)
                                {
                                    var rec = MapItem(it);
                                    if (rec != null) items.Add(rec);
                                }
                            }
                            else
                            {
                                AddFromControl(fpg.InventoryControl);
                            }
                        }
                        catch { return null; }
                        break;

                    default:
                        AddFromControl(LokiPoe.InGameState.StashUi.InventoryControl);
                        break;
                }

                var key = BuildOpenStashContainerKey(subCat, pageIdx);
                if (key == null) return null;

                string storageId = key.BuildStorageId();
                if (!forceSameTab && string.Equals(_lastOpenStashTabKey, storageId, StringComparison.OrdinalIgnoreCase))
                {
                    if (InventoryLedgerService.IsContainerFresh(key, TimeSpan.FromSeconds(15)))
                        return null;
                }

                _lastOpenStashTabKey = storageId;
                var diff = InventoryLedgerService.ReconcileContainer(
                    key,
                    items,
                    isAuthoritativeComplete: true,
                    totalCells: totalCells,
                    characterName: GetCurrentCharacterName(),
                    areaName: GetCurrentAreaName());

                if (diff != null && diff.EmittedManualEvents > 0)
                {
                    Log.InfoFormat("[InventoryLedger] Reconciled '{0}': +{1} -{2} Δ{3} (manual={4}, botMatched={5}).",
                        key.BuildDisplayLabel(), diff.Added.Count, diff.Removed.Count, diff.QuantityDeltas.Count,
                        diff.EmittedManualEvents, diff.SuppressedBotMatchedChanges);
                }

                return diff;
            }
            catch (Exception ex)
            {
                Log.DebugFormat("[InventoryLedger] ReconcileOpenStashTab skipped: {0}", ex.Message);
                return null;
            }
        }

        /// <summary>
        /// Reconciles live Backpack, Equipped gear (including Weapon Set 2), Flasks, and Charms.
        /// Safe to call periodically (zero UI switching).
        /// </summary>
        public static void ReconcileBackpackAndEquipment()
        {
            if (!LokiPoe.IsInGame || LokiPoe.Me == null)
                return;

            string league = GetCurrentLeague();
            string charName = GetCurrentCharacterName();
            string areaName = GetCurrentAreaName();

            try
            {
                InventoryLedgerService.SetCharacterGold(league, charName, LokiPoe.InstanceInfo.PlayerGolds);
            }
            catch { }

            // 1. Backpack
            try
            {
                var bpInv = LokiPoe.InGameState.InventoryUi.InventoryControl_Main?.Inventory
                            ?? LokiPoe.InstanceInfo.GetPlayerInventoryBySlot(InventorySlot.Main);
                if (bpInv?.Items != null)
                {
                    var bpItems = new List<InventoryItemRecord>();
                    foreach (var it in bpInv.Items)
                    {
                        var rec = MapItem(it);
                        if (rec != null) bpItems.Add(rec);
                    }
                    int cells = bpInv.Rows > 0 && bpInv.Cols > 0 ? bpInv.Rows * bpInv.Cols : 60;
                    InventoryLedgerService.ReconcileContainer(
                        BuildBackpackContainerKey(),
                        bpItems,
                        isAuthoritativeComplete: true,
                        totalCells: cells,
                        characterName: charName,
                        areaName: areaName);
                }
            }
            catch { }

            // 2. Equipped gear (Primary + Weapon Set 2)
            try
            {
                var eqSlots = new (string Slot, InventoryControlWrapper Ctrl)[]
                {
                    ("PrimaryMainHand", LokiPoe.InGameState.InventoryUi.InventoryControl_PrimaryMainHand),
                    ("PrimaryOffHand", LokiPoe.InGameState.InventoryUi.InventoryControl_PrimaryOffHand),
                    ("SecondaryMainHand", LokiPoe.InGameState.InventoryUi.InventoryControl_SecondaryMainHand),
                    ("SecondaryOffHand", LokiPoe.InGameState.InventoryUi.InventoryControl_SecondaryOffHand),
                    ("Head", LokiPoe.InGameState.InventoryUi.InventoryControl_Head),
                    ("Chest", LokiPoe.InGameState.InventoryUi.InventoryControl_Chest),
                    ("Gloves", LokiPoe.InGameState.InventoryUi.InventoryControl_Gloves),
                    ("Boots", LokiPoe.InGameState.InventoryUi.InventoryControl_Boots),
                    ("Neck", LokiPoe.InGameState.InventoryUi.InventoryControl_Neck),
                    ("Belt", LokiPoe.InGameState.InventoryUi.InventoryControl_Belt),
                    ("LeftRing", LokiPoe.InGameState.InventoryUi.InventoryControl_LeftRing),
                    ("RightRing", LokiPoe.InGameState.InventoryUi.InventoryControl_RightRing)
                };

                var eqItems = new List<InventoryItemRecord>();
                foreach (var (slot, ctrl) in eqSlots)
                {
                    var it = ctrl?.Inventory?.Items?.FirstOrDefault(i => i != null && i.IsValid);
                    if (it == null) continue;
                    var rec = MapItem(it, slotName: slot, includeDetailedStats: true);
                    if (rec != null) eqItems.Add(rec);
                }

                InventoryLedgerService.ReconcileContainer(
                    new InventoryContainerKey
                    {
                        League = league,
                        CharacterName = charName,
                        Kind = InventoryContainerKind.Equipped
                    },
                    eqItems,
                    isAuthoritativeComplete: true,
                    totalCells: eqSlots.Length,
                    characterName: charName,
                    areaName: areaName);
            }
            catch { }

            // 3. Flasks
            try
            {
                var flaskItems = new List<InventoryItemRecord>();
                var fInv = LokiPoe.InstanceInfo.GetPlayerInventoryBySlot(InventorySlot.Flasks);
                if (fInv?.Items != null)
                {
                    foreach (var it in fInv.Items)
                    {
                        var rec = MapItem(it, slotName: $"Flask{it?.LocationTopLeft.X ?? 0}", includeDetailedStats: true);
                        if (rec != null) flaskItems.Add(rec);
                    }
                }
                InventoryLedgerService.ReconcileContainer(
                    new InventoryContainerKey
                    {
                        League = league,
                        CharacterName = charName,
                        Kind = InventoryContainerKind.Flask
                    },
                    flaskItems,
                    isAuthoritativeComplete: true,
                    characterName: charName,
                    areaName: areaName);
            }
            catch { }

            // 4. Charms (up to 6 slots in PoE2 1.0)
            try
            {
                var charmItems = new List<InventoryItemRecord>();
                var beltSlots = AutoIdentifyAndEquipTask.GetAllBeltSlotControls();
                var beltItems = beltSlots != null && beltSlots.Length > 0
                    ? beltSlots.SelectMany(c => c?.Inventory?.Items ?? Enumerable.Empty<Item>()).Where(i => i != null && i.IsValid).ToList()
                    : new List<Item>();
                foreach (var it in beltItems)
                {
                    var rec = MapItem(it, slotName: $"Charm{it.LocationTopLeft.X}", includeDetailedStats: true);
                    if (rec != null) charmItems.Add(rec);
                }
                InventoryLedgerService.ReconcileContainer(
                    new InventoryContainerKey
                    {
                        League = league,
                        CharacterName = charName,
                        Kind = InventoryContainerKind.Charm
                    },
                    charmItems,
                    isAuthoritativeComplete: true,
                    totalCells: Math.Max(beltSlots?.Length ?? 3, charmItems.Count),
                    characterName: charName,
                    areaName: areaName);
            }
            catch { }
        }

        /// <summary>
        /// Optional explicit full scan across top-level stash tabs (only runs when requested via API/MCP).
        /// </summary>
        public static async Task<int> ScanAllTopLevelStashTabsIfRequestedAsync()
        {
            if (!InventoryLedgerService.IsFullScanRequested)
                return 0;
            if (!LokiPoe.IsInGame || LokiPoe.Me == null || !LokiPoe.InGameState.StashUi.IsOpened)
                return 0;

            var topTabs = Poe2AutoCraftingEngine.GetTopLevelStashTabs(LokiPoe.InstanceInfo.StashTabs);
            int scanned = 0;
            foreach (var tab in topTabs)
            {
                if (!LokiPoe.InGameState.StashUi.IsOpened)
                    break;
                if (LokiPoe.InGameState.StashUi.StashTabInfo?.DisplayIndex != tab.DisplayIndex)
                {
                    TownVendorAndStashTask.SwitchStashTabSafe(LokiPoe.InGameState.StashUi.TabControl, tab.DisplayIndex);
                    await Coroutine.Sleep(300);
                }
                ReconcileOpenStashTab(forceSameTab: true);
                scanned++;
            }

            InventoryLedgerService.MarkFullStashScanCompleted();
            InventoryLedgerService.Flush();
            Log.InfoFormat("[InventoryLedger] Completed requested full scan of {0} top-level stash tab(s).", scanned);
            return scanned;
        }
    }
}
