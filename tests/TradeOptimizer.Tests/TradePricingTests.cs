using Xunit;

namespace TradeOptimizer.Tests
{
    public class TradePricingTests
    {
        [Theory]
        [InlineData(false, 54, 765, false)]
        [InlineData(true, 0, 0, false)]
        [InlineData(true, 53, 765, false)]
        [InlineData(true, 54, 764, false)]
        [InlineData(true, 54, 765, true)]
        [InlineData(true, 55, 765, false)]
        [InlineData(true, 55, 781, false)]
        public void AmitatysConversionRequiresBothReceipts(bool sale, int bought, int paid, bool expected)
        {
            var item = new TaleWorlds.Core.EquipmentElement(new TaleWorlds.Core.ItemObject("clay"), null, null!, false);
            var proposal = new SettlementAutomationCore.TradeProposal(new()
            {
                new SettlementAutomationCore.TradeAction(item, 54, SettlementAutomationCore.TradeActionType.Buy) { ExpectedGold = 765 }
            });
            Assert.Equal(expected, TradeOperation.Matches(proposal, sale,
                System.Array.Empty<(TaleWorlds.Core.ItemRosterElement, int)>(),
                new[] { (new TaleWorlds.Core.ItemRosterElement(item, bought), paid) }));
        }

        [Theory]
        [InlineData(false, true, true, false, true)]
        [InlineData(false, true, true, true, false)]
        [InlineData(false, true, false, false, false)]
        [InlineData(false, false, true, false, false)]
        [InlineData(true, false, false, true, true)]
        public void CaravanDraftsRespectOptInAndExistingTransfers(bool manual, bool enabled, bool autoDraft,
            bool pending, bool expected)
        {
            Assert.Equal(expected, TradeCandidatePolicy.CaravanDraftBlock(manual, enabled, autoDraft, pending) == null);
        }

        [Fact]
        public void OptionalStaticMarketsRequirePricingInformation()
        {
            Assert.True(TradeCandidatePolicy.AllowsMarket(false, false, false, false));
            Assert.False(TradeCandidatePolicy.AllowsMarket(true, false, false, false));
            Assert.False(TradeCandidatePolicy.AllowsMarket(false, true, false, false));
            Assert.True(TradeCandidatePolicy.AllowsMarket(true, false, true, false));
            Assert.True(TradeCandidatePolicy.AllowsMarket(false, true, true, false));
            Assert.True(TradeCandidatePolicy.AllowsMarket(true, false, false, true));
            Assert.False(TradeCandidatePolicy.VisibleProfit(0, 120));
            Assert.False(TradeCandidatePolicy.VisibleProfit(100, 105));
            Assert.True(TradeCandidatePolicy.VisibleProfit(100, 106));
        }

        [Theory]
        [InlineData(20, 10, 50, true)]
        [InlineData(20, 11, 50, false)]
        [InlineData(20, 20, 100, false)]
        [InlineData(0, 0, 50, false)]
        [InlineData(20, 0, 0, false)]
        public void ExchangeOnlySpendsAllowedSalePremium(float premium, float loss, int percent, bool allowed)
        {
            Assert.Equal(allowed, TradePlanner.CanFundSale(premium, loss, percent));
        }

