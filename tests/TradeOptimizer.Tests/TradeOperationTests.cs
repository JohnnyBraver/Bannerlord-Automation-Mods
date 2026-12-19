using System;
using System.Linq;
using SettlementAutomationCore;
using TaleWorlds.Core;
using Xunit;

namespace TradeOptimizer.Tests
{
    // Inputs are receipt totals from SettlementAutomationCore_Log and opening
    // ledger/reserves from TradeOptimizer_Log. Marginal prices were not recorded.
    public class TradeOperationTests
    {
        private static EquipmentElement Item(string id) => new EquipmentElement(new ItemObject(id), null, null!, false);

        private static void Order(TradePlan plan, EquipmentElement item, bool buy, int count, int total,
            TradePlanPhase phase = TradePlanPhase.MarginSwap)
        {
            plan.RecordAction(new PlannedTradeAction(buy ? PlannedTradeActionKind.Buy : PlannedTradeActionKind.Sell,
                phase, item, TradingEngine.GetTradeIdentityKey(item), item.Item.StringId,
                count, total, 0, 0, 0, 0));
        }

        // Distribute the logged total for fixtures that never cross a ledger boundary.
        private static void Fill(CargoPosition position, int count, int total)
        {
            for (int i = 0; i < count; i++) position.Sell(total / count + (i < total % count ? 1 : 0));
        }

        private static RoundTripQuote Conversion(EquipmentElement item, int count, int sale, int buy)
        {
            var totals = new RoundTripTotals();
            for (int i = 0; i < count; i++)
                Assert.True(totals.TryAdd(sale / count + (i < sale % count ? 1 : 0),
                    buy / count + (i < buy % count ? 1 : 0), sale, buy - sale, buy, buy));
            return new RoundTripQuote(item, totals);
        }

        [Fact]
        public void Amitatys_213850_TenSalesReachButNeverCrossTheLedgerBoundary()
        {
            var plan = new TradePlan();
            foreach (var (id, owned, ledger, units, revenue) in new[] {
                ("meat",92,43,43,1307), ("clay",561,499,20,254), ("planks",80,78,12,1266),
                ("linen",13,11,11,1473), ("pottery",66,64,10,950), ("grapes",230,135,9,248),
                ("tools",22,26,9,1887), ("velvet",16,14,6,1630), ("silk",54,36,4,112),
                ("wine",123,122,3,297) })
            {
                var item = Item(id);
                var cargo = plan.Cargo[TradingEngine.GetTradeIdentityKey(item)] = new CargoPosition(owned, ledger);
                Fill(cargo, units, revenue);
                Order(plan, item, false, units, revenue, TradePlanPhase.Sell);
                Assert.Equal(ledger - units, cargo.RemainingLedger);
            }
            var batch = Assert.Single(TradeOperation.Compile(plan, Array.Empty<RoundTripQuote>(), true));
            Assert.Equal(10, batch.Actions.Count);
            Assert.Equal(127, batch.Actions.Sum(a => a.Quantity));
            Assert.Equal(9424, batch.Actions.Sum(a => a.ExpectedGold));
        }

        [Fact]
        public void PenCannoc_092053_OneExchangeRetains78GrainIncludingEightReserved()
        {
            var plan = new TradePlan();
            var grain = Item("grain");
            var position = plan.Cargo[TradingEngine.GetTradeIdentityKey(grain)] = new CargoPosition(224, 0);
            // All nine [Swap Evaluation] rows in execution order. Use their
            // basket proceeds and opportunity costs, not an opening unit price.
            var items = new System.Collections.Generic.Dictionary<string, EquipmentElement>();
            EquipmentElement Stock(string id) => items.TryGetValue(id, out var value) ? value : items[id] = Item(id);
            foreach (var (id, paid, gain, forgone, units, proceeds) in new[] {
                ("fur",134,65.7012f,31.20f,28,246), ("fur",137,64.3631f,32f,40,320),
                ("fur",141,58.6917f,28.80f,36,288), ("oil",110,22.3565f,10.40f,13,104),
                ("beer",44,14.1710f,6.40f,8,64), ("beer",45,12.8999f,6.40f,8,64),
                ("beer",46,10.8354f,4.80f,6,48), ("beer",47,10.4062f,4.80f,6,48),
                ("hides",64,8.6182f,0.80f,1,8) })
            {
                Assert.True(TradePlanner.SwapBasket.Fits(gain, 50, forgone));
                Fill(position, units, proceeds);
                Order(plan, grain, false, units, proceeds);
                Order(plan, Stock(id), true, 1, paid);
            }
            // Residual direct buys from the Core summary.
            foreach (var (id, units, paid) in new[] {
                ("beer",21,965), ("pottery",22,1542), ("oil",8,915), ("linen",8,1151),
                ("fur",3,448), ("planks",5,576), ("jewelry",2,1053), ("velvet",1,348) })
                Order(plan, Stock(id), true, units, paid, TradePlanPhase.DirectBuy);

            var batch = Assert.Single(TradeOperation.Compile(plan, Array.Empty<RoundTripQuote>(), true));
            Assert.True(batch.RequireExactExchange);
            Assert.Equal(10, batch.Actions.Count);
            Assert.Equal(1190, batch.Actions.Single(a => a.ActionType == TradeActionType.Sell).ExpectedGold);
            Assert.Equal(1147, batch.Actions.Single(a => a.EquipmentElement.Equals(Stock("beer"))).ExpectedGold);
            Assert.Equal(0.37f, TradeCandidatePolicy.SaturationCost(10, position.Owned - position.Sold, 10, 21083.4f), 2);
            Assert.Equal(79, batch.Actions.Where(a => a.ActionType == TradeActionType.Buy).Sum(a => a.Quantity));
            Assert.Equal(-6576, batch.Actions.Sum(a => (a.ActionType == TradeActionType.Buy ? -1 : 1) * a.ExpectedGold));
            Assert.Equal(78, position.Owned - position.Sold);
            Assert.Equal(70, position.Available(224 - 8));
            Assert.Equal(0, position.RemainingLedger);
        }

