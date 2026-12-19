using System;
using System.Linq;
using System.Reflection;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

using TaleWorlds.CampaignSystem.CharacterDevelopment;

namespace SettlementAutomationCore.Transactions
{
    public static class MarketPriceQueries
    {
        // DefaultPerks belongs to the active campaign. A save reload can replace
        // perk identities without unloading this assembly. Never retain them or
        // latch an early lookup failure across calls.
        public static bool HasTier1Perks(Action<string>? log = null) => HasTradePerk(1, log);

        public static bool HasTier2Perks(Action<string>? log = null) => HasTradePerk(2, log);

        private static bool HasTradePerk(int tier, Action<string>? log)
        {
            try
            {
                var hero = Hero.MainHero;
                if (hero == null) return false;
                var first = tier == 1 ? DefaultPerks.Trade.Appraiser : DefaultPerks.Trade.CaravanMaster;
                var second = tier == 1 ? DefaultPerks.Trade.WholeSeller : DefaultPerks.Trade.MarketDealer;
                return (first != null && hero.GetPerkValue(first)) ||
                       (second != null && hero.GetPerkValue(second));
            }
            catch (Exception ex)
            {
                log?.Invoke($"[Trade perk lookup] Tier {tier} unavailable, will retry: {ex.Message}");
                return false;
            }
        }

        public static float? GetTownBuyPriceAverage(EquipmentElement element)
        {
            if (element.Item == null) return null;
            var towns = Town.AllTowns;
            if (towns == null || towns.Count == 0) return null;

            float sum = 0f;
            int count = 0;
            foreach (var town in towns)
            {
                if (town == null) continue;
                sum += town.GetItemPrice(element, null, false);
                count++;
            }

            return count > 0 ? sum / count : (float?)null;
        }

        public static Town? GetReferenceTown(InventoryLogic? logic)
        {
            var town = logic?.CurrentSettlementComponent as Town;
            if (town == null)
            {
                var village = logic?.CurrentSettlementComponent as Village;
                if (village != null && village.TradeBound != null)
                {
                    town = village.TradeBound.Town;
                }
            }
            if (town == null && MobileParty.MainParty != null)
            {
                var mainParty = MobileParty.MainParty;
                var nearestTownSettlement = Settlement.All
                    .Where(s => s.IsTown)
                    .OrderBy(s => s.GetPosition2D.DistanceSquared(mainParty.GetPosition2D))
                    .FirstOrDefault();
                town = nearestTownSettlement?.Town;
            }

            return town;
        }

        public static float GetTownPriceDeviation(Town town, EquipmentElement element)
        {
            return global::Helpers.TownHelpers.CalculatePriceDeviationRatio(town, element);
        }

        // A missing record is a known zero. Missing game internals mean unknown.
        public static bool TryGetPurchaseHistory(ItemRosterElement stack, out int purchased,
            out float average, Action<string>? log = null)
        {
            purchased = 0;
            average = 0;
            if (stack.EquipmentElement.ItemModifier != null || stack.EquipmentElement.Item == null)
                return false;
            try
            {
                var behavior = Campaign.Current?.CampaignBehaviorManager?.GetBehaviors<CampaignBehaviorBase>()
                    ?.FirstOrDefault(b => b.GetType().FullName == "TaleWorlds.CampaignSystem.CampaignBehaviors.TradeSkillCampaignBehavior");
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var field = behavior?.GetType().GetField("ItemsTradeData", flags);
                if (!(field?.GetValue(behavior) is System.Collections.IDictionary ledger)) return false;
                var record = ledger[stack.EquipmentElement.Item];
                if (record == null) return true;
                var type = record.GetType();
                if (!(type.GetField("NumItemsPurchased", flags)?.GetValue(record) is int count)
                    || !(type.GetField("AveragePrice", flags)?.GetValue(record) is float price)
                    || count < 0 || !(price >= 0) || float.IsInfinity(price)) return false;
                purchased = count;
                average = count > 0 ? price : 0;
                return true;
            }
            catch (Exception ex)
            {
                log?.Invoke($"[Purchase history unavailable] {ex.Message}");
                return false;
            }
        }

        public static float GetTrackedAveragePrice(ItemRosterElement rosterElement, Action<string>? log = null) =>
            TryGetPurchaseHistory(rosterElement, out _, out float average, log) ? average : 0f;
    }
}