        [Fact]
        public void ConversionRequiresKnownZeroHistoryEvenInAggressive()
        {
            var settings = new Settings();
            settings.TradingStanceDropdown.SelectedIndex = 2;
            settings.LootHandlingDropdown.SelectedIndex = 1;
            Assert.Equal(LootHandlingMode.ConvertToTradeXp, settings.LootHandling);
            Assert.Equal("Convert to Trade XP", settings.LootHandlingDropdown.SelectedValue.ToString());
            Assert.False(TradeCandidatePolicy.CanConvert(null));
            Assert.False(TradeCandidatePolicy.CanConvert(1));
            Assert.False(TradeCandidatePolicy.CanConvert(499));
            Assert.True(TradeCandidatePolicy.CanConvert(0));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ConversionUsesOpeningStackPressureAndOrdinaryBuyRules(bool vanilla)
        {
            TradeBlockReason Check(int owned, bool green) =>
                TradeCandidatePolicy.BuyPrice(16, 17.63f, TradingStance.Aggressive, false, .8f,
                    8.815f, vanilla ? (green ? 2 : 0) : (int?)null, green ? 23 : 0,
                    saturation: TradeCandidatePolicy.SaturationCost(10, owned, 10, 28404));
            Assert.Equal(TradeBlockReason.None, Check(54, true));
            Assert.Equal(TradeBlockReason.PriceThreshold, Check(54, false));
            Assert.Equal(TradeBlockReason.InventorySaturation, Check(561, true));
        }

        [Theory]
        [InlineData(11, 12, 10, 10, 100, 15)]
        [InlineData(11, 13, 100, 1, 100, 15)]
        [InlineData(11, 13, 100, 10, 12, 15)]
        [InlineData(11, 13, 100, 10, 100, 12)]
        public void RejectedFirstPairLeavesNothingToRebuy(int sale, int buy, int gold,
            int budget, int cap, int buyLimit)
        {
            var totals = new RoundTripTotals();
            Assert.False(totals.TryAdd(sale, buy, gold, budget, cap, buyLimit));
            Assert.Equal(0, totals.Quantity);
        }

        [Fact]
        public void ConversionCannotExceedNetBudget()
        {
            var totals = new RoundTripTotals();
            Assert.True(totals.TryAdd(13, 16, 100, 3, 100, 16));
            Assert.False(totals.TryAdd(12, 15, 100, 3, 100, 16));
            Assert.Contains("net cost 6d", totals.Rejection);
            Assert.Equal(1, totals.Quantity);
        }

        [Fact]
        public void ConversionChecksTheWholeUnreservedStackAndReportsTheFailedLimit()
        {
            var totals = new RoundTripTotals();
            for (int i = 0; i < 526 - 6; i++)
                Assert.True(totals.TryAdd(25, 28, 13000, 1560, 14560, 28));
            Assert.Equal(520, totals.Quantity);
            Assert.Equal(1560, totals.Cost - totals.Revenue);
            Assert.False(totals.TryAdd(25, 28, 13000, 2000, 16000, 28));
            Assert.Contains("merchant", totals.Rejection);
            Assert.False(totals.TryAdd(25, 28, 14000, 2000, 14560, 28));
            Assert.Contains("value cap", totals.Rejection);
            Assert.False(totals.TryAdd(25, 29, 14000, 2000, 16000, 28));
            Assert.Contains("opening", totals.Rejection);
            Assert.Equal(520, totals.Quantity);
        }

        [Fact]
        public void RumorSliderBlendsVisibleFreshnessWeightedReports()
        {
            double fresh = RumorPricing.VisibleWeight(90, 150, 100, 90, 5);
            double old = RumorPricing.VisibleWeight(90, 120, 100, 90, 1);
            Assert.Equal(1d, fresh);
            Assert.Equal(0.5d, old);
            double sum = fresh * 150 + old * 120;
            Assert.Equal(100f, RumorPricing.Blend(100, sum, fresh + old, 0));
            Assert.Equal(110f, RumorPricing.Blend(100, sum, fresh + old, 25));
            Assert.Equal(140f, RumorPricing.Blend(100, sum, fresh + old, 100));
            Assert.Equal(100f, RumorPricing.Blend(100, 0, 0, 100));
            Assert.Equal(0d, RumorPricing.VisibleWeight(90, 150, 100, 90, 0));
            Assert.Equal(0d, RumorPricing.VisibleWeight(70, 150, 100, 90, 5));
            Assert.Equal(0d, RumorPricing.VisibleWeight(90, 110, 100, 90, 5));
        }
    }
}
