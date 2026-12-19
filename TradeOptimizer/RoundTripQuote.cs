using System;
using SettlementAutomationCore;
using SettlementAutomationCore.Transactions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace TradeOptimizer
{
    internal sealed class RoundTripQuote
    {
        public EquipmentElement Element { get; }
        public int Quantity { get; }
        public int Revenue { get; }
        public int Cost { get; }
        public int NetCost => Cost - Revenue;

        // Core validates the exact staged rebuy before ordinary purchases. Vanilla
        // combines later units of the same item into one receipt at confirmation.
        internal static bool Confirmed(bool sold, int quantity, int cost, int bought, int paid) =>
            sold && (bought == quantity ? paid == cost : bought > quantity && paid > cost);

        private RoundTripQuote(EquipmentElement element, RoundTripTotals totals)
        {
            Element = element;
            Quantity = totals.Quantity;
            Revenue = totals.Revenue;
            Cost = totals.Cost;
        }

        // Price both legs on an isolated market. Reversing a transfer on the
        // same InventoryLogic would refund the last quote instead of repricing it.
        public static RoundTripQuote? Estimate(TradeContext context, EquipmentElement element, int quantity,
            int budget, int valueLimit, float buyLimit, out string reason)
        {
            reason = "invalid quantity or unsupported market";
            if (quantity <= 0 || !context.Settlement.IsTown ||
                !(context.Logic.MarketData is TownMarketData town)) return null;
            var market = new SimulatedTownMarketData(town);
            var unit = new ItemRosterElement(element, 1);
            var totals = new RoundTripTotals();
            for (int i = 0; i < quantity; i++)
            {
                int sale = market.GetPrice(element, context.Party, true, context.Logic.OtherParty);
                market.OnRosterUpdated(unit, 1);
                // Buying back N units visits these exact stock levels in reverse.
                int buy = market.GetPrice(element, context.Party, false, context.Logic.OtherParty);
                if (!totals.TryAdd(sale, buy, context.AvailableMerchantGold, budget, valueLimit, buyLimit))
                {
                    reason = $"unit {i + 1}/{quantity}, {totals.Rejection}";
                    return null;
                }
            }
            reason = string.Empty;
            return new RoundTripQuote(element, totals);
        }
    }

    internal sealed class RoundTripTotals
    {
        public int Quantity { get; private set; }
        public int Revenue { get; private set; }
        public int Cost { get; private set; }

        internal string Rejection { get; private set; } = string.Empty;

        private bool Reject(string reason)
        {
            Rejection = reason;
            return false;
        }

        internal bool TryAdd(int sale, int buy, int merchantGold, int budget, int valueLimit, float buyLimit)
        {
            if (sale <= 0 || buy <= 0) return Reject($"invalid quote sell={sale}d buy={buy}d");
            if (buy > buyLimit) return Reject($"rebuy {buy}d above opening {buyLimit}d");
            long revenue = (long)Revenue + sale;
            long cost = (long)Cost + buy;
            if (revenue > merchantGold) return Reject($"merchant needs {revenue}d, available {merchantGold}d");
            if (cost > valueLimit) return Reject($"rebuy {cost}d exceeds value cap {valueLimit}d");
            if (cost < revenue) return Reject($"unexpected spread, sale {revenue}d exceeds rebuy {cost}d");
            if (cost - revenue > budget) return Reject($"net cost {cost - revenue}d exceeds available {budget}d");
            Rejection = string.Empty;
            Quantity++;
            Revenue = (int)revenue;
            Cost = (int)cost;
            return true;
        }
    }
}
