using System;
using System.Linq;
using System.Reflection;
using SettlementAutomationCore.Transactions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Localization;

namespace SettlementAutomationCore.Helpers
{
    public class AutomationInventoryListener : InventoryListener
    {
        private readonly Settlement _settlement;
        private int _initialGold;
        private int _gold;

        public AutomationInventoryListener(Settlement settlement)
        {
            _settlement = settlement;
            _initialGold = InventoryHelper.GetSettlementTradeGold(settlement, 50000);
            _gold = _initialGold;
        }

        public override int GetGold()
        {
            return _gold;
        }

        public override TextObject GetTraderName()
        {
            return _settlement.Name;
        }

        public override void SetGold(int gold)
        {
            _gold = InventoryHelper.ApplySettlementTradeGold(_settlement, _gold, gold);
        }

        public override PartyBase GetOppositeParty()
        {
            return _settlement.Party;
        }

        public override void OnTransaction()
        {
        }
    }

    public static class InventoryHelper
    {
        public static IMarketData? GetMarketData(Settlement settlement)
        {
            if (settlement.IsTown) return settlement.Town?.MarketData;
            if (settlement.IsVillage) return (settlement.Village?.TradeBound ?? settlement.Village?.Bound)?.Town?.MarketData;
            return null;
        }

        internal static int ApplySettlementTradeGold(Settlement settlement, int currentGold, int nextGold)
        {
            return ApplyTradeGoldDelta(currentGold, nextGold, delta => settlement?.SettlementComponent?.ChangeGold(delta));
        }

        internal static int ApplyTradeGoldDelta(int currentGold, int nextGold, Action<int>? applyDelta)
        {
            int delta = nextGold - currentGold;
            if (delta != 0)
            {
                applyDelta?.Invoke(delta);
            }

            return nextGold;
        }

        internal static int GetSettlementTradeGold(Settlement settlement, int fallbackGold)
        {
            var component = settlement?.SettlementComponent;
            if (component != null)
            {
                return component.Gold;
            }

            return settlement?.Town?.Gold
                ?? settlement?.Village?.TradeBound?.Town?.Gold
                ?? settlement?.Village?.Bound?.Town?.Gold
                ?? fallbackGold;
        }

        public static InventoryLogic? CreateAndInitInventoryLogic(MobileParty party, Settlement settlement, bool useClones = false)
        {
            if (settlement == null || party == null || Hero.MainHero == null) return null;
            try
            {
                var logic = new InventoryLogic(party, Hero.MainHero.CharacterObject, settlement.Party);

                // TransactionDebt's setter always invokes TotalAmountChange. When no SPInventoryVM is
                // attached (automation path), this delegate is null → NullReferenceException inside
                // AddTransferCommand, silently swallowed, leaving TransactionDebt = 0 permanently.
                // That means DoneLogic hands over 0 gold and sees 0 profit for XP calculations.
                logic.TotalAmountChange = _ => { };

                var initMethod = typeof(InventoryLogic).GetMethods()
                    .FirstOrDefault(m => m.Name == "Initialize" && m.GetParameters().Length == 13);

                if (initMethod == null)
                {
                    Logger.WriteLog("SettlementAutomationCore", "ERROR: Could not find InventoryLogic.Initialize with 13 parameters. Signatures might have changed!");
                    return null;
                }

                var categoryTypeEnum = typeof(InventoryLogic).Assembly.GetType("Helpers.InventoryScreenHelper+InventoryCategoryType");
                var modeEnum = typeof(InventoryLogic).Assembly.GetType("Helpers.InventoryScreenHelper+InventoryMode");
                if (categoryTypeEnum == null || modeEnum == null)
                {
                    Logger.WriteLog("SettlementAutomationCore", "ERROR: Could not find InventoryCategoryType or InventoryMode enum type via reflection.");
                    return null;
                }

                var categoryTypeAll = Enum.Parse(categoryTypeEnum, "All");
                var modeTrade = Enum.Parse(modeEnum, "Trade");

                var leftRoster = useClones ? new TaleWorlds.CampaignSystem.Roster.ItemRoster(settlement.ItemRoster) : settlement.ItemRoster;
                var rightRoster = useClones ? new TaleWorlds.CampaignSystem.Roster.ItemRoster(party.ItemRoster) : party.ItemRoster;
                var marketData = GetMarketData(settlement);
                if (useClones && settlement.IsTown && marketData is TownMarketData townMarketData)
                {
                    var simulatedMarket = new SimulatedTownMarketData(townMarketData);
                    leftRoster.RosterUpdatedEvent += simulatedMarket.OnRosterUpdated;
                    marketData = simulatedMarket;
                }

                initMethod.Invoke(logic, new object[] {
                    leftRoster,
                    rightRoster,
                    party.MemberRoster,
                    true, // isTrading
                    false, // isSpecialActionsPermitted
                    Hero.MainHero.CharacterObject,
                    categoryTypeAll,
                    marketData!,
                    false, // useBasePrices
                    modeTrade,
                    settlement.Name,
                    null!, // leftMemberRoster
                    null! // otherSideCapacityData
                });

                // IMPORTANT: Set our custom listener AFTER Initialize() to prevent it from being
                // overwritten by Initialize()'s internal 'InventoryListener = new FakeInventoryListener()' call.
                // This ensures gold and XP are properly tracked and applied on DoneLogic().
                var listener = new AutomationInventoryListener(settlement);
                var listenerProp = typeof(InventoryLogic).GetProperty("InventoryListener", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                listenerProp?.SetValue(logic, listener);

                return logic;
            }
            catch (Exception ex)
            {
                Logger.WriteLog("SettlementAutomationCore", $"ERROR in CreateAndInitInventoryLogic: {ex}");
                return null;
            }
        }

        public static float GetRosterWeight(TaleWorlds.CampaignSystem.Roster.ItemRoster? roster)
        {
            if (roster == null) return 0f;
            float weight = 0f;
            for (int i = 0; i < roster.Count; i++)
            {
                var element = roster.GetElementCopyAtIndex(i);
                if (element.EquipmentElement.Item != null)
                {
                    var item = element.EquipmentElement.Item;
                    if (item.IsAnimal || item.IsMountable)
                    {
                        continue;
                    }
                    weight += item.Weight * element.Amount;
                }
            }
            return weight;
        }
    }
}
