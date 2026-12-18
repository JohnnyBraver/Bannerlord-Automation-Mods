using Xunit;

namespace TradeOptimizer.Tests
{
    public class TradePricingTests
    {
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
