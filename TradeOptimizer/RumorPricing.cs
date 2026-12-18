using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace TradeOptimizer
{
    internal static class RumorPricing
    {
        // Mirror ItemMenuVM.SetMerchandiseComponentTooltip. A cheaper remote
        // purchase hides the resale line, even when both quotes would qualify.
        internal static double VisibleWeight(int buy, int sell, int localBuy, int localSell, double days)
        {
            if (days <= 0 || buy < 0.9f * localSell || sell <= 1.1f * localBuy) return 0;
            return Math.Max(0.5, Math.Min(1, Math.Floor(days) / 5));
        }

        internal static float Blend(float reference, double weightedSum, double weights, int percent)
        {
            if (percent <= 0 || weights <= 0) return reference;
            return (float)(reference + (weightedSum / weights - reference) * Math.Min(100, percent) / 100);
        }

        // Capture visible reports once before a simulated sale changes local quotes.
        // Only the ranking of already eligible purchases uses these estimates.
        internal static Dictionary<ItemObject, float> Capture(InventoryLogic? logic, IEnumerable<TradeMarketStack> stacks)
        {
            var estimates = new Dictionary<ItemObject, float>();
            var settings = Settings.Instance;
            var campaign = Campaign.Current;
            if (settings == null || settings.RumorWeightPercent <= 0 ||
                settings.PricingReference != PricingReferenceMode.PerkBased || PricingService.HasTier2Perks() ||
                campaign?.GameMode != CampaignGameMode.Campaign || logic?.MarketData == null ||
                logic.OtherParty?.MobileParty?.IsCaravan == true || logic.CurrentSettlementComponent is Village ||
                MobileParty.MainParty == null) return estimates;
            var behavior = campaign.GetCampaignBehavior<ITradeRumorCampaignBehavior>();
            if (behavior == null) return estimates;
            var local = logic.CurrentSettlementComponent?.Settlement ?? Settlement.CurrentSettlement;
            var reports = behavior.TradeRumors.Where(r => r.Settlement != local).ToLookup(r => r.ItemCategory);
            foreach (var stack in stacks)
            {
                var item = stack.Item;
                if (!reports.Contains(item) || stack.EquipmentElement.ItemModifier != null ||
                    global::Helpers.InventoryScreenHelper.GetInventoryItemTypeOfItem(item) !=
                    global::Helpers.InventoryScreenHelper.InventoryItemType.Goods) continue;
                int buy = logic.MarketData.GetPrice(item, MobileParty.MainParty, false, logic.OtherParty);
                int sell = logic.MarketData.GetPrice(item, MobileParty.MainParty, true, logic.OtherParty);
                double sum = 0, weights = 0;
                foreach (var r in reports[item])
                {
                    double weight = VisibleWeight(r.BuyPrice, r.SellPrice, buy, sell, r.RumorEndTime.RemainingDaysFromNow);
                    sum += weight * r.SellPrice;
                    weights += weight;
                }
                if (weights <= 0) continue;
                float value = Blend(stack.BuyReferencePrice, sum, weights, settings.RumorWeightPercent);
                estimates[item] = value;
                TradingEngine.WriteLog($"[Rumors] {stack.Name}: ranking {value:F2}d, market {stack.BuyReferencePrice:F2}d, weight {settings.RumorWeightPercent}%");
            }
            return estimates;
        }
    }
}
