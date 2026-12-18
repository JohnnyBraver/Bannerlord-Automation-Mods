using TaleWorlds.CampaignSystem.ViewModelCollection.Inventory;
using Bannerlord.UIExtenderEx.Attributes;
using Bannerlord.UIExtenderEx.ViewModels;

namespace TradeOptimizer
{
    [ViewModelMixin("RefreshValues")]
    public class SPInventoryVMMixin : BaseViewModelMixin<SPInventoryVM>
    {
        private readonly SPInventoryVM _inventory;

        public SPInventoryVMMixin(SPInventoryVM vm) : base(vm) => _inventory = vm;

        [DataSourceMethod]
        public void ExecuteAutoTrade()
        {
            TradingPatches.ManualTrigger(_inventory);
        }
    }
}
