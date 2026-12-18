using System.Collections.Generic;
using SettlementAutomationCore;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace TradeOptimizer
{
    // One planning pass. Only the current market's stock changes during the draft.
    internal sealed class TownPriceSignals
    {
        private readonly TradeContext _context;
        private readonly Dictionary<string, float> _otherTownTotals = new Dictionary<string, float>();

        public TownPriceSignals(TradeContext context) => _context = context;

        public int? GetDiscount(TradeMarketStack stack) => Get(stack, selling: false);
        public int? GetPremium(TradeMarketStack stack) => Get(stack, selling: true);

        private int? Get(TradeMarketStack stack, bool selling)
        {
            var item = stack.Item;
            if (item.Type != ItemObject.ItemTypeEnum.Goods && item.Type != ItemObject.ItemTypeEnum.Animal &&
                item.Type != ItemObject.ItemTypeEnum.Horse) return null;
            var element = stack.EquipmentElement;
            if (!_otherTownTotals.TryGetValue(stack.IdentityKey, out float others))
            {
                foreach (var town in Town.AllTowns)
                    if (town != _context.Settlement.Town) others += town.GetItemPrice(element);
                _otherTownTotals[stack.IdentityKey] = others;
            }

            // TownHelpers.CalculatePriceDeviationRatio includes the local neutral
            // buy price in the mean. Use the simulated market for that term:
            // reading Town directly would repeat the opening tooltip after a transfer.
            int local = _context.Logic.MarketData.GetPrice(element, null, false, null);
            return TradeCandidatePolicy.DisplayedPercent(local, others, Town.AllTowns.Count, selling);
        }
    }
}
