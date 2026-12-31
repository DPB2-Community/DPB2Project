using System;
using System.IO;
using System.Linq;
using DPB2BotSuite.Bot;
using Newtonsoft.Json;
using Xunit;

namespace DPB2BotSuite.Tests
{
    public class BuildProfileCatalogTests
    {
        private static string ResolveBuildProfilesDir()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string candidate = Path.Combine(dir.FullName, "BuildProfiles");
                if (Directory.Exists(candidate))
                    return candidate;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate BuildProfiles directory from " + AppContext.BaseDirectory);
        }

        [Fact]
        public void AllBuildProfiles_DeserializeCleanly_WithRequiredMetadata()
        {
            string profilesDir = ResolveBuildProfilesDir();
            var files = Directory.GetFiles(profilesDir, "*.json").OrderBy(p => p).ToArray();
            Assert.True(files.Length >= 19, $"Expected at least 19 BuildProfiles, found {files.Length}");

            foreach (var file in files)
            {
                string json = File.ReadAllText(file);
                var doc = JsonConvert.DeserializeObject<BuildProfileDocument>(json);
                Assert.NotNull(doc);
                Assert.False(string.IsNullOrWhiteSpace(doc.ProfileName), $"Empty ProfileName in {Path.GetFileName(file)}");
                Assert.False(string.IsNullOrWhiteSpace(doc.Class), $"Empty Class in {Path.GetFileName(file)}");
                Assert.False(string.IsNullOrWhiteSpace(doc.Ascendancy), $"Empty Ascendancy in {Path.GetFileName(file)}");
                Assert.NotEmpty(doc.Stages);
            }
        }

        [Theory]
        [InlineData("Duelist_PerforateBleed_MasterAtArms.json")]
        [InlineData("Duelist_Cyclone_MasterAtArms.json")]
        [InlineData("Shadow_ShrapnelTrap_Infiltrator.json")]
        [InlineData("Shadow_ViperStrike_Infiltrator.json")]
        [InlineData("Monk_HybridBow_Chayula.json")]
        [InlineData("Mercenary_OilGrenade_Gemling.json")]
        [InlineData("Ranger_Poison_Pathfinder.json")]
        [InlineData("Huntress_Gloomswarm_Ritualist.json")]
        [InlineData("Witch_MinionArmy_Infernalist.json")]
        [InlineData("Druid_PlantOracle_Oracle.json")]
        public void NewMetaProfiles_HaveOptionalCampaignGoals_AndMonotonicWeaponCurve(string fileName)
        {
            string path = Path.Combine(ResolveBuildProfilesDir(), fileName);
            Assert.True(File.Exists(path), $"Missing profile: {path}");

            var doc = JsonConvert.DeserializeObject<BuildProfileDocument>(File.ReadAllText(path));
            Assert.NotNull(doc);
            Assert.Equal(3, doc.Stages.Count);
            Assert.False(string.IsNullOrWhiteSpace(doc.TrialBefore));
            Assert.NotEmpty(doc.Rewards);
            Assert.NotNull(doc.WeaponGoal);

            double lvl1 = doc.WeaponGoal.EvaluateTargetDps(1);
            double lvl30 = doc.WeaponGoal.EvaluateTargetDps(30);
            double lvl60 = doc.WeaponGoal.EvaluateTargetDps(60);
            Assert.True(lvl1 > 0 && lvl30 > lvl1 && lvl60 > lvl30,
                $"Expected monotonic WeaponGoal DPS curve in {fileName}: L1={lvl1}, L30={lvl30}, L60={lvl60}");
        }
    }
}
