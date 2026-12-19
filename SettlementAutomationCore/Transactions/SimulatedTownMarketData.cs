using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace SettlementAutomationCore.Transactions
{
    public sealed class SimulatedTownMarketData : IMarketData
    {
        private readonly TownMarketData _source;
        private readonly Dictionary<ItemCategory, ItemData> _stockChanges = new Dictionary<ItemCategory, ItemData>();
        private bool _stockCleared;

        public SimulatedTownMarketData(TownMarketData source)
        {
            _source = source;
        }

        // Fork the affected category at the current draft stock, without firing
        // roster events or adding an undo entry to InventoryLogic.
        public static SimulatedTownMarketData? PreviewTransfer(IMarketData market, EquipmentElement element, int townDelta)
        {
            var draft = market as SimulatedTownMarketData;
            var source = draft?._source ?? market as TownMarketData;
            if (source == null) return null;
            var preview = new SimulatedTownMarketData(source);
            var category = element.Item.GetItemCategory();
            if (draft != null) preview._stockChanges[category] = draft.GetCategoryData(category);
            preview.OnRosterUpdated(new ItemRosterElement(element, 1), townDelta);
            return preview;
        }

        internal ItemData GetCategoryData(ItemCategory category)
        {
            if (_stockChanges.TryGetValue(category, out var data)) return data;

            data = _source.GetCategoryData(category);
            return _stockCleared ? new ItemData(data.Supply, data.Demand, 0, 0) : data;
        }

        public void OnRosterUpdated(ItemRosterElement entry, int count)
        {
            var item = entry.EquipmentElement.Item;
            if (item == null)
            {
                _stockCleared = true;
                _stockChanges.Clear();
                return;
            }

            // Mirror TownMarketData.OnTownInventoryUpdated on the cloned roster only.
            var category = item.GetItemCategory();
            _stockChanges[category] = GetCategoryData(category).Add(new ItemData(0, 0, count, count * item.Value));
        }

        // Match TownMarketData.GetPriceFactor after draft transfers.
        public float GetPriceFactor(ItemCategory category)
        {
            var data = GetCategoryData(category);
            return Campaign.Current.Models.TradeItemPriceFactorModel.GetBasePriceFactor(
                category, data.InStoreValue, data.Supply, data.Demand, false, 0);
        }

        public int GetPrice(ItemObject item, MobileParty tradingParty, bool isSelling, PartyBase merchantParty) =>
            GetPrice(new EquipmentElement(item), tradingParty, isSelling, merchantParty);

        public int GetPrice(EquipmentElement element, MobileParty tradingParty, bool isSelling, PartyBase merchantParty)
        {
            var data = GetCategoryData(element.Item.GetItemCategory());
            return Campaign.Current.Models.TradeItemPriceFactorModel.GetPrice(
                element, tradingParty, merchantParty, isSelling, data.InStoreValue, data.Supply, data.Demand);
        }
    }
}
