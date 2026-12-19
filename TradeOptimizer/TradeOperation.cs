using System;
using System.Collections.Generic;
using System.Linq;
using SettlementAutomationCore;
using TaleWorlds.Core;

namespace TradeOptimizer
{
    // Physical stock and purchase history can diverge even for a single food stack.
    // Record marginal proceeds while we still know the price of each tracked unit.
    internal sealed class CargoPosition
    {
        public int Owned { get; }
        public int? Ledger { get; }
        public int Sold { get; private set; }
        public int Revenue { get; private set; }
        public int PrefixGold { get; private set; }
        public int Prefix => Math.Min(Sold, Ledger ?? 0);
        public int? RemainingLedger => Ledger.HasValue ? Math.Max(0, Ledger.Value - Sold) : (int?)null;
        public int Available(int sellable) => Math.Max(0, Math.Min(Owned, sellable) - Sold);

        public CargoPosition(int owned, int? ledger)
        {
            Owned = owned;
            Ledger = ledger;
        }

        public void Sell(int price)
        {
            if (Sold >= Owned) throw new InvalidOperationException("Sale exceeds projected inventory.");
            if (Sold < Ledger) PrefixGold += price;
            Sold++;
            Revenue += price;
        }

        public bool Dilutes(int extra, int gold) => Prefix > 0 && Sold + extra > Prefix &&
            (long)PrefixGold * (Sold + extra) > (long)(Revenue + gold) * Prefix;
    }

    internal static class TradeOperation
    {
        internal static bool Matches(TradeProposal batch, bool previousConfirmed,
            IReadOnlyList<(ItemRosterElement Stack, int Gold)> sales,
            IReadOnlyList<(ItemRosterElement Stack, int Gold)> buys)
        {
            if (!previousConfirmed) return false;
            foreach (var action in batch.Actions)
            {
                var fills = action.ActionType == TradeActionType.Sell ? sales : buys;
                var fill = fills.FirstOrDefault(f => f.Stack.EquipmentElement.Equals(action.EquipmentElement));
                if (fill.Stack.Amount != action.Quantity || fill.Gold != action.ExpectedGold) return false;
            }
            return true;
        }

        // Pack independent transfers into the same history. Only a cheaper tail
        // and a reversal of the same equipment require new histories.
        internal static List<TradeProposal> Compile(TradePlan plan, IReadOnlyList<RoundTripQuote> conversions, bool preserve,
            int merchantGold = 0)
        {
            var prefix = new List<TradeAction>();
            var exchange = new List<TradeAction>();
            var restore = new List<TradeAction>();
            var orders = plan.ToTradeProposal(staged: true).Actions;
            var byKey = conversions.ToDictionary(q => TradingEngine.GetTradeIdentityKey(q.Element));
            foreach (var order in orders)
            {
                string key = TradingEngine.GetTradeIdentityKey(order.EquipmentElement);
                if (order.ActionType == TradeActionType.Sell)
                {
                    var cargo = plan.Cargo[key];
                    if (order.Quantity != cargo.Sold || order.ExpectedGold != cargo.Revenue)
                        throw new InvalidOperationException("Sale order differs from projected cargo.");
                    continue;
                }
                if (!byKey.ContainsKey(key)) exchange.Add(order);
            }
            foreach (var element in orders.Where(a => a.ActionType == TradeActionType.Sell)
                .Select(a => a.EquipmentElement).Concat(conversions.Select(q => q.Element)).Distinct())
            {
                string key = TradingEngine.GetTradeIdentityKey(element);
                var position = plan.Cargo[key];
                byKey.TryGetValue(key, out var conversion);
                int extra = conversion?.Quantity ?? 0;
                int gold = conversion?.Revenue ?? 0;
                if (conversion != null && (position.RemainingLedger != 0 || extra > position.Owned - position.Sold))
                    throw new InvalidOperationException("Conversion exceeds the untracked remainder.");
                int quantity = position.Sold + extra;
                int proceeds = position.Revenue + gold;
                if (preserve && position.Dilutes(extra, gold))
                {
                    prefix.Add(new TradeAction(element, position.Prefix, TradeActionType.Sell) { ExpectedGold = position.PrefixGold });
                    quantity -= position.Prefix;
                    proceeds -= position.PrefixGold;
                }
                exchange.Add(new TradeAction(element, quantity, TradeActionType.Sell) { ExpectedGold = proceeds });
                if (conversion == null) continue;
                var purchase = orders.SingleOrDefault(a => a.ActionType == TradeActionType.Buy && a.EquipmentElement.Equals(element));
                restore.Add(new TradeAction(element, extra + (purchase?.Quantity ?? 0), TradeActionType.Buy)
                    { ExpectedGold = conversion.Cost + (purchase?.ExpectedGold ?? 0) });
            }
            // An unrelated split can share both histories with a conversion
            // if the merchant can fund all the early sales without the buys.
            if (prefix.Count > 0 && restore.Count > 0 &&
                !prefix.Any(a => byKey.ContainsKey(TradingEngine.GetTradeIdentityKey(a.EquipmentElement))))
            {
                var early = exchange.Where(a => a.ActionType == TradeActionType.Sell &&
                    byKey.ContainsKey(TradingEngine.GetTradeIdentityKey(a.EquipmentElement))).ToList();
                if (prefix.Concat(early).Sum(a => (long)a.ExpectedGold!.Value) <= merchantGold)
                {
                    prefix.AddRange(early);
                    exchange.RemoveAll(early.Contains);
                    exchange.AddRange(restore);
                    restore.Clear();
                }
            }
            return new[] { prefix, exchange, restore }.Where(group => group.Count > 0)
                .Select(group => new TradeProposal(group)
                {
                    RequireExactExchange = group.Any(a => a.ActionType == TradeActionType.Buy)
                        && group.Any(a => a.ActionType == TradeActionType.Sell)
                }).ToList();
        }
    }
}
