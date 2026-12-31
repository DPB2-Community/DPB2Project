using System;
using System.Collections.Generic;
using System.IO;
using DPB2BotSuite.Bot;
using Xunit;

namespace DPB2BotSuite.Tests
{
    public class InventoryLedgerTests : IDisposable
    {
        private readonly string _tempDir;

        public InventoryLedgerTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "fr_inv_ledger_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            InventoryLedgerService.ResetForTests(_tempDir);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_tempDir))
                    Directory.Delete(_tempDir, recursive: true);
            }
            catch { }
        }

        [Fact]
        public void ReconcileContainer_FirstScan_DoesNotEmitManualEvents()
        {
            var key = new InventoryContainerKey
            {
                League = "TestLeague",
                Kind = InventoryContainerKind.StashTab,
                TabDisplayIndex = 0,
                TabName = "Currency",
                TabType = "Currency"
            };

            var diff = InventoryLedgerService.ReconcileContainer(key, new[]
            {
                new InventoryItemRecord { Name = "Exalted Orb", ItemClass = "StackableCurrency", Rarity = "Currency", StackCount = 120 },
                new InventoryItemRecord { Name = "Divine Orb", ItemClass = "StackableCurrency", Rarity = "Currency", StackCount = 3 }
            });

            Assert.True(diff.WasFirstScan);
            Assert.Equal(2, diff.Added.Count);
            Assert.Equal(0, diff.EmittedManualEvents);
            Assert.Equal(120, InventoryLedgerService.GetStashStock("TestLeague", "Exalted Orb"));
            Assert.Equal(3, InventoryLedgerService.GetStashStock("TestLeague", "Divine Orb"));
        }

        [Fact]
        public void ReconcileContainer_UnexpectedDelta_EmitsManualReconcileEvent()
        {
            var key = new InventoryContainerKey
            {
                League = "TestLeague",
                Kind = InventoryContainerKind.StashTab,
                TabDisplayIndex = 0,
                TabName = "Currency",
                TabType = "Currency"
            };

            InventoryLedgerService.ReconcileContainer(key, new[]
            {
                new InventoryItemRecord { Name = "Exalted Orb", ItemClass = "StackableCurrency", Rarity = "Currency", StackCount = 50 }
            });

            var diff = InventoryLedgerService.ReconcileContainer(key, new[]
            {
                new InventoryItemRecord { Name = "Exalted Orb", ItemClass = "StackableCurrency", Rarity = "Currency", StackCount = 42 }
            });

            Assert.False(diff.WasFirstScan);
            Assert.Equal(1, diff.EmittedManualEvents);
            Assert.Equal(0, diff.SuppressedBotMatchedChanges);
            Assert.Equal(42, InventoryLedgerService.GetStashStock("TestLeague", "Exalted Orb"));

            InventoryLedgerService.Flush();
            var events = InventoryLedgerService.QueryEvents(InventoryLedgerEventKind.ManualReconcileDelta, "Exalted Orb");
            Assert.Single(events);
            Assert.Equal(-8, events[0].QuantityDelta);
        }

        [Fact]
        public void ReconcileContainer_BotMatchedEvent_SuppressesDuplicateManualEvent()
        {
            var key = new InventoryContainerKey
            {
                League = "TestLeague",
                Kind = InventoryContainerKind.StashTab,
                TabDisplayIndex = 1,
                TabName = "Maps",
                TabType = "Map",
                SubCategory = "T15"
            };

            InventoryLedgerService.ReconcileContainer(key, new[]
            {
                new InventoryItemRecord { Name = "Waystone (Tier 15)", ItemClass = "Map", Rarity = "Rare", WaystoneTier = 15, StackCount = 2 }
            });

            InventoryLedgerService.RecordEvent(new InventoryLedgerEvent
            {
                League = "TestLeague",
                Kind = InventoryLedgerEventKind.StashWithdraw,
                ItemName = "Waystone (Tier 15)",
                QuantityDelta = -1
            }, sourceStorageId: key.BuildStorageId());

            var diff = InventoryLedgerService.ReconcileContainer(key, new[]
            {
                new InventoryItemRecord { Name = "Waystone (Tier 15)", ItemClass = "Map", Rarity = "Rare", WaystoneTier = 15, StackCount = 1 }
            });

            Assert.Equal(0, diff.EmittedManualEvents);
            Assert.Equal(1, InventoryLedgerService.GetStashStock("TestLeague", "Waystone (Tier 15)"));
        }

        [Fact]
        public void FlushAndReload_PersistsStateAndIsolatesLeagues()
        {
            var leagueAKey = new InventoryContainerKey
            {
                League = "LeagueA",
                Kind = InventoryContainerKind.StashTab,
                TabDisplayIndex = 2,
                TabName = "DUMP",
                TabType = "Quad"
            };
            var leagueBKey = new InventoryContainerKey
            {
                League = "LeagueB",
                Kind = InventoryContainerKind.StashTab,
                TabDisplayIndex = 2,
                TabName = "DUMP",
                TabType = "Quad"
            };

            InventoryLedgerService.ReconcileContainer(leagueAKey, new[]
            {
                new InventoryItemRecord { Name = "Breach Precursor Tablet", ItemClass = "Tablet", TabletType = "Breach", StackCount = 1 },
                new InventoryItemRecord { Name = "Waystone (Tier 14)", ItemClass = "Map", WaystoneTier = 14, StackCount = 1 }
            });
            InventoryLedgerService.ReconcileContainer(leagueBKey, new[]
            {
                new InventoryItemRecord { Name = "Waystone (Tier 5)", ItemClass = "Map", WaystoneTier = 5, StackCount = 1 }
            });

            InventoryLedgerService.Flush();
            Assert.True(File.Exists(Path.Combine(_tempDir, InventoryLedgerService.StateFileName)));

            // Force reload from disk
            InventoryLedgerService.Initialize(_tempDir);

            Assert.Equal(14, InventoryLedgerService.GetHighestAvailableWaystoneTier("LeagueA"));
            Assert.Equal(5, InventoryLedgerService.GetHighestAvailableWaystoneTier("LeagueB"));
            Assert.Equal(1, InventoryLedgerService.GetTabletCountsByType("LeagueA")["Breach"]);
            Assert.Empty(InventoryLedgerService.GetTabletCountsByType("LeagueB"));
        }

        [Fact]
        public void FindStashTabIndicesMatching_SkipsFreshNonMatchingAndIncludesStale()
        {
            var matchKey = new InventoryContainerKey
            {
                League = "TestLeague",
                Kind = InventoryContainerKind.StashTab,
                TabDisplayIndex = 1,
                TabName = "Tab1",
                TabType = "Normal"
            };
            var emptyKey = new InventoryContainerKey
            {
                League = "TestLeague",
                Kind = InventoryContainerKind.StashTab,
                TabDisplayIndex = 2,
                TabName = "Tab2",
                TabType = "Normal"
            };
            var staleKey = new InventoryContainerKey
            {
                League = "TestLeague",
                Kind = InventoryContainerKind.StashTab,
                TabDisplayIndex = 3,
                TabName = "Tab3",
                TabType = "Normal"
            };

            InventoryLedgerService.ReconcileContainer(matchKey, new[]
            {
                new InventoryItemRecord { Name = "Scroll of Wisdom", ItemClass = "StackableCurrency", StackCount = 20 }
            });
            InventoryLedgerService.ReconcileContainer(emptyKey, new[]
            {
                new InventoryItemRecord { Name = "Iron Ring", ItemClass = "Ring", StackCount = 1 }
            });
            InventoryLedgerService.ReconcileContainer(staleKey, new[]
            {
                new InventoryItemRecord { Name = "Iron Ring", ItemClass = "Ring", StackCount = 1 }
            });
            InventoryLedgerService.MarkContainerStale(staleKey);

            var indices = InventoryLedgerService.FindStashTabIndicesMatching(
                "TestLeague",
                it => string.Equals(it.Name, "Scroll of Wisdom", StringComparison.OrdinalIgnoreCase));

            Assert.Contains(1, indices);
            Assert.DoesNotContain(2, indices);
            Assert.Contains(3, indices); // stale tab must be included so it gets re-checked
        }

        [Fact]
        public void ComputeNetWorthSummary_AggregatesCategoriesAndSessionDeltas()
        {
            var currKey = new InventoryContainerKey
            {
                League = "TestLeague",
                Kind = InventoryContainerKind.StashTab,
                TabDisplayIndex = 0,
                TabName = "Currency",
                TabType = "Currency"
            };
            var eqKey = new InventoryContainerKey
            {
                League = "TestLeague",
                CharacterName = "HeroOne",
                Kind = InventoryContainerKind.Equipped
            };

            InventoryLedgerService.SetCharacterGold("TestLeague", "HeroOne", 125_000);
            InventoryLedgerService.ReconcileContainer(currKey, new[]
            {
                new InventoryItemRecord { Name = "Exalted Orb", ItemClass = "StackableCurrency", Rarity = "Currency", StackCount = 40, EstimatedEx = 1.0 },
                new InventoryItemRecord { Name = "Divine Orb", ItemClass = "StackableCurrency", Rarity = "Currency", StackCount = 2, EstimatedEx = 100.0 }
            });
            InventoryLedgerService.ReconcileContainer(eqKey, new[]
            {
                new InventoryItemRecord { Name = "Headhunter", ItemClass = "Belt", Rarity = "Unique", StackCount = 1, EstimatedEx = 500.0 }
            });

            DateTime sessionStart = DateTime.UtcNow.AddMinutes(-5);
            InventoryLedgerService.RecordEvent(new InventoryLedgerEvent
            {
                League = "TestLeague",
                CharacterName = "HeroOne",
                Kind = InventoryLedgerEventKind.LootPickup,
                ItemName = "Exalted Orb",
                QuantityDelta = 5,
                EstimatedValueEx = 5.0
            });
            InventoryLedgerService.RecordEvent(new InventoryLedgerEvent
            {
                League = "TestLeague",
                CharacterName = "HeroOne",
                Kind = InventoryLedgerEventKind.CraftConsume,
                ItemName = "Exalted Orb",
                QuantityDelta = -2,
                EstimatedValueEx = 2.0
            });

            var summary = InventoryLedgerService.ComputeNetWorthSummary("TestLeague", "HeroOne", null, sessionStart);
            Assert.Equal(125_000, summary.Gold);
            Assert.Equal(240.0, summary.LiquidCurrencyEx);
            Assert.Equal(500.0, summary.EquippedGearEx);
            Assert.Equal(740.0, summary.TotalEx);
            Assert.Equal(5.0, summary.SessionLootedEx);
            Assert.Equal(2.0, summary.SessionCraftSpentEx);
        }
    }
}
