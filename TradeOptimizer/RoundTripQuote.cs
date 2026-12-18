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
        public int PeakBuyPrice { get; }
        public int NetCost => Cost - Revenue;

        private RoundTripQuote(EquipmentElement element, int quantity, int revenue, int cost, int peak)
        {
            Element = element;
            Quantity = quantity;
            Revenue = revenue;
            Cost = cost;
            PeakBuyPrice = peak;
        }

        // Price both legs on an isolated market. Reversing a transfer on the
        // same InventoryLogic would refund the last quote instead of repricing it.
        public static RoundTripQuote? Estimate(TradeContext context, EquipmentElement element, int quantity)
        {
            if (quantity <= 0 || !context.Settlement.IsTown ||
                !(context.Logic.MarketData is TownMarketData town)) return null;
            var market = new SimulatedTownMarketData(town);
            var unit = new ItemRosterElement(element, 1);
            long revenue = 0, cost = 0;
            int peak = 0;
            for (int i = 0; i < quantity; i++)
            {
                int price = market.GetPrice(element, context.Party, true, context.Logic.OtherParty);
                if (price <= 0) return null;
                revenue += price;
                if (revenue > context.AvailableMerchantGold) return null;
                market.OnRosterUpdated(unit, 1);
            }
            for (int i = 0; i < quantity; i++)
            {
                int price = market.GetPrice(element, context.Party, false, context.Logic.OtherParty);
                if (price <= 0) return null;
                peak = Math.Max(peak, price);
                cost += price;
                if (cost > int.MaxValue || cost > revenue + context.AvailableGold) return null;
                market.OnRosterUpdated(unit, -1);
            }
            return new RoundTripQuote(element, quantity, (int)revenue, (int)cost, peak);
        }

    }
}
