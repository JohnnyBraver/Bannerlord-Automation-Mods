using System;
using SettlementAutomationCore.Transactions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.Settlements;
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
            // SPItemVM checks the encounter's settlement, not the merchant type.
            // Never synthesize a missing caravan comparison or reuse a cached one.
            if (logic?.OtherParty?.MobileParty?.IsCaravan == true)
            {
                if (refMode == PricingReferenceMode.AlwaysGlobal)
                    return MarketPriceQueries.GetTownBuyPriceAverage(eqElement) ?? 0f;
                var current = Settlement.CurrentSettlement;
                if (current == null || (!current.IsFortification && !current.IsVillage) || !HasTier2Perks())
                    return 0f;
                float average = logic.GetAveragePriceFactorItemCategory(eqElement.Item.ItemCategory);
                return average > 0 ? NeutralPrice(eqElement, average) : 0f;
            }
            if (refMode == PricingReferenceMode.AlwaysGlobal)
            {
                return GetWorldAveragePrice(eqElement);
            }
            // Tier 2 is independent of Tier 1. Separate cache entries allow a perk
            // acquired mid-day to take effect without revaluing ordinary fills.
            bool merchantPerk = HasTier2Perks();
            if (!merchantPerk && logic?.CurrentSettlementComponent is Village) return 0;
            return GetMarketReference(logic, eqElement, refMode, merchantPerk,
                () => merchantPerk ? MerchantReference(logic, eqElement) : GetLocalCategoryAveragePrice(logic, eqElement));
        }

        private static float MerchantReference(InventoryLogic? logic, EquipmentElement element)
        {
            // SPItemVM reads InventoryLogic's category mean excluding the local town.
            // Cloned sessions may lack that table or be opened outside a settlement.
            var settlement = logic?.CurrentSettlementComponent?.Settlement ?? Settlement.CurrentSettlement;
            var category = element.Item.ItemCategory;
            float factor = settlement == Settlement.CurrentSettlement
                ? logic?.GetAveragePriceFactorItemCategory(category) ?? -99f : -99f;
            if (factor <= 0)
            {
                // A village has no independent price table. Never infer its reference
                // from the penalized offer or query the bound town's item prices.
                if (settlement?.IsVillage == true) return 0;
                var town = settlement?.Town ?? MarketPriceQueries.GetReferenceTown(logic);
                if (town == null) return 0;
                float sum = 0;
                int count = 0;
                foreach (var other in Town.AllTowns)
                {
                    if (other == town) continue;
                    sum += other.MarketData.GetPriceFactor(category);
                    count++;
                }
                if (count == 0) return 0;
                factor = sum / count;
            }
            return NeutralPrice(element, factor);
        }

        private static float NeutralPrice(EquipmentElement element, float factor)
        {
            // Convert the factor to neutral buy denars without rounding each town's
            // quote (especially important for grain). Actual transfers use live prices.
            float penalty = Campaign.Current.Models.TradeItemPriceFactorModel.GetTradePenalty(
                element.Item, null, null, false, 0, 0, 0);
            return element.ItemValue * factor * (1f + penalty);
        }

        private static float GetMarketReference(InventoryLogic? logic, EquipmentElement element,
            PricingReferenceMode mode, bool merchantPerk, Func<float> calculate)
        {
            var campaign = Campaign.Current;
            // Cloned InventoryLogic instances used for planning can lack a direct
            // Settlement reference even though MarketPriceQueries can resolve the
            // trade-bound town (or nearest town). Use that same resolved market as
            // the cache key so re-entry pricing doesn't bypass the cache.
            var market = logic?.CurrentSettlementComponent?.Settlement
                ?? (merchantPerk ? Settlement.CurrentSettlement : null)
                ?? MarketPriceQueries.GetReferenceTown(logic)?.Settlement;
            if (campaign == null || (market == null && mode != PricingReferenceMode.AlwaysGlobal)) return calculate();

            // A second visit on the same campaign day should not revalue the market based on our own fills.
            return MarketReferences.GetOrAdd(campaign, (int)Math.Floor(CampaignTime.Now.ToDays),
                (market?.StringId ?? "", TradingEngine.GetTradeIdentityKey(element), mode, merchantPerk), calculate);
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
            if (logic?.CurrentSettlementComponent is Village) return 0;
            var town = MarketPriceQueries.GetReferenceTown(logic);
            if (town != null)
            {
                // TownHelpers compares this item to all towns, even inside the neutral
                // band where ItemMenuVM hides the percentage. The quote below is the
                // player's sell price and includes a different spread from a buy.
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
