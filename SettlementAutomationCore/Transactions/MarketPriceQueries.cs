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
        private static PerkObject? _appraiserPerk;
        private static PerkObject? _wholeSellerPerk;
        private static PerkObject? _caravanMasterPerk;
        private static PerkObject? _marketDealerPerk;
        private static bool _perksInitialized;

        private static void InitializePerks(Action<string>? log)
        {
            if (_perksInitialized) return;
            try
            {
                _appraiserPerk = DefaultPerks.Trade.Appraiser;
                _wholeSellerPerk = DefaultPerks.Trade.WholeSeller;
                _caravanMasterPerk = DefaultPerks.Trade.CaravanMaster;
                _marketDealerPerk = DefaultPerks.Trade.MarketDealer;
            }
            catch
            {
                try
                {
                    var defaultPerksType = typeof(PerkObject).Assembly.GetType("TaleWorlds.CampaignSystem.CharacterDevelopment.DefaultPerks");
                    var tradeType = defaultPerksType?.GetNestedType("Trade", BindingFlags.Public | BindingFlags.NonPublic);
                    if (tradeType != null)
                    {
                        _appraiserPerk = tradeType.GetProperty("Appraiser", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as PerkObject;
                        _wholeSellerPerk = tradeType.GetProperty("WholeSeller", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as PerkObject;
                        _caravanMasterPerk = tradeType.GetProperty("CaravanMaster", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as PerkObject;
                        _marketDealerPerk = tradeType.GetProperty("MarketDealer", BindingFlags.Public | BindingFlags.Static)?.GetValue(null) as PerkObject;
                    }
                }
                catch (Exception ex)
                {
                    log?.Invoke($"[Perk Initialization Error] {ex.Message}");
                }
            }
            _perksInitialized = true;
        }

        public static bool HasTier1Perks(Action<string>? log = null)
        {
            if (Hero.MainHero == null) return false;
            InitializePerks(log);
            return (_appraiserPerk != null && Hero.MainHero.GetPerkValue(_appraiserPerk)) ||
                   (_wholeSellerPerk != null && Hero.MainHero.GetPerkValue(_wholeSellerPerk));
        }

        public static bool HasTier2Perks(Action<string>? log = null)
        {
            if (Hero.MainHero == null) return false;
            InitializePerks(log);
            return (_caravanMasterPerk != null && Hero.MainHero.GetPerkValue(_caravanMasterPerk)) ||
                   (_marketDealerPerk != null && Hero.MainHero.GetPerkValue(_marketDealerPerk));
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

        public static float GetTrackedAveragePrice(ItemRosterElement rosterElement, Action<string>? log = null)
        {
            try
            {
                var behavior = Campaign.Current?.CampaignBehaviorManager?.GetBehaviors<CampaignBehaviorBase>()
                    ?.FirstOrDefault(b => b.GetType().FullName == "TaleWorlds.CampaignSystem.CampaignBehaviors.TradeSkillCampaignBehavior");
                if (behavior != null)
                {
                    var method = behavior.GetType().GetMethod("GetAveragePriceForItem", BindingFlags.Public | BindingFlags.Instance);
                    if (method != null)
                    {
                        return (int)method.Invoke(behavior, new object[] { rosterElement });
                    }
                }
            }
            catch (Exception ex)
            {
                log?.Invoke($"[Average Price Check Error] {ex.Message}");
            }
            return 0f;
        }
    }
}
