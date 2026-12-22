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

            Assert.False(properties.ContainsKey("BannerlordGameRoot"));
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
        public void ModuleImportsBuildSettingsWithoutDeploying(string moduleName)
        {
            var project = XDocument.Load(Path.Combine(FindRepoRoot(), moduleName, $"{moduleName}.csproj"));
            Assert.Contains(project.Descendants("Import"),
                import => (string?)import.Attribute("Project") == "$(BannerlordBuildProps)");
            Assert.Empty(project.Descendants("ModFolder"));
            Assert.Empty(project.Descendants("Copy"));
            Assert.Empty(project.Descendants("Exec"));
        }

        [Fact]
        public void DependencyCleanupOnlyTouchesLocalBuildOutput()
        {
            var targets = XDocument.Load(Path.Combine(FindRepoRoot(), "Directory.Build.targets"));
            var deletes = targets.Descendants("Delete").ToList();
            Assert.Equal("@(CopiedModuleDependencyDlls)", (string?)Assert.Single(deletes).Attribute("Files"));
            var copies = targets.Descendants("CopiedModuleDependencyDlls").ToList();
            Assert.NotEmpty(copies);
            Assert.All(copies, item => Assert.StartsWith("$(TargetDir)", (string?)item.Attribute("Include") ?? ""));
            Assert.DoesNotContain("BannerlordModulesRoot", targets.ToString());
        }

        [Fact]
        public void StandaloneImportsResolveWithoutAnEnvironment()
        {
            var root = FindRepoRoot();
            var props = XDocument.Load(Path.Combine(root, "Directory.Build.props"));
            var fallback = props.Descendants("BannerlordBuildProps").Single();
            Assert.Contains("'$(BannerlordBuildProps)' == ''", (string?)fallback.Attribute("Condition") ?? "");
            Assert.Equal("$(MSBuildThisFileDirectory)Standalone.props", fallback.Value);
            var standalone = XDocument.Load(Path.Combine(root, "Standalone.props"));
            Assert.Equal("true", standalone.Descendants("SkipBannerlordModuleCopy").Single().Value);
            Assert.Empty(standalone.Descendants("Copy"));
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