        [Theory]
        [InlineData("meat", 526, 518, 9290, 10743, 0, 67, 1916, 451)]
        [InlineData("grain", 266, 258, 1526, 1806, 1, 257, 2395, 1)]
        public void December19_ConversionThenLaterSale(string id, int owned, int count, int sale, int buy,
            int eaten, int sold, int revenue, int remaining)
        {
            var plan = new TradePlan();
            var item = Item(id);
            var position = plan.Cargo[TradingEngine.GetTradeIdentityKey(item)] = new CargoPosition(owned, 0);
            var quote = Conversion(item, position.Available(owned - 8), sale, buy);
            var batches = TradeOperation.Compile(plan, new[] { quote }, true);
            Assert.Equal(2, batches.Count);
            Assert.Equal(sale, Assert.Single(batches[0].Actions).ExpectedGold);
            var receipt = Assert.Single(batches[1].Actions);
            Assert.Equal(TradeActionType.Buy, receipt.ActionType);
            Assert.Equal(count, receipt.Quantity);
            Assert.Equal(buy, receipt.ExpectedGold);

            var next = new CargoPosition(owned - eaten, receipt.Quantity);
            Fill(next, sold, revenue);
            Assert.Equal(remaining, next.RemainingLedger);
            Assert.Equal(revenue, next.PrefixGold);
            Assert.False(next.Dilutes(0, 0));
        }

        [Fact]
        public void Hypothetical_MixedSaleAndConversionNeedThreeHistoriesOnlyWhenDiluted()
        {
            var plan = new TradePlan();
            var item = Item("grain");
            var cargo = plan.Cargo[TradingEngine.GetTradeIdentityKey(item)] = new CargoPosition(18, 2);
            cargo.Sell(12);
            Assert.Equal(1, cargo.RemainingLedger);
            cargo.Sell(12);
            cargo.Sell(10);
            Order(plan, item, false, 3, 34);
            Assert.Equal(0, cargo.RemainingLedger);
            var quotes = new[] { Conversion(item, cargo.Available(10), 56, 63) };
            var batches = TradeOperation.Compile(plan, quotes, true);
            Assert.Equal(new[] { 2, 8, 7 }, batches.Select(b => Assert.Single(b.Actions).Quantity));
            Assert.Equal(new int?[] { 24, 66, 63 }, batches.Select(b => b.Actions.Single().ExpectedGold));
            Assert.Equal(2, TradeOperation.Compile(plan, quotes, false).Count);
            Assert.Equal(2, TradeOperation.Compile(plan, Array.Empty<RoundTripQuote>(), true).Count);
        }

        [Theory]
        [InlineData(68, 2)]
        [InlineData(67, 3)]
        public void IndependentSplitSharesConversionHistoriesOnlyWhenFunded(int merchant, int histories)
        {
            var plan = new TradePlan();
            var item = Item("linen");
            var cargo = plan.Cargo[TradingEngine.GetTradeIdentityKey(item)] = new CargoPosition(2, 1);
            cargo.Sell(12);
            cargo.Sell(10);
            Order(plan, item, false, 2, 22);
            Order(plan, Item("oil"), true, 1, 20);
            var grain = Item("grain");
            plan.Cargo[TradingEngine.GetTradeIdentityKey(grain)] = new CargoPosition(7, 0);
            var batches = TradeOperation.Compile(plan, new[] { Conversion(grain, 7, 56, 63) }, true, merchant);
            Assert.Equal(histories, batches.Count);
            Assert.Equal(5, batches.Sum(b => b.Actions.Count));
        }

        [Fact]
        public void Hypothetical_ExtraBuySharesExactRestorationReceipt()
        {
            var plan = new TradePlan();
            var item = Item("clay");
            plan.Cargo[TradingEngine.GetTradeIdentityKey(item)] = new CargoPosition(54, 0);
            Order(plan, item, true, 1, 16);
            var batches = TradeOperation.Compile(plan, new[] { Conversion(item, 54, 640, 765) }, true);
            var rebuy = Assert.Single(batches[1].Actions);
            Assert.Equal(55, rebuy.Quantity);
            Assert.Equal(781, rebuy.ExpectedGold);
        }
    }
}
