using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace PartyManager.Tests
{
    public class PartyManagerRoutingTests
    {
        [Fact]
        public void PartyManager_RoutesHerdingCleanupThroughSettlementCleanupProvider()
        {
            string providerSource = ReadSource("PartyManager", "PartyManagerProvider.cs");
            string subModuleSource = ReadSource("PartyManager", "SubModule.cs");

            Assert.Contains("ISettlementCleanupProvider", providerSource);
            Assert.Contains("TradeHelper.AnalyzeHerdingCleanup", providerSource);
            Assert.Contains("AutomationRegistry.RegisterSettlementCleanupProvider(_provider)", subModuleSource);
            Assert.Contains("AutomationRegistry.UnregisterSettlementCleanupProvider(_provider)", subModuleSource);
            Assert.DoesNotContain("IFreeTradeAnalyzer", providerSource);
            Assert.DoesNotContain("RegisterFreeTradeAnalyzer(_provider)", subModuleSource);
            Assert.DoesNotContain("RegisterSettlementLogisticsProvider", subModuleSource);
            Assert.DoesNotContain("ISettlementLogisticsProvider", providerSource);
        }

        [Fact]
        public void Settings_UseMountsAndHerdingSectionName()
        {
            string settingsSource = ReadSource("PartyManager", "Settings.cs");

            Assert.Contains("Mounts & Herding", settingsSource);
            Assert.DoesNotContain("Mounts & Logistics", settingsSource);
        }

        [Fact]
        public void Settings_DeclareMcmGroupsAndSettingOrdersDeterministically()
        {
            string settingsSource = ReadSource("PartyManager", "Settings.cs");
            var groupOrders = new Dictionary<string, int>();
            var groupFirstDeclarations = new Dictionary<string, int>();
            var settingOrders = new Dictionary<string, HashSet<int>>();
            int declarationIndex = 0;

            foreach (Match match in Regex.Matches(settingsSource,
                "\\[SettingProperty(?:Bool|Integer|Dropdown)\\([\\s\\S]*?\\bOrder = (\\d+)\\)\\]\\s*\\[SettingPropertyGroup\\(\\\"([^\\\"]+)\\\", GroupOrder = (\\d+)\\)\\]"))
            {
                declarationIndex++;
                int settingOrder = int.Parse(match.Groups[1].Value);
                string groupPath = match.Groups[2].Value;
                int groupOrder = int.Parse(match.Groups[3].Value);

                if (groupOrders.TryGetValue(groupPath, out int existingGroupOrder))
                {
                    Assert.Equal(existingGroupOrder, groupOrder);
                }
                else
                {
                    groupOrders.Add(groupPath, groupOrder);
                    groupFirstDeclarations.Add(groupPath, declarationIndex);
                    settingOrders.Add(groupPath, new HashSet<int>());
                }

                Assert.True(settingOrders[groupPath].Add(settingOrder),
                    $"Duplicate setting order {settingOrder} in MCM group '{groupPath}'.");
            }

            Assert.NotEmpty(groupOrders);
            Assert.Equal(groupOrders.Count, groupOrders.Values.Distinct().Count());

            foreach (var groupPath in groupFirstDeclarations.Keys)
            {
                int separatorIndex = groupPath.LastIndexOf('/');
                if (separatorIndex < 0)
                {
                    continue;
                }

                string parentPath = groupPath.Substring(0, separatorIndex);
                Assert.True(groupFirstDeclarations.TryGetValue(parentPath, out int parentDeclaration),
                    $"MCM child group '{groupPath}' is missing parent declaration '{parentPath}'.");
                Assert.True(parentDeclaration < groupFirstDeclarations[groupPath],
                    $"MCM parent group '{parentPath}' must be declared before child group '{groupPath}'.");
            }
        }

        [Fact]
        public void Settings_UseIntentionalSafetyDefaults()
        {
            string settingsSource = ReadSource("PartyManager", "Settings.cs");

            Assert.Contains("public bool AutoBuyFood { get; set; } = true;", settingsSource);
            Assert.Contains("public bool AutoBuyMounts { get; set; } = true;", settingsSource);
            Assert.Contains("public bool AutoBuyBoats { get; set; } = true;", settingsSource);
            Assert.Contains("public int HerdingWarningThresholdPercent { get; set; } = 10;", settingsSource);
            Assert.Contains("public int CargoWarningThresholdPercent { get; set; } = 10;", settingsSource);
            Assert.Contains("public bool AutoDonatePrisoners { get; set; } = false;", settingsSource);
            Assert.Contains("public bool AutoDiscardPrisonersPostBattle { get; set; } = false;", settingsSource);
        }

        [Fact]
        public void Settings_KeepPrisonerActionTogglesVisibleAboveDetailSections()
        {
            string settingsSource = ReadSource("PartyManager", "Settings.cs");

            Assert.Matches("\\[SettingPropertyGroup\\(\\\"Prisoners/Actions\\\", GroupOrder = 13\\)\\]\\r?\\n        public bool AutoDonatePrisoners", settingsSource);
            Assert.Matches("\\[SettingPropertyGroup\\(\\\"Prisoners/Actions\\\", GroupOrder = 13\\)\\]\\r?\\n        public bool AutoDiscardPrisonersPostBattle", settingsSource);
            Assert.Contains("[SettingPropertyGroup(\"Prisoners/Actions/Donation Settings\", GroupOrder = 14)]", settingsSource);
            Assert.Contains("[SettingPropertyGroup(\"Prisoners/Actions/Post-Battle Discard Settings\", GroupOrder = 15)]", settingsSource);
        }

        [Fact]
        public void Settings_KeepRecruitmentPoliciesVisibleOnRecruitmentPage()
        {
            string settingsSource = ReadSource("PartyManager", "Settings.cs");

            Assert.DoesNotContain("Recruitment/Policies", settingsSource);
            Assert.Matches("Regular Recruitment Policy[\\s\\S]*?\\[SettingPropertyGroup\\(\\\"Recruitment\\\", GroupOrder = 1\\)\\]", settingsSource);
            Assert.Matches("Noble Recruitment Policy[\\s\\S]*?\\[SettingPropertyGroup\\(\\\"Recruitment\\\", GroupOrder = 1\\)\\]", settingsSource);
            Assert.Matches("Mercenary Recruitment Policy[\\s\\S]*?\\[SettingPropertyGroup\\(\\\"Recruitment\\\", GroupOrder = 1\\)\\]", settingsSource);
        }

        private static string ReadSource(params string[] parts)
        {
            string root = FindRepoRoot();
            return File.ReadAllText(Path.Combine(root, Path.Combine(parts)));
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "SettlementAutomationCore")) &&
                    Directory.Exists(Path.Combine(dir.FullName, "PartyManager")))
                {
                    return dir.FullName;
                }

                dir = dir.Parent;
            }

            throw new DirectoryNotFoundException("Could not find Bannerlord-Mods repository root.");
        }
    }
}
