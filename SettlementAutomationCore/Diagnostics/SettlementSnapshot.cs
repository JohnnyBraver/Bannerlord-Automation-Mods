using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using SettlementAutomationCore.Helpers;
using SettlementAutomationCore.Transactions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using Logger = SettlementAutomationCore.Helpers.Logger;

namespace SettlementAutomationCore.Diagnostics
{
    internal static class SettlementSnapshot
    {
        private static readonly FieldInfo? MercenaryDataField = typeof(RecruitmentCampaignBehavior)
            .GetField("_townMercenaryData", BindingFlags.Instance | BindingFlags.NonPublic);

        [CommandLineFunctionality.CommandLineArgumentFunction("export_settlements", "settlement_automation")]
        public static string Export(List<string> args)
        {
            var campaign = Campaign.Current;
            if (campaign == null) return "Load a campaign before exporting settlement data.";

            var hero = Hero.MainHero;
            var party = MobileParty.MainParty;
            if (hero == null || party == null)
                return "Load a campaign before exporting settlement data.";

            var filter = new HashSet<string>(args, StringComparer.OrdinalIgnoreCase);
            var settlements = Settlement.All
                .Where(s => (s.IsTown || s.IsVillage || s.IsCastle) &&
                    (filter.Count == 0 || filter.Contains(s.StringId)))
                .OrderBy(s => s.StringId, StringComparer.Ordinal)
                .ToList();
            if (settlements.Count == 0)
                return "No matching settlement IDs. Usage: settlement_automation.export_settlements [settlement_id ...]";

            var rows = new List<object>();
            var errors = new List<object>();
            foreach (var settlement in settlements)
            {
                try
                {
                    rows.Add(CaptureSettlement(party, hero, settlement));
                }
                catch (Exception ex)
                {
                    errors.Add(new { settlementId = settlement.StringId, error = ex.Message });
                    Logger.WriteLog("SettlementAutomationCore", $"Settlement export failed at {settlement.StringId}: {ex}");
                }
            }

            try
            {
                var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                    "Mount and Blade II Bannerlord", "Configs", "SettlementAutomationCore", "Diagnostics");
                Directory.CreateDirectory(directory);
                var now = DateTime.UtcNow;
                var path = Path.Combine(directory, $"settlements-{now:yyyyMMdd-HHmmssfff}-{Guid.NewGuid():N}.json");
                using (var writer = File.CreateText(path))
                {
                    JsonSerializer.Create(new JsonSerializerSettings { Formatting = Formatting.Indented }).Serialize(writer, new
                    {
                        schemaVersion = 1,
                        capturedUtc = now,
                        coreVersion = typeof(SettlementSnapshot).Assembly.GetName().Version?.ToString(),
                        campaignDay = CampaignTime.Now.ToDays,
                        currentSettlementId = Settlement.CurrentSettlement?.StringId,
                        party = new
                        {
                            heroId = hero.StringId,
                            gold = hero.Gold,
                            tradeSkill = hero.GetSkillValue(DefaultSkills.Trade),
                            wage = party.TotalWage,
                            cargoCapacity = party.InventoryCapacity,
                            cargoWeight = InventoryHelper.GetRosterWeight(party.ItemRoster),
                            remainingAnimalSlots = HerdingCalculator.GetRemainingAnimalSlots(party),
                            troops = CaptureTroops(party.MemberRoster),
                            prisoners = CaptureTroops(party.PrisonRoster)
                        },
                        settlements = rows,
                        errors
                    });
                }

                return $"Exported {rows.Count} settlements ({errors.Count} errors): {path}";
            }
            catch (Exception ex)
            {
                Logger.WriteLog("SettlementAutomationCore", $"Could not write settlement export: {ex}");
                return $"Could not write settlement export: {ex.Message}";
            }
        }

        private static object CaptureSettlement(MobileParty party, Hero hero, Settlement settlement)
        {
            var town = settlement.Town;
            var garrison = town?.GarrisonParty;
            var recruitment = settlement.IsTown ? Campaign.Current.GetCampaignBehavior<RecruitmentCampaignBehavior>() : null;
            // GetMercenaryData creates a record on a miss. Read only existing records during an export.
            var mercenaries = town != null && recruitment != null &&
                MercenaryDataField?.GetValue(recruitment) is IDictionary existingMercenaries &&
                existingMercenaries.Contains(town) ? recruitment.GetMercenaryData(town) : null;
            return new
            {
                id = settlement.StringId,
                name = settlement.Name.ToString(),
                type = settlement.IsVillage ? "village" : settlement.IsCastle ? "castle" : "town",
                prosperity = settlement.IsTown ? town?.Prosperity : null,
                tradeBoundTownId = settlement.Village?.TradeBound?.StringId,
                ownerClanId = settlement.OwnerClan?.StringId,
                playerOwned = settlement.OwnerClan == Clan.PlayerClan,
                market = CaptureMarket(party, settlement),
                recruits = settlement.Notables.Where(n => n?.VolunteerTypes != null).Select(notable =>
                {
                    int maxSlot = Campaign.Current.Models.VolunteerModel.MaximumIndexHeroCanRecruitFromHero(hero, notable, -101);
                    return new
                    {
                        notableId = notable.StringId,
                        slots = notable.VolunteerTypes.Select((troop, slot) => new
                        {
                            slot,
                            troopId = troop?.StringId,
                            availableToPlayer = troop != null && slot <= maxSlot,
                            recruitmentCost = troop != null && slot <= maxSlot ? SubModule.GetRecruitmentCost(troop) : (int?)null
                        }).ToArray()
                    };
                }).ToArray(),
                mercenaries = mercenaries?.TroopType == null ? null : new
                {
                    troopId = mercenaries.TroopType.StringId,
                    count = mercenaries.Number,
                    recruitmentCost = SubModule.GetRecruitmentCost(mercenaries.TroopType)
                },
                garrison = garrison == null ? null : new
                {
                    capacity = garrison.Party.PartySizeLimit,
                    troops = CaptureTroops(garrison.MemberRoster)
                },
                prison = new { capacity = settlement.Party.PrisonerSizeLimit, troops = CaptureTroops(settlement.Party.PrisonRoster) },
                projects = town == null ? null : new
                {
                    boostGold = town.BoostBuildingProcess,
                    buildings = town.Buildings.Select(b => new
                    {
                        id = b.BuildingType.StringId,
                        level = b.CurrentLevel,
                        isDefault = b.IsCurrentlyDefault,
                        isMilitary = b.BuildingType.IsMilitaryProject
                    }).ToArray(),
                    queue = town.BuildingsInProgress?.Select(b => b.BuildingType.StringId).ToArray()
                }
            };
        }

