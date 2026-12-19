using System;
using System.Collections.Generic;
using System.Linq;
using SettlementAutomationCore;
using SettlementAutomationCore.Transactions;

namespace TradeOptimizer
{
    // One plan only. Freeze category stock before the draft changes prices.
    // See docs/trade-saturation-experiment.md for the full-dump benchmark.
    internal sealed class MarketSaturation
    {
        private readonly TradeContext context;
        private readonly int percent;
        private readonly Dictionary<string, (SimulatedTownMarketData Market, int Reserve, int Bid)> opening = new();
        private readonly Dictionary<(string, int), int> quotes = new();

        internal MarketSaturation(TradeContext context, TradeMarketSnapshot snapshot, int percent)
        {
            this.context = context;
            this.percent = percent;
            foreach (var stack in snapshot.PlayerStacks.Concat(snapshot.MerchantStacks))
            {
                if (opening.ContainsKey(stack.IdentityKey) || !TradeCandidatePolicy.IsCommodityCandidate(stack.Item)
                    || stack.Item.IsAnimal || stack.Item.IsMountable) continue;
                var item = stack.EquipmentElement;
                var market = SimulatedTownMarketData.PreviewTransfer(context.Logic.MarketData, item, 0);
                if (market == null) continue;
                int owned = snapshot.PlayerStacks.FirstOrDefault(s => s.IdentityKey == stack.IdentityKey)?.InitialCount ?? 0;
                int available = context.SellableItems.FirstOrDefault(s => s.Matches(item))?.AvailableQuantity ?? 0;
                opening[stack.IdentityKey] = (market, Math.Max(0, owned - available),
                    market.GetPrice(item, context.Party, true, context.Logic.OtherParty));
            }
        }

        internal static int Surplus(int owned, int reserve) => Math.Max(0, owned - reserve);

        internal static float Penalty(float reference, int bid, int end, int percent) =>
            bid <= 0 || reference <= 0 ? 0f :
            reference * Math.Max(0, 1f - (float)Math.Max(0, end) / bid) * percent / 100f;

        internal float Cost(TradeMarketStack stack, int owned, SimulatedTownMarketData? reverse = null, float? reference = null)
        {
            if (owned <= 0 || (reference ?? stack.BuyReferencePrice) <= 0 || !opening.TryGetValue(stack.IdentityKey, out var start))
                return 0f;
            int units = Surplus(owned, start.Reserve);
            if (units == 0 || start.Bid <= 0) return 0f;
            // A fresh entry after selling would start at the post-sale bid.
            // Never reuse the opening market cache for this veto.
            if (reverse != null)
            {
                var element = stack.EquipmentElement;
                var dump = SimulatedTownMarketData.PreviewTransfer(reverse, element, units);
                if (dump == null) return 0f;
                return Penalty(reference ?? stack.BuyReferencePrice,
                    reverse.GetPrice(element, context.Party, true, context.Logic.OtherParty),
                    dump.GetPrice(element, context.Party, true, context.Logic.OtherParty), percent);
            }
            var key = (stack.IdentityKey, units);
            if (!quotes.TryGetValue(key, out int end))
            {
                var item = stack.EquipmentElement;
                var preview = SimulatedTownMarketData.PreviewTransfer(start.Market, item, units);
                if (preview == null) return 0f;
                quotes[key] = end = preview.GetPrice(item, context.Party, true, context.Logic.OtherParty);
            }
            return Penalty(stack.BuyReferencePrice, start.Bid, end, percent);
        }
    }
}
