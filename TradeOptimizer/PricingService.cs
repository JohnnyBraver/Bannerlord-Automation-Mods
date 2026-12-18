using System;
using SettlementAutomationCore.Transactions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.Core;

namespace TradeOptimizer
{
    public static class PricingService
    {
        private static readonly MarketReferenceCache MarketReferences = new MarketReferenceCache();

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
                return GetMarketReference(logic, eqElement, refMode, isSelling, () =>
                {
                    var reference = isSelling
                        ? PlayerMarketPricing.GetSellReference(logic, eqElement, PlayerPricingMode.PerkBased)
                        : PlayerMarketPricing.GetBuyReference(logic, eqElement, PlayerPricingMode.PerkBased);
                    double bound = (isSelling ? reference?.Maximum : reference?.Minimum) ?? 0;
                    return bound > 0 && bound <= float.MaxValue ? (float)bound : 0f;
                });
            }

            // PerkBased Pricing Reference Fallback
            bool hasTier1 = HasTier1Perks();
            bool hasTier2 = HasTier2Perks();

            if (hasTier1 && hasTier2)
            {
                return GetWorldAveragePrice(eqElement);
            }
            // Legacy local pricing uses the same sell-side benchmark for buys and sells.
            return GetMarketReference(logic, eqElement, PricingReferenceMode.PerkBased, true,
                () => GetLocalCategoryAveragePrice(logic, eqElement));
        }

        private static float GetMarketReference(InventoryLogic? logic, EquipmentElement element,
            PricingReferenceMode mode, bool isSelling, Func<float> calculate)
        {
            var campaign = Campaign.Current;
            // Cloned InventoryLogic instances used for planning can lack a direct
            // Settlement reference even though MarketPriceQueries can resolve the
            // trade-bound town (or nearest town). Use that same resolved market as
            // the cache key so re-entry pricing doesn't bypass the cache.
            var market = logic?.CurrentSettlementComponent?.Settlement
                ?? MarketPriceQueries.GetReferenceTown(logic)?.Settlement;
            if (campaign == null || (market == null && mode != PricingReferenceMode.AlwaysGlobal)) return calculate();

            // A second visit on the same campaign day should not revalue the market based on our own fills.
            return MarketReferences.GetOrAdd(campaign, (int)Math.Floor(CampaignTime.Now.ToDays),
                (market?.StringId ?? "", TradingEngine.GetTradeIdentityKey(element), mode, isSelling), calculate);
        }

        public static void ClearCache() => MarketReferences.Clear();

        public static float GetWorldAveragePrice(EquipmentElement equipmentElement)
        {
            if (equipmentElement.Item == null) return 0f;
            return GetMarketReference(null, equipmentElement, PricingReferenceMode.AlwaysGlobal, false,
                () => MarketPriceQueries.GetTownBuyPriceAverage(equipmentElement) ?? equipmentElement.Item.Value);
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
