using System;
using SettlementAutomationCore.Transactions;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.Core;

namespace TradeOptimizer
{
    public static class PricingService
    {
        public static bool HasTier1Perks() => MarketPriceQueries.HasTier1Perks(TradingEngine.WriteLog);

        public static bool HasTier2Perks() => MarketPriceQueries.HasTier2Perks(TradingEngine.WriteLog);

        public static float GetReferencePrice(
            InventoryLogic? logic,
            EquipmentElement eqElement,
            ItemRosterElement? rosterElement,
            float costBasis,
            bool isSelling)
        {
            var settings = Settings.Instance;
            if (settings == null) return eqElement.Item.Value;

            bool useCostBasis = false;
            if (isSelling)
            {
                var costBasisMode = settings.CostBasis;
                if (costBasisMode == CostBasisMode.Always)
                {
                    useCostBasis = true;
                }
                else if (costBasisMode == CostBasisMode.PerkBased)
                {
                    useCostBasis = HasTier1Perks();
                }
            }

            if (useCostBasis)
            {
                if (rosterElement.HasValue)
                {
                    float trackedPrice = GetTrackedAveragePrice(rosterElement.Value);
                    if (trackedPrice > 0f)
                    {
                        return trackedPrice;
                    }
                }
                if (costBasis > 0f)
                {
                    return costBasis;
                }
            }

            var refMode = settings.PricingReference;
            if (refMode == PricingReferenceMode.AlwaysGlobal)
            {
                return GetWorldAveragePrice(eqElement);
            }
            if (refMode == PricingReferenceMode.AlwaysLocal)
            {
                if (logic == null) return 0f;
                var reference = isSelling
                    ? PlayerMarketPricing.GetSellReference(logic, eqElement, PlayerPricingMode.PerkBased)
                    : PlayerMarketPricing.GetBuyReference(logic, eqElement, PlayerPricingMode.PerkBased);
                double bound = (isSelling ? reference?.Maximum : reference?.Minimum) ?? 0;
                return bound > 0 && bound <= float.MaxValue ? (float)bound : 0f;
            }

            // PerkBased Pricing Reference Fallback
            bool hasTier1 = HasTier1Perks();
            bool hasTier2 = HasTier2Perks();

            if (hasTier1 && hasTier2)
            {
                return GetWorldAveragePrice(eqElement);
            }
            return GetLocalCategoryAveragePrice(logic, eqElement);
        }

        private static readonly System.Collections.Generic.Dictionary<string, float> WorldAveragePriceCache =
            new System.Collections.Generic.Dictionary<string, float>(StringComparer.Ordinal);
        private static readonly object CacheLock = new object();

        public static void ClearCache()
        {
            lock (CacheLock)
            {
                WorldAveragePriceCache.Clear();
            }
        }

        public static float GetWorldAveragePrice(EquipmentElement equipmentElement)
        {
            if (equipmentElement.Item == null) return 0f;
            string key = $"{equipmentElement.Item.StringId}::{equipmentElement.ItemModifier?.StringId ?? ""}";

            lock (CacheLock)
            {
                if (WorldAveragePriceCache.TryGetValue(key, out float cached))
                {
                    return cached;
                }
            }

            float? result = MarketPriceQueries.GetTownBuyPriceAverage(equipmentElement);
            if (!result.HasValue) return equipmentElement.Item.Value;

            lock (CacheLock)
            {
                WorldAveragePriceCache[key] = result.Value;
            }
            return result.Value;
        }

        public static float GetLocalCategoryAveragePrice(InventoryLogic? logic, EquipmentElement eqElement)
        {
            var town = MarketPriceQueries.GetReferenceTown(logic);
            if (town != null)
            {
                float deviationRatio = MarketPriceQueries.GetTownPriceDeviation(town, eqElement);
                int currentItemPrice = logic != null ? logic.GetItemPrice(eqElement, false) : 0;
                if (currentItemPrice > 0 && Math.Abs(1f + deviationRatio) > 0.01f)
                {
                    return currentItemPrice / (1f + deviationRatio);
                }
            }
            return eqElement.Item.Value;
        }

        public static float GetTrackedAveragePrice(ItemRosterElement rosterElement) =>
            MarketPriceQueries.GetTrackedAveragePrice(rosterElement, TradingEngine.WriteLog);
    }
}
