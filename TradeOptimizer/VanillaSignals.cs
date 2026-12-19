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

        private int MerchantRow(EquipmentElement element, int liveRow, SimulatedTownMarketData? preview)
        {
            if (!_tier2) return 0;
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

        // Positive market bands mean cheap. The item tooltip supplies the
        // extremes even before Tier 2. A caravan only has its own live row.
        public int Market(EquipmentElement element, int liveRow = 0, SimulatedTownMarketData? preview = null)
        {
            int? neutral = preview?.GetPrice(element, null!, false, null!);
            return MarketBand(MerchantRow(element, liveRow, preview),
                _prices?.GetDiscount(element, neutral), _prices?.GetPremium(element, neutral));
        }

        internal static int MarketBand(int merchant, int? discount, int? premium) =>
            premium > 0 ? -2 : discount > 0 ? 2 : merchant;

        internal static int ProfitBand(float cost, int quote) =>
            cost <= 0 || quote <= 0 ? 0 :
                (int)SPItemVM.GetProfitTypeFromDiff(TaleWorlds.Library.MathF.Round(cost), quote);

        // Only use the two visible bands and cargo pressure to authorize a
        // tracked town sale. Precision used by the reverse preview can veto it.
        internal static bool AuthorizeSale(TradingStance stance, int profit, int market, bool pressure)
        {
            if (profit <= 0) return false;
            if (market <= -2) return true;
            bool strong = profit >= 2;
            switch (stance)
            {
                case TradingStance.Selective:
                    return strong ? market < 0 || (market == 0 && pressure) : market < 0 && pressure;
                case TradingStance.Balanced:
                    return strong ? market <= 0 || (market == 1 && pressure) : market < 0 || (market == 0 && pressure);
                case TradingStance.Aggressive:
                    return strong ? market <= 1 || pressure : market <= 0 || (market == 1 && pressure);
                default:
                    return false;
            }
        }

        // A displayed percentage can estimate the ordinary resale quote.
        // Inside the neutral tooltip range only the category band is available.
        // Use its nearest boundary, never the hidden position within that band.
        internal static float VisibleReference(int bid, int ask, int band, int? discount, int? premium)
        {
            if (premium > 0) return bid * 100f / (100 + premium.Value);
            if (discount > 0 && discount < 100) return bid * 100f / (100 - discount.Value);
            if (band >= 2) return ask / 0.8f;
            if (band == 1) return ask / 0.95f;
            if (band < 0) return bid / 1.05f;
            return bid;
        }

        public float Reference(EquipmentElement element, int liveRow = 0, SimulatedTownMarketData? preview = null)
        {
            var market = preview ?? _context.Logic.MarketData;
            int? neutral = preview?.GetPrice(element, null!, false, null!);
            int bid = market.GetPrice(element, _context.Party, true, _context.Logic.OtherParty);
            int ask = market.GetPrice(element, _context.Party, false, _context.Logic.OtherParty);
            return VisibleReference(bid, ask, MerchantRow(element, liveRow, preview),
                _prices?.GetDiscount(element, neutral), _prices?.GetPremium(element, neutral));
        }

        public static bool AcceptBuy(int band, TradingStance stance, bool nearLimit) =>
            band >= (stance == TradingStance.Selective || (stance == TradingStance.Balanced && nearLimit) ? 2 : 1);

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
            int band = ProfitBand(cost, quote);
            return band >= (stance == TradingStance.Aggressive ? 1 : 2);
        }
    }
}
