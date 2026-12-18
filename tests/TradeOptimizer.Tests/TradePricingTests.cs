using Xunit;

namespace TradeOptimizer.Tests
{
    public class TradePricingTests
    {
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
        public void UntrackedConversionUsesTownDiscountWhileTrackedCrushStillRequiresGoodBuy()
        {
            TradeBlockReason Check(int discount, bool tracked = false, float reference = 17.63f) =>
                TradeCandidatePolicy.BuyPrice(16, reference, TradingStance.Aggressive, false, .8f,
                    reference * .5f, null, discount, tracked);
            Assert.Equal(TradeBlockReason.None, Check(23));
            Assert.Equal(TradeBlockReason.PriceThreshold, Check(0));
            Assert.Equal(TradeBlockReason.NoProfitExpected, Check(23, reference: 16));
            Assert.NotEqual(TradeBlockReason.None, Check(23, tracked: true));
            var totals = new RoundTripTotals();
            Assert.True(totals.TryAdd(13, 16, null, 100, 3, 100, 16));
            Assert.False(totals.TryAdd(12, 15, null, 100, 3, 100, 16));
        }

        [Fact]
        public void TrackedSalesStopAtCostEvenIfTheSpreadExceedsTheProfit()
        {
            var totals = new RoundTripTotals();
            Assert.True(totals.TryAdd(12, 15, 10, 100, 10, 100, 15));
            Assert.True(totals.TryAdd(11, 14, 10, 100, 10, 100, 15));
            Assert.False(totals.TryAdd(10, 13, 10, 100, 10, 100, 15));
            Assert.Equal(2, totals.Quantity);
            Assert.Equal(23, totals.Revenue);
            Assert.Equal(29, totals.Cost);
        }

        [Theory]
        [InlineData(10, 10, 12, 100, 10, 100, 15)]
        [InlineData(9, 10, 12, 100, 10, 100, 15)]
        [InlineData(11, 10, 12, 10, 10, 100, 15)]
        [InlineData(11, 10, 13, 100, 1, 100, 15)]
        [InlineData(11, 10, 13, 100, 10, 12, 15)]
        [InlineData(11, 10, 13, 100, 10, 100, 12)]
        public void RejectedFirstPairLeavesNothingToRebuy(int sale, int basis, int buy, int gold,
            int budget, int cap, int buyLimit)
        {
            var totals = new RoundTripTotals();
            Assert.False(totals.TryAdd(sale, buy, basis, gold, budget, cap, buyLimit));
            Assert.Equal(0, totals.Quantity);
        }

        [Fact]
        public void RebuyCanStopAtBudgetAndLeaveRoomForOrdinaryPurchases()
        {
            var totals = new RoundTripTotals();
            Assert.True(totals.TryAdd(12, 14, 10, 100, 2, 100, 15));
            Assert.False(totals.TryAdd(11, 13, 10, 100, 2, 100, 15));
            Assert.Equal(1, totals.Quantity);
            Assert.Equal(14, totals.Cost);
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
