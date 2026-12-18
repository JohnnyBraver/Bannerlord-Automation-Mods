using TaleWorlds.Core;
using TaleWorlds.CampaignSystem;

namespace TradeOptimizer
{
    internal static class TradeCandidatePolicy
    {
        // Tier 1 values owned goods only. It cannot normalize a village quote.
        internal static bool AllowsMarket(bool village, bool caravan, bool tier1, bool tier2) =>
            (!village && !caravan) || tier1 || tier2;

        internal static string? CaravanDraftBlock(bool manual, bool enabled, bool autoDraft, bool hasDraft)
        {
            if (manual) return null;
            if (!enabled || !autoDraft) return "Automatic caravan drafts disabled.";
            return hasDraft ? "Existing draft left unchanged." : null;
        }

        internal static bool VisibleProfit(float cost, int quote) =>
            cost > 0 && quote > cost && System.Math.Round(cost) > 0 && System.Math.Round(cost) < quote * 0.95f;

        private static readonly object CraftingMaterialLock = new object();
        private static HashSet<ItemObject>? CraftingMaterialItems;

        public static bool IsCommodityCandidate(ItemObject item)
        {
            return item != null && !item.IsUniqueItem && !item.NotMerchandise && (item.IsTradeGood || item.IsAnimal || item.IsMountable);
        }

        public static bool IsCraftingMaterial(ItemObject item)
        {
            if (item == null)
            {
                return false;
            }

            var materialItems = GetCraftingMaterialItems();
            return materialItems.Contains(item);
        }

        public static bool CanTradeByMode(
            ItemObject item,
            TradingMode foodMode,
            TradingMode livestockMode,
            TradingMode mountsMode,
            TradingMode craftingMaterialMode,
            bool isBuy)
        {
            if (!IsCommodityCandidate(item))
            {
                return false;
            }

            return CanTradeByMode(
                item.IsFood,
                item.IsAnimal && !item.IsMountable,
                item.IsMountable,
                IsCraftingMaterial(item),
                foodMode,
                livestockMode,
                mountsMode,
                craftingMaterialMode,
                isBuy);
        }

        public static bool CanTradeByMode(
            bool isFood,
            bool isLivestock,
            bool isMount,
            bool isCraftingMaterial,
            TradingMode foodMode,
            TradingMode livestockMode,
            TradingMode mountsMode,
            TradingMode craftingMaterialMode,
            bool isBuy)
        {
            var mode = TradingMode.BuyAndSell;
            if (isCraftingMaterial)
            {
                mode = craftingMaterialMode;
            }
            else if (isFood)
            {
                mode = foodMode;
            }
            else if (isLivestock)
            {
                mode = livestockMode;
            }
            else if (isMount)
            {
                mode = mountsMode;
            }

            if (mode == TradingMode.None)
            {
                return false;
            }

            if (isBuy)
            {
                return mode != TradingMode.SellOnly;
            }

            return mode != TradingMode.BuyOnly;
        }

        // ItemMenuVM tests the unrounded deviation first. A green tooltip can
        // display 20% after rounding, while an exact -20% has no percentage.
        internal static int? DisplayedPercent(int local, float others, int count, bool selling)
        {
            if (local <= 0 || count <= 0) return null;
            float average = (others + local) / count;
            float deviation = (local - average) / average;
            if (selling) return deviation > 0.30f ? (int)System.Math.Round(deviation * 100f) : 0;
            return deviation < -0.2f ? (int)System.Math.Round(-deviation * 100f) : 0;
        }

        internal static float ExpectedSale(float market, int premiumPercent) =>
            market + market * premiumPercent / 100f;

        // Marginal cost in denars for the next unit. For a held unit, use the
        // count left after releasing it, so the reverse decision has the same cost.
        internal static float SaturationCost(int resistance, int owned, float weight, float capacity)
        {
            if (resistance <= 0 || owned <= 0 || weight <= 0 || capacity <= 0) return 0;
            float share = System.Math.Min(1f, owned * weight / capacity);
            return resistance * share * weight / 10f;
        }

