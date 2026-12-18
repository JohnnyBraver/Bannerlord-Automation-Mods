using TaleWorlds.Core;
using TaleWorlds.CampaignSystem;

namespace TradeOptimizer
{
    internal static class TradeCandidatePolicy
    {
        // Tier 1 values owned goods only. It cannot normalize a village quote.
        internal static bool AllowsMarket(bool village, bool caravan, bool tier1, bool tier2, PricingReferenceMode pricing) =>
            (!village && !caravan) || tier1 || tier2 || pricing == PricingReferenceMode.AlwaysGlobal;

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