        private static object? CaptureMarket(MobileParty party, Settlement settlement)
        {
            if (!settlement.IsTown && !settlement.IsVillage) return null;

            var vanillaMarket = settlement.IsVillage
                ? (IMarketData?)settlement.Village?.MarketData
                : settlement.Town?.MarketData;
            using var session = TradePricingSession.CreateSimulated(party, settlement);
            var marketStock = ReadStock(settlement.ItemRoster);
            var partyStock = ReadStock(party.ItemRoster);
            var boundTown = settlement.Village?.TradeBound;
            var referenceTown = settlement.Town ?? boundTown?.Town;
            var boundStock = boundTown != null
                ? ReadStock(boundTown.ItemRoster)
                : new Dictionary<EquipmentElement, int>();
            var settings = Settings.Instance;
            var mode = settings?.PlayerPricingMode ?? PlayerPricingMode.PerkBased;

            return new
            {
                merchantGold = InventoryHelper.GetSettlementTradeGold(settlement, 0),
                pricingMode = mode.ToString(),
                vanillaMarketAvailable = vanillaMarket != null,
                coreMarketAvailable = session != null,
                items = marketStock.Keys.Concat(partyStock.Keys).Concat(boundStock.Keys).Distinct()
                    .OrderBy(element => element.Item.StringId, StringComparer.Ordinal)
                    .ThenBy(element => element.ItemModifier?.StringId, StringComparer.Ordinal)
                    .Select(element =>
                    {
                        int? vanillaBuy = vanillaMarket?.GetPrice(element, party, false, settlement.Party);
                        int? vanillaSell = vanillaMarket?.GetPrice(element, party, true, settlement.Party);
                        int? coreBuy = session?.GetBuyPrice(element);
                        var reference = session == null ? null : PlayerMarketPricing.GetBuyReference(
                            session.Logic, element, mode, settlement.SettlementComponent);
                        var category = element.Item.GetItemCategory();
                        var categoryData = category == null ? null : referenceTown?.MarketData.GetCategoryData(category);
                        return new
                        {
                            itemId = element.Item.StringId,
                            modifierId = element.ItemModifier?.StringId,
                            categoryId = category?.StringId,
                            name = element.Item.Name.ToString(),
                            merchantStock = marketStock.TryGetValue(element, out int stock) ? stock : 0,
                            partyStock = partyStock.TryGetValue(element, out int held) ? held : 0,
                            vanillaBuy,
                            vanillaSell,
                            coreBuy,
                            coreSell = session?.GetSellPrice(element),
                            marketInputs = categoryData.HasValue ? new
                            {
                                townId = referenceTown?.Settlement.StringId,
                                supply = categoryData.Value.Supply,
                                demand = categoryData.Value.Demand,
                                stockValue = categoryData.Value.InStoreValue
                            } : null,
                            itemReference = reference,
                            itemPriceChecks = new
                            {
                                essential = CheckPrice(coreBuy, reference, settings?.EssentialPriceLimitMultiplier ?? Settings.DefaultEssentialPriceLimitMultiplier),
                                routine = CheckPrice(coreBuy, reference, settings?.RoutinePriceLimitMultiplier ?? Settings.DefaultRoutinePriceLimitMultiplier),
                                opportunistic = CheckPrice(coreBuy, reference, settings?.OpportunisticPriceLimitMultiplier ?? Settings.DefaultOpportunisticPriceLimitMultiplier)
                            }
                        };
                    }).ToArray()
            };
        }

        private static object CheckPrice(int? quote, MarketPriceReference? reference, float multiplier)
        {
            double? cap = reference?.GetVerifiedCap(multiplier);
            return new
            {
                cap,
                result = !quote.HasValue || quote.Value <= 0 ? "noQuote" :
                    !cap.HasValue ? "noReference" : quote.Value > cap.Value ? "aboveCap" : "withinCap"
            };
        }

        private static Dictionary<EquipmentElement, int> ReadStock(ItemRoster roster) =>
            roster.Where(entry => entry.EquipmentElement.Item != null && entry.Amount > 0)
                .GroupBy(entry => entry.EquipmentElement)
                .ToDictionary(group => group.Key, group => group.Sum(entry => entry.Amount));

        private static object[] CaptureTroops(TroopRoster roster) =>
            roster.GetTroopRoster().Where(entry => entry.Character != null && entry.Number > 0)
                .Select(entry => (object)new { troopId = entry.Character.StringId, count = entry.Number, wounded = entry.WoundedNumber })
                .ToArray();
    }
}
