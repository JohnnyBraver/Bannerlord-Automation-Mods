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

        public int? GetDiscount(TradeMarketStack stack) => Get(stack.EquipmentElement, selling: false);
        public int? GetPremium(TradeMarketStack stack) => Get(stack.EquipmentElement, selling: true);

        public int? GetDiscount(EquipmentElement element, int? neutral = null) => Get(element, false, neutral);
        public int? GetPremium(EquipmentElement element, int? neutral = null) => Get(element, true, neutral);

        private int? Get(EquipmentElement element, bool selling, int? neutral = null)
        {
            var item = element.Item;
            if (item.Type != ItemObject.ItemTypeEnum.Goods && item.Type != ItemObject.ItemTypeEnum.Animal &&
                item.Type != ItemObject.ItemTypeEnum.Horse) return null;
            string key = TradingEngine.GetTradeIdentityKey(element);
            if (!_otherTownTotals.TryGetValue(key, out float others))
            {
                foreach (var town in Town.AllTowns)
                    if (town != _context.Settlement.Town) others += town.GetItemPrice(element);
                _otherTownTotals[key] = others;
            }

            // TownHelpers.CalculatePriceDeviationRatio includes the local neutral
            // buy price in the mean. Use the simulated market for that term:
            // reading Town directly would repeat the opening tooltip after a transfer.
            int local = neutral ?? _context.Logic.MarketData.GetPrice(element, null, false, null);
            return TradeCandidatePolicy.DisplayedPercent(local, others, Town.AllTowns.Count, selling);
        }
    }
}
