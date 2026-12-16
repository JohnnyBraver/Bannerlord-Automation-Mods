using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using SettlementAutomationCore.Transactions;
using Xunit;

namespace SettlementAutomationCore.Tests
{
    public class VillageMarketFixtureTests
    {
        public static IEnumerable<object[]> CapturedMarkets()
        {
            var assembly = typeof(VillageMarketFixtureTests).Assembly;
            string resource = assembly.GetManifestResourceNames().Single(n => n.EndsWith(".village-market-quotes.json", StringComparison.Ordinal));
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            return JArray.Parse(reader.ReadToEnd()).Select(row => new object[]
            {
                $"{row["village"]} / {row["item"]}",
                row.ToString()
            }).ToList();
        }

        [Theory]
        [MemberData(nameof(CapturedMarkets))]
        public void CapturedVillageQuote_ReproducesReferenceAndCapDecisions(string name, string json)
        {
            var row = JObject.Parse(json);
            int villageBuy = row["villageQuote"]!.Value<int>("buy");
            float deviation = (row.Value<int?>("tooltipPercent") ?? 0) / 100f;
            var reference = PlayerMarketPricing.FromTooltip(villageBuy, deviation, name);

            Assert.NotNull(reference);
            Assert.Equal(row.Value<double>("referenceMinimum"), reference!.Minimum, 6);
            Assert.Equal(row.Value<double>("referenceMaximum"), reference.Maximum, 6);
            AssertCheck("essential", Settings.DefaultEssentialPriceLimitMultiplier);
            AssertCheck("routine", Settings.DefaultRoutinePriceLimitMultiplier);
            AssertCheck("opportunistic", Settings.DefaultOpportunisticPriceLimitMultiplier);

            void AssertCheck(string profile, float multiplier)
            {
                var expected = row["priceChecks"]![profile]!;
                double cap = reference.GetVerifiedCap(multiplier);
                Assert.Equal(expected.Value<double>("cap"), cap, 6);
                Assert.Equal(expected.Value<string>("result"), villageBuy <= cap ? "withinCap" : "aboveCap");
            }
        }

        [Fact]
        public void McmStartsWithTheSharedPriceDefaults()
        {
            var settings = new Settings();
            Assert.Equal(Settings.DefaultEssentialPriceLimitMultiplier, settings.EssentialPriceLimitMultiplier);
            Assert.Equal(Settings.DefaultRoutinePriceLimitMultiplier, settings.RoutinePriceLimitMultiplier);
            Assert.Equal(Settings.DefaultOpportunisticPriceLimitMultiplier, settings.OpportunisticPriceLimitMultiplier);
        }
    }
}
