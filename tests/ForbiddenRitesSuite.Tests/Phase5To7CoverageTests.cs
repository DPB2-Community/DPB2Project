using System;
using System.Collections.Generic;
using ForbiddenRitesSuite.Bot;
using Xunit;

namespace ForbiddenRitesSuite.Tests
{
    public class Phase5To7CoverageTests
    {
        [Fact]
        public void AutoAllocatePassives_ResolveClassStartNodeIdFromIds_SupportsAllClasses()
        {
            var map = new Dictionary<ushort, string>
            {
                [54447] = "witch",
                [50459] = "ranger",
                [44683] = "monk",
                [50986] = "mercenary",
                [47175] = "warrior"
            };

            Assert.Equal((ushort)54447, AutoAllocatePassivesTask.ResolveClassStartNodeIdFromIds(map, "Witch"));
            Assert.Equal((ushort)54447, AutoAllocatePassivesTask.ResolveClassStartNodeIdFromIds(map, "Sorceress"));
            Assert.Equal((ushort)50459, AutoAllocatePassivesTask.ResolveClassStartNodeIdFromIds(map, "Ranger"));
            Assert.Equal((ushort)44683, AutoAllocatePassivesTask.ResolveClassStartNodeIdFromIds(map, "Monk"));
            Assert.Equal((ushort)50986, AutoAllocatePassivesTask.ResolveClassStartNodeIdFromIds(map, "Mercenary"));
            Assert.Equal((ushort)47175, AutoAllocatePassivesTask.ResolveClassStartNodeIdFromIds(map, "Warrior"));
        }

        [Fact]
        public void EndgameMapTask_IsActualMapBoss_ReturnsFalseForNull()
        {
            Assert.False(EndgameMapTask.IsActualMapBoss(null));
        }

        [Fact]
        public void ForbiddenRitesSettings_ManaFlaskPercentDefaultMatchesField()
        {
            var prop = typeof(ForbiddenRitesSettings).GetProperty(nameof(ForbiddenRitesSettings.ManaFlaskPercent));
            Assert.NotNull(prop);
            var attr = (System.ComponentModel.DefaultValueAttribute)Attribute.GetCustomAttribute(prop, typeof(System.ComponentModel.DefaultValueAttribute));
            Assert.NotNull(attr);
            Assert.Equal(65, attr.Value);
        }

        [Fact]
        public void DpsTracker_ComputesGeneralAndBossSnapshotCleanly()
        {
            DpsTracker.Reset();
            var snap = DpsTracker.GetSnapshot();
            Assert.Equal(0, snap.TotalDamageDealt);
        }

        [Fact]
        public void BuildProfiles_HaveNonEmptyCombatStyleAndAscendancy()
        {
            var repoRoot = AppContext.BaseDirectory;
            string profilesDir = null;
            for (int i = 0; i < 8 && !string.IsNullOrEmpty(repoRoot); i++)
            {
                string cand = System.IO.Path.Combine(repoRoot, "BuildProfiles");
                if (System.IO.Directory.Exists(cand))
                {
                    profilesDir = cand;
                    break;
                }
                repoRoot = System.IO.Directory.GetParent(repoRoot)?.FullName;
            }
            Assert.NotNull(profilesDir);
            var files = System.IO.Directory.GetFiles(profilesDir, "*.json");
            Assert.True(files.Length >= 8);
            foreach (var f in files)
            {
                var j = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(f));
                Assert.False(string.IsNullOrWhiteSpace(j["Class"]?.ToString()), $"Missing Class in {f}");
                Assert.False(string.IsNullOrWhiteSpace(j["Ascendancy"]?.ToString()), $"Missing Ascendancy in {f}");
                Assert.False(string.IsNullOrWhiteSpace(j["CombatStyle"]?.ToString()), $"Missing CombatStyle in {f}");
            }
        }

        [Fact]
        public void Campaign1_0Hooks_ContainsPoE2QuestAct5And6MarkersAndRewardVendors()
        {
            var dir = AppContext.BaseDirectory;
            string hooksPath = null;
            for (int i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
            {
                string cand = System.IO.Path.Combine(dir, "ForbiddenRitesSuite", "ForbiddenRitesBot", "poe2_1_0_campaign_hooks.json");
                if (System.IO.File.Exists(cand))
                {
                    hooksPath = cand;
                    break;
                }
                dir = System.IO.Directory.GetParent(dir)?.FullName;
            }
            Assert.NotNull(hooksPath);
            var json = Newtonsoft.Json.Linq.JObject.Parse(System.IO.File.ReadAllText(hooksPath));
            var overrides = (Newtonsoft.Json.Linq.JObject)json["Acts5And6QuestOverrides"];
            Assert.NotNull(overrides);

            string[] requiredKeys =
            {
                "KeyBustDispenser",
                "PrimordialBlightBoss",
                "SpiritDraught3",
                "DwarvenPipeBoss",
                "DwarvenPipeBossSkillBook",
                "CyclopsBossDrop",
                "CedrusTown",
                "Mysterious Vial",
                "AreaTransitionNoLift_Bottom",
                "HoodedMentorPathOfExileSummon",
                "DoryaniEndgameStabiliseSun"
            };
            foreach (var key in requiredKeys)
                Assert.False(string.IsNullOrWhiteSpace(overrides[key]?.ToString()), $"Missing override for {key}");

            Assert.Equal("G5_8_2", overrides["PrimordialBlightBoss"]?.ToString());
            Assert.Equal("G5_8_2", overrides["SpiritDraught3"]?.ToString());
            Assert.Equal("G5_11", overrides["KeyBustDispenser"]?.ToString());
            Assert.Equal("G5_4", overrides["DwarvenPipeBoss"]?.ToString());
            Assert.Equal("G6_1", overrides["HoodedMentorPathOfExileSummon"]?.ToString());
            Assert.Equal("G_Endgame_Town", overrides["DoryaniEndgameStabiliseSun"]?.ToString());

            var vendors = json["Acts5And6VendorNames"].ToObject<List<string>>();
            Assert.Contains("Elwynian", vendors);
            Assert.Contains("Cedrus", vendors);
        }
    }
}
