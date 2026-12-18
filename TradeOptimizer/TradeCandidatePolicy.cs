using TaleWorlds.Core;
using TaleWorlds.CampaignSystem;

namespace TradeOptimizer
{
    internal static class TradeCandidatePolicy
    {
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

        public static bool PassesBuyPriceThreshold(int currentPrice, float averagePrice, float buyPriceThresholdFactor)
        {
            return averagePrice > 0f && currentPrice <= averagePrice * buyPriceThresholdFactor;
        }

        internal static bool PassesSellPriceThreshold(int currentPrice, float referencePrice, float sellPriceThresholdFactor)
        {
            return referencePrice > 0f && currentPrice >= referencePrice * sellPriceThresholdFactor;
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
