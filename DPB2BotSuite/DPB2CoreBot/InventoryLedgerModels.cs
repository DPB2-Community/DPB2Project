using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace DPB2BotSuite.Bot
{
    public enum InventoryContainerKind
    {
        Unknown = 0,
        StashTab = 1,
        Backpack = 2,
        Equipped = 3,
        Flask = 4,
        Charm = 5,
        AngeTab = 6
    }

    public enum InventoryLedgerEventKind
    {
        Unknown = 0,
        LootPickup = 1,
        StashDeposit = 2,
        StashWithdraw = 3,
        StashMove = 4,
        CraftConsume = 5,
        CraftProduce = 6,
        VendorBuy = 7,
        VendorSell = 8,
        Disenchant = 9,
        Salvage = 10,
        TradeBuy = 11,
        TradeSell = 12,
        AngeList = 13,
        AngeCollectEarnings = 14,
        Equip = 15,
        Unequip = 16,
        MapConsume = 17,
        TabletConsume = 18,
        GemEngrave = 19,
        RuneExtract = 20,
        ManualReconcileAdded = 21,
        ManualReconcileRemoved = 22,
        ManualReconcileDelta = 23
    }

    /// <summary>
    /// Unique address of a stash tab, sub-page, backpack, equipped slot group, or Ange merchant tab.
    /// </summary>
    public sealed class InventoryContainerKey
    {
        public string League { get; set; } = "Standard";
        public string CharacterName { get; set; } = string.Empty;
        [JsonConverter(typeof(StringEnumConverter))]
        public InventoryContainerKind Kind { get; set; } = InventoryContainerKind.StashTab;
        public int TabDisplayIndex { get; set; } = -1;
        public string TabName { get; set; } = string.Empty;
        public string TabType { get; set; } = string.Empty;
        public string SubCategory { get; set; } = string.Empty;
        public int PageIndex { get; set; }

        public bool IsCharacterScoped =>
            Kind == InventoryContainerKind.Backpack ||
            Kind == InventoryContainerKind.Equipped ||
            Kind == InventoryContainerKind.Flask ||
            Kind == InventoryContainerKind.Charm;

        public string BuildStorageId()
        {
            string league = NormalizeKeyPart(League, "Standard");
            string kind = Kind.ToString();
            if (IsCharacterScoped)
            {
                string ch = NormalizeKeyPart(CharacterName, "_unknown_");
                return $"{league}|{kind}|{ch}";
            }

            string tabName = NormalizeKeyPart(TabName, string.Empty);
            string tabType = NormalizeKeyPart(TabType, string.Empty);
            string subCat = NormalizeKeyPart(SubCategory, string.Empty);
            return $"{league}|{kind}|{TabDisplayIndex}|{tabType}|{tabName}|{subCat}|p{PageIndex}";
        }

        public string BuildDisplayLabel()
        {
            if (IsCharacterScoped)
                return string.IsNullOrWhiteSpace(CharacterName) ? Kind.ToString() : $"{Kind}({CharacterName})";

            string label = string.IsNullOrWhiteSpace(TabName) ? $"Tab#{TabDisplayIndex}" : TabName;
            if (!string.IsNullOrWhiteSpace(SubCategory))
                label += $"/{SubCategory}";
            if (PageIndex > 0)
                label += $"[p{PageIndex + 1}]";
            return label;
        }

        private static string NormalizeKeyPart(string value, string fallback) =>
            string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }

    /// <summary>
    /// Canonical item or stack snapshot stored in StashAndInventoryState.json.
    /// Zero-hover memory fields only; Stats/Affixes populated for non-stackable items.
    /// </summary>
    public sealed class InventoryItemRecord
    {
        public string Fingerprint { get; set; } = string.Empty;
        public int LocalId { get; set; }
        public string SlotName { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string BaseType { get; set; } = string.Empty;
        public string ItemClass { get; set; } = string.Empty;
        public string Rarity { get; set; } = string.Empty;
        public int StackCount { get; set; } = 1;
        public int ItemLevel { get; set; }
        public int RequiredLevel { get; set; }
        public int Quality { get; set; }
        public int Sockets { get; set; }
        public bool IsIdentified { get; set; } = true;
        public bool IsCorrupted { get; set; }
        public string RenderArt { get; set; } = string.Empty;
        public string DisplayNote { get; set; } = string.Empty;
        public int WaystoneTier { get; set; }
        public string TabletType { get; set; } = string.Empty;
        public int RemainingUses { get; set; }
        public double EstimatedEx { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; } = 1;
        public int Height { get; set; } = 1;
        public Dictionary<string, double> StatSummary { get; set; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        public List<string> Affixes { get; set; } = new List<string>();

        [JsonIgnore]
        public string DisplayName => !string.IsNullOrWhiteSpace(FullName) ? FullName : Name;

        [JsonIgnore]
        public bool IsStackable =>
            string.Equals(Rarity, "Currency", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ItemClass, "Currency", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ItemClass, "StackableCurrency", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ItemClass, "Omen", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ItemClass, "SoulCore", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ItemClass, "Rune", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ItemClass, "Essence", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ItemClass, "Catalyst", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ItemClass, "Emotion", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ItemClass, "Fragment", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(ItemClass, "MapFragment", StringComparison.OrdinalIgnoreCase) ||
            StackCount > 1;
    }

    /// <summary>
    /// Cached snapshot of a single container (stash tab/page, backpack, equipped gear, flasks, charms, or Ange tab).
    /// </summary>
    public sealed class InventoryContainerSnapshot
    {
        public string StorageId { get; set; } = string.Empty;
        public InventoryContainerKey Key { get; set; } = new InventoryContainerKey();
        public DateTime LastScannedUtc { get; set; } = DateTime.MinValue;
        public DateTime LastMutatedUtc { get; set; } = DateTime.MinValue;
        public bool IsComplete { get; set; }
        public bool IsStale { get; set; }
        public int TotalCells { get; set; }
        public int UsedCells { get; set; }
        public List<InventoryItemRecord> Items { get; set; } = new List<InventoryItemRecord>();
        public Dictionary<string, int> TotalsByName { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public void RebuildTotals()
        {
            TotalsByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (Items == null) return;
            foreach (var it in Items)
            {
                if (it == null || string.IsNullOrWhiteSpace(it.Name)) continue;
                int qty = Math.Max(1, it.StackCount);
                TotalsByName.TryGetValue(it.Name, out int cur);
                TotalsByName[it.Name] = cur + qty;
            }
        }
    }

    /// <summary>
    /// Immutable chronological event appended to InventoryLedger.jsonl.
    /// </summary>
    public sealed class InventoryLedgerEvent
    {
        public string EventId { get; set; } = Guid.NewGuid().ToString("N");
        public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
        public string League { get; set; } = "Standard";
        public string CharacterName { get; set; } = string.Empty;
        public string AreaName { get; set; } = string.Empty;
        [JsonConverter(typeof(StringEnumConverter))]
        public InventoryLedgerEventKind Kind { get; set; } = InventoryLedgerEventKind.Unknown;
        public string SourceContainer { get; set; } = string.Empty;
        public string TargetContainer { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string ItemClass { get; set; } = string.Empty;
        public string Rarity { get; set; } = string.Empty;
        public string Fingerprint { get; set; } = string.Empty;
        public int QuantityDelta { get; set; }
        public double EstimatedValueEx { get; set; }
        public int GoldDelta { get; set; }
        public string CorrelationId { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
    }

    /// <summary>
    /// Diff summary emitted by opportunistic container reconciliation.
    /// </summary>
    public sealed class ContainerReconcileDiff
    {
        public bool WasFirstScan { get; set; }
        public List<InventoryItemRecord> Added { get; set; } = new List<InventoryItemRecord>();
        public List<InventoryItemRecord> Removed { get; set; } = new List<InventoryItemRecord>();
        public List<(string Name, int OldQty, int NewQty)> QuantityDeltas { get; set; } = new List<(string, int, int)>();
        public int SuppressedBotMatchedChanges { get; set; }
        public int EmittedManualEvents { get; set; }
    }

    /// <summary>
    /// Lookup hit pairing a container key with the matching item record.
    /// </summary>
    public sealed class InventoryItemLocation
    {
        public InventoryContainerKey Container { get; set; } = new InventoryContainerKey();
        public InventoryItemRecord Item { get; set; } = new InventoryItemRecord();
        public DateTime LastScannedUtc { get; set; }
        public bool IsStale { get; set; }
    }

    public sealed class NetWorthSummary
    {
        public string League { get; set; } = string.Empty;
        public string CharacterName { get; set; } = string.Empty;
        public DateTime ComputedAtUtc { get; set; } = DateTime.UtcNow;
        public long Gold { get; set; }
        public double LiquidCurrencyEx { get; set; }
        public double MaterialsEx { get; set; }
        public double WaystonesAndTabletsEx { get; set; }
        public double EquippedGearEx { get; set; }
        public double AngeListedEx { get; set; }
        public double OtherStashEx { get; set; }
        public double TotalEx =>
            Math.Round(LiquidCurrencyEx + MaterialsEx + WaystonesAndTabletsEx + EquippedGearEx + AngeListedEx + OtherStashEx, 2);
        public int TrackedStashTabs { get; set; }
        public int StaleStashTabs { get; set; }
        public int TotalItemEntries { get; set; }
        public double SessionLootedEx { get; set; }
        public double SessionCraftSpentEx { get; set; }
        public double SessionCraftProducedEx { get; set; }
        public double SessionTradeNetEx { get; set; }
    }

    /// <summary>
    /// Top-level JSON document persisted to StashAndInventoryState.json.
    /// </summary>
    public sealed class StashAndInventoryStateDocument
    {
        public int SchemaVersion { get; set; } = 1;
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
        public Dictionary<string, long> GoldByCharacter { get; set; } = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, InventoryContainerSnapshot> Containers { get; set; } =
            new Dictionary<string, InventoryContainerSnapshot>(StringComparer.OrdinalIgnoreCase);
    }
}
