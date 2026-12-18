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
        public string ProfitNote { get; }
        public int NetCost => Cost - Revenue;

        internal static float BuyLimit(bool tracked, int price, float reference, float buyFactor,
            float goodBuyFactor, int? discount)
        {
            if (price <= 0 || price >= reference) return 0;
            if (tracked) return reference * Math.Min(goodBuyFactor, buyFactor);
            // Rebuying retraces cheaper stock levels. Cap it at the opening quote.
            return TradeCandidatePolicy.PassesBuyPriceThreshold(price, reference, buyFactor, discount) ? price : 0;
        }

        private RoundTripQuote(EquipmentElement element, RoundTripTotals totals, float? basis)
        {
            Element = element;
            Quantity = totals.Quantity;
            Revenue = totals.Revenue;
            Cost = totals.Cost;
            ProfitNote = basis.HasValue
                ? $" Tracked sale margin {Revenue - Quantity * basis.Value:F2}d before rebuy."
                : " Untracked conversion. Trade XP requires a later profitable sale.";
        }

        // Price both legs on an isolated market. Reversing a transfer on the
        // same InventoryLogic would refund the last quote instead of repricing it.
        public static RoundTripQuote? Estimate(TradeContext context, EquipmentElement element, int quantity,
            float? basis, int budget, int valueLimit, float buyLimit)
        {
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
                // Pair each quote now so a budget cap can shorten the profitable prefix.
                int buy = market.GetPrice(element, context.Party, false, context.Logic.OtherParty);
                if (!totals.TryAdd(sale, buy, basis, context.AvailableMerchantGold, budget, valueLimit, buyLimit))
                    break;
            }
            // Untracked conversion remains all-or-nothing for the sellable quantity.
            if (totals.Quantity == 0 || (!basis.HasValue && totals.Quantity != quantity)) return null;
            return new RoundTripQuote(element, totals, basis);
        }
    }

    internal sealed class RoundTripTotals
    {
        public int Quantity { get; private set; }
        public int Revenue { get; private set; }
        public int Cost { get; private set; }

        internal bool TryAdd(int sale, int buy, float? basis, int merchantGold, int budget, int valueLimit, float buyLimit)
        {
            if (sale <= 0 || buy <= 0 || buy > buyLimit || (basis.HasValue && sale <= basis.Value)) return false;
            long revenue = (long)Revenue + sale;
            long cost = (long)Cost + buy;
            if (revenue > merchantGold || cost > valueLimit || cost < revenue || cost - revenue > budget)
                return false;
            Quantity++;
            Revenue = (int)revenue;
            Cost = (int)cost;
            return true;
        }
    }
}
