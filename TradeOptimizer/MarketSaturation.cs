using System;
using System.Collections.Generic;
using System.Linq;
using SettlementAutomationCore;
using SettlementAutomationCore.Transactions;

namespace TradeOptimizer
{
    // Only reservations stay fixed. Each bid pair must use the same draft
    // as the owned count, including any hypothetical sale in a swap basket.
    internal sealed class MarketSaturation
    {
        private readonly TradeContext context;
        private readonly int percent;
        private readonly Dictionary<string, int> reserves = new();

        internal MarketSaturation(TradeContext context, TradeMarketSnapshot snapshot, int percent)
        {
            this.context = context;
            this.percent = percent;
            foreach (var stack in snapshot.PlayerStacks)
            {
                int available = context.SellableItems.FirstOrDefault(s => s.Matches(stack.EquipmentElement))?.AvailableQuantity ?? 0;
                reserves[stack.IdentityKey] = Math.Max(0, stack.InitialCount - available);
            }
        }

        internal static int Surplus(int owned, int reserve) => Math.Max(0, owned - reserve);

        internal static float Penalty(float reference, int bid, int end, int percent) =>
            bid <= 0 || reference <= 0 ? 0f :
            reference * Math.Max(0, 1f - (float)Math.Max(0, end) / bid) * percent / 100f;

        internal static float DraftCost(int owned, int reserve, float reference, int percent, Func<int, int> bidAtDelta)
        {
            int units = Surplus(owned, reserve);
            if (units == 0 || reference <= 0) return 0f;
            return Penalty(reference, bidAtDelta(0), bidAtDelta(units), percent);
        }

        internal float Cost(TradeMarketStack stack, int owned, SimulatedTownMarketData? reverse = null, float? reference = null)
        {
            if (owned <= 0 || !TradeCandidatePolicy.IsCommodityCandidate(stack.Item)) return 0f;
            reserves.TryGetValue(stack.IdentityKey, out int reserve);
            var current = reverse ?? context.Logic.MarketData;
            var item = stack.EquipmentElement;
            return DraftCost(owned, reserve, reference ?? stack.BuyReferencePrice, percent, delta =>
            {
                var market = delta == 0 ? current : SimulatedTownMarketData.PreviewTransfer(current, item, delta) ?? current;
                return market.GetPrice(item, context.Party, true, context.Logic.OtherParty);
            });
        }
    }
}
