using System.Collections.Generic;
using SettlementAutomationCore;
using SettlementAutomationCore.Transactions;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.ViewModelCollection.Inventory;
using TaleWorlds.Core;

namespace TradeOptimizer
{
    internal sealed class VanillaSignals
    {
        private readonly TradeContext _context;
        private readonly TownPriceSignals? _prices;
        private readonly bool _tier2;
        private readonly Dictionary<ItemCategory, float> _means = new Dictionary<ItemCategory, float>();

        public VanillaSignals(TradeContext context, TownPriceSignals? prices)
        {
            _context = context;
            _prices = prices;
            _tier2 = PricingService.HasTier2Perks();
        }

        // Both green bands are positive. The ordinary tooltip has only one green band.
        public int Buy(EquipmentElement element, int liveRow = 0, SimulatedTownMarketData? preview = null)
        {
            if (!_tier2) return _prices?.GetDiscount(element, preview?.GetPrice(element, null!, false, null!)) > 0 ? 2 : 0;
            if (_context.IsMobileTrade) return liveRow;
            var category = element.Item.ItemCategory;
            var town = _context.Settlement.IsVillage ? _context.Settlement.Village.Bound?.Town : _context.Settlement.Town;
            if (town == null || category == null) return 0;
            if (!_means.TryGetValue(category, out float mean))
            {
                // InventoryLogic.InitializeCategoryAverages excludes the current town.
                // A background draft may have no initialized table.
                if (_context.Settlement == Settlement.CurrentSettlement)
                    mean = _context.Logic.GetAveragePriceFactorItemCategory(category);
                if (mean <= 0)
                {
                    if (_context.Settlement.IsVillage || Town.AllTowns.Count <= 1) return 0;
                    mean = 0;
                    foreach (var other in Town.AllTowns)
                        if (other != town) mean += other.MarketData.GetPriceFactor(category);
                    mean /= Town.AllTowns.Count - 1;
                }
                _means[category] = mean;
            }
            float local = (preview ?? _context.Logic.MarketData) is SimulatedTownMarketData draft
                ? draft.GetPriceFactor(category) : town.MarketData.GetPriceFactor(category);
            return (int)SPItemVM.GetProfitTypeFromDiff(local, mean);
        }

        public static bool AcceptBuy(int band, TradingStance stance, bool nearLimit) =>
            band >= (stance == TradingStance.MaxProfit || (stance == TradingStance.Balanced && nearLimit) ? 2 : 1);

        // Diagnostic only. Vanilla uses a strict comparison against rounded cost.
        internal static int MinimumSale(TradingStance stance, float cost)
        {
            float factor = stance == TradingStance.Aggressive ? 0.95f : 0.8f;
            int threshold = (int)(TaleWorlds.Library.MathF.Round(cost) / factor);
            return AcceptSale(stance, cost, threshold) ? threshold : threshold + 1;
        }

        public static bool AcceptSale(TradingStance stance, float cost, int quote)
        {
            if (cost <= 0 || quote <= cost) return false;
            int band = (int)SPItemVM.GetProfitTypeFromDiff(TaleWorlds.Library.MathF.Round(cost), quote);
            return band >= (stance == TradingStance.Aggressive ? 1 : 2);
        }
    }
}
