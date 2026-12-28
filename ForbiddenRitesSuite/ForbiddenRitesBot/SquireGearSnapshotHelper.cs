using System;
using System.Collections.Generic;
using System.Linq;
using DreamPoeBot.Loki.Game;
using DreamPoeBot.Loki.Game.GameData;

namespace ForbiddenRitesSuite.Bot
{
    /// <summary>
    /// Immutable value snapshot of a single Summon Squire equipment slot.
    /// Contains only scalar metadata so no live UI/inventory pointers survive between calls.
    /// </summary>
    public sealed class SquireSlotSnapshot
    {
        public string SlotName { get; }
        public bool IsAvailable { get; }
        public bool HasBackingInventory { get; }
        public int? ItemLocalId { get; }
        public string ItemName { get; }
        public string ItemFullName { get; }
        public Rarity? ItemRarity { get; }
        public bool IsEquipped => ItemLocalId.HasValue;

        public SquireSlotSnapshot(
            string slotName,
            bool isAvailable,
            bool hasBackingInventory,
            int? itemLocalId = null,
            string itemName = null,
            string itemFullName = null,
            Rarity? itemRarity = null)
        {
            SlotName = slotName ?? string.Empty;
            IsAvailable = isAvailable;
            HasBackingInventory = hasBackingInventory;
            ItemLocalId = itemLocalId;
            ItemName = itemName ?? string.Empty;
            ItemFullName = itemFullName ?? string.Empty;
            ItemRarity = itemRarity;
        }
    }

    /// <summary>
    /// Immutable read-only snapshot of all six Summon Squire equipment slots.
    /// </summary>
    public sealed class SquireGearSnapshot
    {
        public const int ExpectedSlotCount = 6;

        public bool IsOpened { get; }
        public IReadOnlyList<SquireSlotSnapshot> Slots { get; }
        public int AvailableSlotCount => Slots.Count(s => s != null && s.IsAvailable);
        public int EquippedCount => Slots.Count(s => s != null && s.IsEquipped);
        public bool IsComplete => IsOpened && AvailableSlotCount == ExpectedSlotCount;

        public SquireGearSnapshot(bool isOpened, IReadOnlyList<SquireSlotSnapshot> slots)
        {
            IsOpened = isOpened;
            Slots = slots ?? Array.Empty<SquireSlotSnapshot>();
        }

        public string FormatSummary()
        {
            if (!IsOpened)
                return "SquirePanel=Closed";

            var parts = Slots
                .Where(s => s != null)
                .Select(s =>
                {
                    if (!s.IsAvailable)
                        return $"{s.SlotName}=Unavailable";
                    if (!s.IsEquipped)
                        return $"{s.SlotName}=Empty";
                    string label = !string.IsNullOrWhiteSpace(s.ItemFullName) ? s.ItemFullName : s.ItemName;
                    return $"{s.SlotName}={label}";
                });

            return $"SquirePanel=Open (Available={AvailableSlotCount}/{ExpectedSlotCount}, Equipped={EquippedCount}): {string.Join(", ", parts)}";
        }
    }

    /// <summary>
    /// Read-only helper for inspecting the DPB2 0.4.6.24+ <see cref="LokiPoe.InGameState.SummonSquireUi"/> panel.
    /// Never equips, picks up, closes, or caches live UI/inventory handles.
    /// </summary>
    public static class SquireGearSnapshotHelper
    {
        /// <summary>
        /// Pure builder for unit testing snapshot aggregation and formatting without live game state.
        /// </summary>
        public static SquireGearSnapshot BuildSnapshot(bool isOpened, IReadOnlyList<SquireSlotSnapshot> slots)
        {
            return new SquireGearSnapshot(isOpened, slots);
        }

        /// <summary>
        /// Captures a read-only snapshot of all 6 Squire equipment slots when the panel is open.
        /// Returns an empty closed snapshot if not in game or if the Squire panel is unavailable/closed.
        /// </summary>
        public static SquireGearSnapshot Capture()
        {
            if (!LokiPoe.IsInGame || LokiPoe.Me == null)
                return new SquireGearSnapshot(false, Array.Empty<SquireSlotSnapshot>());

            if (!LokiPoe.InGameState.SummonSquireUi.IsOpened)
                return new SquireGearSnapshot(false, Array.Empty<SquireSlotSnapshot>());

            var inventories = LokiPoe.InGameState.SummonSquireUi.Inventories;
            if (inventories == null || inventories.Count == 0)
                return new SquireGearSnapshot(false, Array.Empty<SquireSlotSnapshot>());

            var snapshots = new List<SquireSlotSnapshot>(inventories.Count);
            foreach (var handle in inventories)
            {
                if (handle == null)
                    continue;

                string slotName = handle.Slot.ToString();
                bool isAvailable = handle.IsAvailable;
                bool hasBackingInventory = isAvailable && handle.Inventory != null;

                int? localId = null;
                string itemName = null;
                string itemFullName = null;
                Rarity? rarity = null;

                if (isAvailable)
                {
                    var item = handle.Item;
                    if (item != null && item.IsValid)
                    {
                        localId = item.LocalId;
                        itemName = item.Name;
                        itemFullName = item.FullName;
                        rarity = item.Rarity;
                    }
                }

                snapshots.Add(new SquireSlotSnapshot(
                    slotName,
                    isAvailable,
                    hasBackingInventory,
                    localId,
                    itemName,
                    itemFullName,
                    rarity));
            }

            return BuildSnapshot(true, snapshots);
        }
    }
}