        // Unknown history and a mixed stack are both ineligible. Selling any
        // tracked prefix just to buy it back spends the spread on existing basis.
        internal static bool CanConvert(int? purchased) => purchased == 0;

        // One marginal price check for ordinary buys, sale conflicts and round trips.
        // A funded merchant swap instead checks the combined margin of both legs.
        internal static TradeBlockReason BuyPrice(int price, float reference, TradingStance stance,
            bool nearLimit, float factor, float goodLimit, int? band, int? discount,
            float saturation = 0)
        {
            if (price <= 0 || reference <= 0) return TradeBlockReason.PriceThreshold;
            if (band.HasValue)
            {
                if (!VanillaSignals.AcceptBuy(band.Value, stance, nearLimit))
                    return TradeBlockReason.PriceThreshold;
            }
            else
            {
                if ((stance == TradingStance.Balanced && nearLimit) && price > goodLimit)
                    return TradeBlockReason.CargoNearLimit;
                if (!PassesBuyPriceThreshold(price, reference, factor, discount))
                    return TradeBlockReason.PriceThreshold;
            }
            if (price >= reference) return TradeBlockReason.NoProfitExpected;
            return reference - price <= saturation ? TradeBlockReason.InventorySaturation : TradeBlockReason.None;
        }

        internal static bool SellPrice(Settings settings, bool tracked, int price, float reference,
            int? premium, bool strong = false)
        {
            if (!settings.VanillaIndicators)
                return PassesSellPriceThreshold(price, reference,
                    strong ? settings.GoodSellThreshold : settings.SellPriceThresholdFactor, strong ? null : premium);
            if (!tracked) return !strong && price > 0 && premium > 0;
            return VanillaSignals.AcceptSale(strong ? TradingStance.Balanced : settings.Stance, reference, price);
        }

        public static bool PassesBuyPriceThreshold(int currentPrice, float averagePrice, float buyPriceThresholdFactor,
            int? displayedDiscount = null)
        {
            if (displayedDiscount.HasValue && (displayedDiscount.Value > 0 || buyPriceThresholdFactor <= 0.80f))
                return displayedDiscount.Value >= 100 - (int)System.Math.Round(buyPriceThresholdFactor * 100f);
            return averagePrice > 0f && currentPrice <= averagePrice * buyPriceThresholdFactor;
        }

        internal static bool PassesSellPriceThreshold(int currentPrice, float referencePrice, float sellPriceThresholdFactor,
            int? displayedPremium = null)
        {
            if (currentPrice <= 0 || referencePrice <= 0f) return false;
            if (displayedPremium.HasValue && (displayedPremium.Value > 0 || sellPriceThresholdFactor >= 1.30f))
                return displayedPremium.Value >= (int)System.Math.Round(sellPriceThresholdFactor * 100f) - 100;
            // MCM can serialize 1.30 as 1.30000007. Keep exact threshold sales inclusive.
            return currentPrice >= (decimal)referencePrice * (decimal)sellPriceThresholdFactor;
        }

        internal static bool PrioritizeProfitableSale(TradingStance stance, int? purchased, int sold, float cost, int quote)
        {
            // The snapshot only supplies purchase history after Tier 1.
            return stance == TradingStance.Aggressive && purchased.GetValueOrDefault() > sold
                && cost > 0 && quote > cost;
        }

        private static HashSet<ItemObject> GetCraftingMaterialItems()
        {
            lock (CraftingMaterialLock)
            {
                if (CraftingMaterialItems != null)
                {
                    return CraftingMaterialItems;
                }

                var smithingModel = Campaign.Current?.Models?.SmithingModel;
                if (smithingModel == null)
                {
                    return new HashSet<ItemObject>();
                }

                var items = new HashSet<ItemObject>();
                foreach (CraftingMaterials material in Enum.GetValues(typeof(CraftingMaterials)))
                {
                    var item = smithingModel.GetCraftingMaterialItem(material);
                    if (item != null)
                    {
                        items.Add(item);
                    }
                }

                CraftingMaterialItems = items;
                return CraftingMaterialItems;
            }
        }
    }
}
