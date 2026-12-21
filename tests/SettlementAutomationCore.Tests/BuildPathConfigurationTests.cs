using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace SettlementAutomationCore.Tests
{
    public class BuildPathConfigurationTests
    {
        public static IEnumerable<object[]> SharedPropsFiles()
        {
            yield return new object[] { "Directory.Build.props" };
            yield return new object[] { Path.Combine("tests", "Directory.Build.props") };
        }

        [Theory]
        [MemberData(nameof(SharedPropsFiles))]
        public void SharedBuildProps_ExposeConditionalBannerlordPathOverrides(string relativePath)
        {
            var document = XDocument.Load(Path.Combine(FindRepoRoot(), relativePath));
            if (relativePath.StartsWith("tests", StringComparison.Ordinal))
            {
                var import = Assert.Single(document.Root!.Elements("Import"));
                Assert.Null(import.Attribute("Condition"));
                Assert.Equal(@"..\Directory.Build.props", (string?)import.Attribute("Project"));
                Assert.Empty(document.Descendants("BannerlordGameRoot"));
                document = XDocument.Load(Path.Combine(FindRepoRoot(), "Directory.Build.props"));
            }
            var properties = document.Descendants()
                .Where(element => element.Parent?.Name.LocalName == "PropertyGroup")
                .ToDictionary(element => element.Name.LocalName, element => element, StringComparer.Ordinal);

            AssertConditionalProperty(properties, "BannerlordGameRoot");
            AssertConditionalProperty(properties, "BannerlordGameBin", "$(BannerlordGameRoot)\\bin\\Win64_Shipping_Client");
            AssertConditionalProperty(properties, "BannerlordModulesRoot", "$(BannerlordGameRoot)\\Modules");
            AssertConditionalProperty(properties, "BannerlordWorkshopRoot");
            AssertConditionalProperty(properties, "UIExtenderExPath");
            AssertConditionalProperty(properties, "MCMv5Path");
        }

        [Theory]
        [InlineData("SettlementAutomationCore")]
        [InlineData("TradeOptimizer")]
        [InlineData("PartyManager")]
        [InlineData("EquipmentManager")]
        [InlineData("FiefManager")]
        [InlineData("SmithingOptimizer")]
        public void ModulePostBuildDeploysThroughSharedModulesRoot(string moduleName)
        {
            string projectPath = Path.Combine(FindRepoRoot(), moduleName, $"{moduleName}.csproj");
            var document = XDocument.Load(projectPath);
            var postBuildTarget = document.Descendants("Target")
                .FirstOrDefault(element => string.Equals((string?)element.Attribute("Name"), "PostBuild", StringComparison.Ordinal));

            Assert.NotNull(postBuildTarget);
            var modFolder = postBuildTarget!
                .Descendants("ModFolder")
                .Single()
                .Value;

            Assert.Equal($"$(BannerlordModulesRoot)\\{moduleName}", modFolder);
        }

        [Fact]
        public void DependencyCleanupTarget_UsesSharedModulesRoot()
        {
            string targetsPath = Path.Combine(FindRepoRoot(), "Directory.Build.targets");
            var document = XDocument.Load(targetsPath);

            var cleanupTarget = document.Descendants("Target")
                .First(element => string.Equals((string?)element.Attribute("Name"), "RemoveInstalledModuleDependencyDlls", StringComparison.Ordinal));
            Assert.Empty(cleanupTarget.Descendants("BannerlordModulesRoot"));
            Assert.Equal(@"$(BannerlordModulesRoot)\$(MSBuildProjectName)\bin\Win64_Shipping_Client",
                cleanupTarget.Descendants("InstalledModuleBin").Single().Value);
            var condition = (string?)cleanupTarget.Attribute("Condition") ?? "";
            Assert.Contains("'$(BannerlordModulesRoot)' != ''", condition);
            Assert.Contains("'$(SkipBannerlordModuleCopy)' != 'true'", condition);
        }

        [Fact]
        public void PackagingCanDisableDeploymentForEveryModule()
        {
            var projects = Directory.EnumerateDirectories(FindRepoRoot())
                .Where(directory => File.Exists(Path.Combine(directory, "SubModule.xml")))
                .Select(directory => Path.Combine(directory, Path.GetFileName(directory) + ".csproj"))
                .ToList();

            Assert.NotEmpty(projects);
            foreach (var project in projects)
            {
                var target = XDocument.Load(project).Descendants("Target")
                    .Single(element => (string?)element.Attribute("Name") == "PostBuild");
                Assert.Contains("'$(SkipBannerlordModuleCopy)' != 'true'", (string?)target.Attribute("Condition") ?? "");
            }
        }

        private static void AssertConditionalProperty(
            IReadOnlyDictionary<string, XElement> properties,
            string propertyName,
            string? expectedValue = null)
        {
            Assert.True(properties.TryGetValue(propertyName, out var property), $"Missing {propertyName}.");
            Assert.Contains($"'$({propertyName})' == ''", (string?)property.Attribute("Condition") ?? "");
            if (expectedValue != null)
            {
                Assert.Equal(expectedValue, property.Value);
            }
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "SettlementAutomationCore")) &&
                    Directory.Exists(Path.Combine(dir.FullName, "EquipmentManager")))
                {
                    return dir.FullName;
                }

                dir = dir.Parent;
            }

            throw new DirectoryNotFoundException("Could not find Bannerlord-Mods repository root.");
        }
    }
}
