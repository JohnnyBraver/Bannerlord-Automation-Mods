using System;
using System.Collections.Generic;
using System.Reflection;
using SettlementAutomationCore;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.ViewModelCollection.Inventory;
using TaleWorlds.Core;

namespace TradeOptimizer
{
    internal static class InventoryVMExtensions
    {
        private static readonly FieldInfo? InventoryLogicField = typeof(SPInventoryVM)
            .GetField("_inventoryLogic", BindingFlags.Instance | BindingFlags.NonPublic);

        internal static InventoryLogic? GetInventoryLogic(this SPInventoryVM vm)
        {
            if (vm == null) return null;
            return InventoryLogicField?.GetValue(vm) as InventoryLogic;
        }
    }

    internal sealed class TradedItemInfo
    {
        public string Name { get; set; } = "";
        public int Count { get; set; }
        public int Gold { get; set; }
        public float MarketPrice { get; set; }
    }

    internal sealed class TradeTransactionReport
    {
        public List<TradedItemInfo> SoldItems { get; } = new List<TradedItemInfo>();
        public List<TradedItemInfo> BoughtItems { get; } = new List<TradedItemInfo>();
        public HashSet<string> SoldNormalItems { get; } = new HashSet<string>();
        public List<(EquipmentElement EqElement, int Amount)> ArbitrageSlaughters { get; } = new List<(EquipmentElement, int)>();
    }

    internal static class TradingEngine
    {
        internal static void WriteLog(string message)
        {
            SettlementAutomationCore.Helpers.Logger.WriteLog("TradeOptimizer", message);
        }

        internal static TradePlan PlanOptimization(
            SPInventoryVM vm,
            bool isSellPhase,
            bool isBuyPhase,
            TradeContext tradeContext,
            HashSet<string>? excludedItems = null,
            bool? applyTransfers = null, bool automatic = false, bool staged = false)
        {
            if (tradeContext == null) throw new ArgumentNullException(nameof(tradeContext));

            var settings = Settings.Instance;
            var plan = new TradePlan();
            if (vm == null || settings == null)
            {
                return plan;
            }

            var request = new TradePlanningRequest(
                vm,
                isSellPhase,
                isBuyPhase,
                tradeContext,
                settings,
                excludedItems,
                applyTransfers ?? !settings.SimulationMode, automatic, staged);

            return new TradePlanner().CreatePlan(request);
        }

        internal static string GetTradeIdentityKey(EquipmentElement equipmentElement)
        {
            string itemId = equipmentElement.Item?.StringId ?? string.Empty;
            string modifierId = equipmentElement.ItemModifier?.StringId ?? string.Empty;
            return $"{itemId}::{modifierId}";
        }
    }
}
