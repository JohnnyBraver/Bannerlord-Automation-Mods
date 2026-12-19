using System.Collections.Generic;
using MCM.Abstractions.Attributes;
using MCM.Abstractions.Attributes.v2;
using MCM.Abstractions.Base.Global;
using MCM.Common;

namespace TradeOptimizer
{
    internal enum PricingReferenceMode
    {
        PerkBased,
        AlwaysGlobal
    }

    public enum TradingStance
    {
        Balanced,
        Selective,
        Aggressive
    }

    public class TradingStanceOption
    {
        private readonly string _name;
        public TradingStance Value { get; }
        internal TradingStanceOption(string name, TradingStance value) { _name = name; Value = value; }
        public override string ToString() => _name;
    }

    public enum LootHandlingMode
    {
        Liquidate,
        ConvertToTradeXp,
        Profit
    }

    public class LootHandlingModeOption
    {
        private readonly string _name;
        public LootHandlingMode Value { get; }
        internal LootHandlingModeOption(string name, LootHandlingMode value) { _name = name; Value = value; }
        public override string ToString() => _name;
    }

    public enum TradingMode
    {
        None,
        SellOnly,
        BuyOnly,
        BuyAndSell
    }

    public class TradingModeOption
    {
        private readonly string _name;
        public TradingMode Value { get; }
        internal TradingModeOption(string name, TradingMode value) { _name = name; Value = value; }
        public override string ToString() => _name;
    }


    public enum BuyCapMode
    {
        PerVisit,
        Inventory
    }

    public class BuyCapModeOption
    {
        private readonly string _name;
        public BuyCapMode Value { get; }
        internal BuyCapModeOption(string name, BuyCapMode value) { _name = name; Value = value; }
        public override string ToString() => _name;
    }
    public enum TradeReportDetailMode
    {
        TopTradeGoods,
        Full
    }

    public class TradeReportDetailModeOption
    {
        private readonly string _name;
        public TradeReportDetailMode Value { get; }
        internal TradeReportDetailModeOption(string name, TradeReportDetailMode value) { _name = name; Value = value; }
        public override string ToString() => _name;
    }

    public enum TradeReportSortMode
    {
        Amount,
        MarketValue,
        PaidPrice
    }

    public class TradeReportSortModeOption
    {
        private readonly string _name;
        public TradeReportSortMode Value { get; }
        internal TradeReportSortModeOption(string name, TradeReportSortMode value) { _name = name; Value = value; }
        public override string ToString() => _name;
    }

    // MCM integer attributes specify bounds only. Apply the same steps to
    // slider edits and existing saved values, rounding halfway values up.
    internal static class TradeSettingSteps
    {
        internal static int ValueLimit(int value) => Snap(value, 500, 50000);

        private static int Snap(int value, int step, int maximum) =>
            ((System.Math.Max(0, System.Math.Min(value, maximum)) + step / 2) / step) * step;
    }

    public class Settings : AttributeGlobalSettings<Settings>
    {
        public override string Id => "TradeOptimizer_v1_0";
        public override string DisplayName => "Trade Optimizer";
        public override string FolderName => "TradeOptimizer";
        public override string FormatType => "json";

        private static readonly IReadOnlyList<TradingStanceOption> TradingStanceOptions = new List<TradingStanceOption>
        {
            new TradingStanceOption("Balanced", TradingStance.Balanced),
            new TradingStanceOption("Selective", TradingStance.Selective),
            new TradingStanceOption("Aggressive", TradingStance.Aggressive)
        };

        private static readonly IReadOnlyList<LootHandlingModeOption> LootHandlingModeOptions = new List<LootHandlingModeOption>
        {
            new LootHandlingModeOption("Liquidate (Untracked Stacks)", LootHandlingMode.Liquidate),
            new LootHandlingModeOption("Convert to Trade XP", LootHandlingMode.ConvertToTradeXp),
            new LootHandlingModeOption("Profit (Treat as Normal)", LootHandlingMode.Profit)
        };

        private static readonly IReadOnlyList<TradingModeOption> TradingModeOptions = new List<TradingModeOption>
        {
            new TradingModeOption("None (Disabled)", TradingMode.None),
            new TradingModeOption("Sell Only", TradingMode.SellOnly),
            new TradingModeOption("Buy Only", TradingMode.BuyOnly),
            new TradingModeOption("Buy & Sell", TradingMode.BuyAndSell)
        };


        private static readonly IReadOnlyList<BuyCapModeOption> BuyCapModeOptions = new List<BuyCapModeOption>
        {
            new BuyCapModeOption("Per Visit", BuyCapMode.PerVisit),
            new BuyCapModeOption("Total Inventory", BuyCapMode.Inventory)
        };
        private static readonly IReadOnlyList<TradeReportDetailModeOption> TradeReportDetailModeOptions = new List<TradeReportDetailModeOption>
        {
            new TradeReportDetailModeOption("Top Items", TradeReportDetailMode.TopTradeGoods),
            new TradeReportDetailModeOption("Full Item List", TradeReportDetailMode.Full)
        };

        private static readonly IReadOnlyList<TradeReportSortModeOption> TradeReportSortModeOptions = new List<TradeReportSortModeOption>
        {
            new TradeReportSortModeOption("Amount", TradeReportSortMode.Amount),
            new TradeReportSortModeOption("Market Value", TradeReportSortMode.MarketValue),
            new TradeReportSortModeOption("Paid Price", TradeReportSortMode.PaidPrice)
        };

        [SettingPropertyBool("Auto-trade on Settlement Entry", RequireRestart = false,
            HintText = "Plan and confirm trades on town or village entry. Qualifying purchases can let the merchant afford more of your goods. Turn off for manual trading only. The Auto button prepares a draft for you to review and never confirms it.", Order = 0)]
        [SettingPropertyGroup("General", GroupOrder = 0)]
        public bool ModEnabled { get; set; } = true;

        [SettingPropertyDropdown("Trading Stance", RequireRestart = false,
            HintText = "With Vanilla Indicators, Balanced becomes pickier as cargo fills. Selective buys strong green only. Aggressive accepts weaker signals. All stances can swap cargo to make room for qualifying purchases.", Order = 0)]
        [SettingPropertyGroup("Trading Strategy", GroupOrder = 2)]
        public Dropdown<TradingStanceOption> TradingStanceDropdown { get; set; } =
            new Dropdown<TradingStanceOption>(TradingStanceOptions, 0);

        [SettingPropertyBool("Simulation Mode (Dry Run)", RequireRestart = false,
            HintText = "Preview Trade Optimizer without placing orders. Manual previews estimate totals at current quotes. Automatic previews simulate price changes. Other Core providers still operate.", Order = 4)]
        [SettingPropertyGroup("General", GroupOrder = 0)]
        public bool SimulationMode { get; set; } = false;

        [SettingPropertyInteger("Initial Economy Settling Days", 0, 200, RequireRestart = false,
            HintText = "Campaign days to wait before automatic or manual optimization. Core item requests continue. Default 50.", Order = 5)]
        [SettingPropertyGroup("General", GroupOrder = 0)]
        public int InitialSettlementDaysDelay { get; set; } = 50;

        [SettingPropertyDropdown("Food Trading Policy", RequireRestart = false,
            HintText = "Applies to automatic trades and manual Auto drafts. Settlement sales respect Core food reserves. XP conversion requires Buy & Sell.", Order = 0)]
        [SettingPropertyGroup("Item Categories", GroupOrder = 1)]
        public Dropdown<TradingModeOption> FoodTradingModeDropdown { get; set; } =
            new Dropdown<TradingModeOption>(TradingModeOptions, 3); // Default: Buy & Sell (index 3)

        [SettingPropertyDropdown("Livestock Trading Policy", RequireRestart = false,
            HintText = "Applies to livestock in automatic trades and manual Auto drafts. Herd limits still apply.", Order = 1)]
        [SettingPropertyGroup("Item Categories", GroupOrder = 1)]
        public Dropdown<TradingModeOption> LivestockTradingModeDropdown { get; set; } =
            new Dropdown<TradingModeOption>(TradingModeOptions, 0); // Default: None (index 0)

        [SettingPropertyDropdown("Mounts Trading Policy", RequireRestart = false,
            HintText = "Applies to horses and other mounts in automatic trades and manual Auto drafts. Herd limits still apply.", Order = 2)]
        [SettingPropertyGroup("Item Categories", GroupOrder = 1)]
        public Dropdown<TradingModeOption> MountsTradingModeDropdown { get; set; } =
            new Dropdown<TradingModeOption>(TradingModeOptions, 0); // Default: None (index 0)

        [SettingPropertyDropdown("Crafting Materials Trading Policy", RequireRestart = false,
            HintText = "Applies to materials such as hardwood, charcoal and ingots in automatic trades and manual Auto drafts.", Order = 3)]
        [SettingPropertyGroup("Item Categories", GroupOrder = 1)]
        public Dropdown<TradingModeOption> CraftingMaterialsTradingModeDropdown { get; set; } =
            new Dropdown<TradingModeOption>(TradingModeOptions, 0); // Default: None (index 0)

        [SettingPropertyDropdown("Pricing Policy", RequireRestart = false,
            HintText = "Vanilla Indicators follows town tooltips, Tier 1 sale colors and Tier 2 merchant colors. Custom Thresholds activates the buy and sell sliders. Switching policy keeps your values.", Order = 1)]
        [SettingPropertyGroup("Trading Strategy", GroupOrder = 2)]
        public Dropdown<string> PricingPolicyDropdown { get; set; } =
            new Dropdown<string>(new[] { "Vanilla Indicators", "Custom Thresholds" }, 0);

        internal bool VanillaIndicators => PricingPolicyDropdown.SelectedIndex == 0;
        internal string SellRule(bool cost) => VanillaIndicators
            ? (cost ? "profit and market bands" : "visible premium")
            : SellPriceThresholdFactor.ToString("P1");

        [SettingPropertyDropdown("Information Access", RequireRestart = false,
            HintText = "Vanilla Progression follows your Trade perks. All Trade Information unlocks purchase history, XP handling and merchant comparisons without perks. It never borrows a settlement for a caravan.", Order = 2)]
        [SettingPropertyGroup("Trading Strategy", GroupOrder = 2)]
        public Dropdown<string> InformationAccessDropdown { get; set; } =
            new Dropdown<string>(new[] { "Vanilla Progression", "All Trade Information" }, 0);

        internal bool AllTradeInformation => InformationAccessDropdown.SelectedIndex == 1;

        [SettingPropertyInteger("Rumor Weight (%)", 0, 100, RequireRestart = false,
            HintText = "Before Tier 2, rank eligible buys using visible resale rumors. 0 ignores them. 100 uses only the freshness-weighted rumor estimate when available. Never changes thresholds or purchase costs.", Order = 3)]
        [SettingPropertyGroup("Trading Strategy", GroupOrder = 2)]
        public int RumorWeightPercent { get; set; } = 25;

        private float _buyPriceThresholdFactor = 0.80f;
        [SettingPropertyFloatingInteger("Buy Price Threshold", 0.5f, 1.30f, "#0.00", RequireRestart = false,
            HintText = "Custom Thresholds only. Town buys use the green tooltip discount. 0.80 accepts green, 0.75 requires 25% cheaper. Above 0.80, ordinary prices can also qualify against the market reference. Profit, cargo and other limits still apply. Default 0.80.", Order = 0)]
        [SettingPropertyGroup("Custom Thresholds", GroupOrder = 3)]
        public float BuyPriceThresholdFactor
        {
            get => _buyPriceThresholdFactor;
            set => _buyPriceThresholdFactor = (float)System.Math.Round(value / 0.05f) * 0.05f;
        }

        private float _sellPriceThresholdFactor = 1.30f;
        [SettingPropertyFloatingInteger("Sell Price Threshold", 0.80f, 2.0f, "#0.00", RequireRestart = false,
            HintText = "Custom Thresholds only. At 1.30, town sales require a visible premium of 30% or more. With Tier 1, tracked units instead require an actual offer at least 30% above average purchase cost. Below 1.30, ordinary prices can qualify against the market estimate.", Order = 1)]
        [SettingPropertyGroup("Custom Thresholds", GroupOrder = 3)]
        public float SellPriceThresholdFactor
        {
            get => _sellPriceThresholdFactor;
            set => _sellPriceThresholdFactor = (float)System.Math.Round(value / 0.05f) * 0.05f;
        }

        private float _cargoLimitThreshold = 0.75f;
        [SettingPropertyFloatingInteger("Cargo Selectivity Threshold", 0.10f, 0.90f, "#0.00", RequireRestart = false,
            HintText = "With Vanilla Indicators, Balanced requires strong green buys at this fullness and all stances can accept earlier profitable sales. Swaps aim to free space down to this level. Custom buy thresholds stay fixed.", Order = 0)]
        [SettingPropertyGroup("Cargo and Swaps", GroupOrder = 4)]
        public float CargoLimitThreshold
        {
            get => _cargoLimitThreshold;
            set => _cargoLimitThreshold = (float)System.Math.Round(value / 0.05f) * 0.05f;
        }

        [SettingPropertyInteger("Swap Opportunity Cost (%)", 0, 100, RequireRestart = false,
            HintText = "When a purchase will not fit, any stance can sell lower-margin cargo to make room. At 50%, a 20d gain allows up to 10d of forgone profit. Spendable gold can cover the difference. Set 0 to disable cargo swaps.", Order = 1)]
        [SettingPropertyGroup("Cargo and Swaps", GroupOrder = 4)]
        public int SwapOpportunityCostPercent { get; set; } = 50;

        [SettingPropertyInteger("Inventory Saturation Resistance", 0, 50, RequireRestart = false,
            HintText = "Extra profit required per 10 weight, scaled by the share of usable cargo already occupied by this item. At 10, a stack using 20% requires 2d extra per 10 weight. Favors releasing crowded stacks in swaps. Never forces a sale. 0 disables.", Order = 2)]
        [SettingPropertyGroup("Cargo and Swaps", GroupOrder = 4)]
        public int InventorySaturationResistance { get; set; } = 10;

        [SettingPropertyInteger("Market Saturation Resistance (%)", 0, 200, RequireRestart = false,
            HintText = "At towns, simulate selling all unreserved units. At 100%, a 25% bid drop adds 25% of the resale reference to the margin required for another unit. 200% doubles that cost. Adds to inventory resistance in all stances. 0 disables this check.", Order = 3)]
        [SettingPropertyGroup("Cargo and Swaps", GroupOrder = 4)]
        public int MarketSaturationPercent { get; set; } = 100;

        [SettingPropertyInteger("Expected Future Sale Premium (%)", 0, 50, RequireRestart = false,
            HintText = "Cargo swaps only. At 10%, holding a good with a 100d market reference is valued at 110d. Selling it for 105d gives up 5d. 0 uses the market reference. Ordinary sale thresholds are unchanged.", Order = 4)]
        [SettingPropertyGroup("Cargo and Swaps", GroupOrder = 4)]
        public int ExpectedFutureSalePremiumPercent { get; set; } = 10;

        internal bool EnableMarginSwapping => SwapOpportunityCostPercent > 0;

        [SettingPropertyDropdown("Untracked Goods", RequireRestart = false,
            HintText = "Profit uses ordinary sales. Convert to Trade XP sells and rebuys the unreserved, untracked remainder after planned trades on automatic town entry when the buy signal and cargo check pass. Costs the spread. XP requires a later profitable sale. Liquidate sells fully untracked goods at any positive price. Without Tier 1 access all modes use Profit.", Order = 0)]
        [SettingPropertyGroup("Loot and Trade XP", GroupOrder = 5)]
        public Dropdown<LootHandlingModeOption> LootHandlingDropdown { get; set; } =
            new Dropdown<LootHandlingModeOption>(LootHandlingModeOptions, 1);

        [SettingPropertyBool("Preserve XP", RequireRestart = false,
            HintText = "With Tier 1, separate purchased units from untracked units in mixed sales to protect their average sale price. Automatic trade splits the receipt if cheaper units would lower the tracked average. Manual Auto stops at the split. Confirm and reopen to review the remainder.", Order = 1)]
        [SettingPropertyGroup("Loot and Trade XP", GroupOrder = 5)]
        public bool PreserveXp { get; set; } = true;

        [SettingPropertyDropdown("Purchase Limit Scope", RequireRestart = false,
            HintText = "Per Visit counts purchases including repurchases. Total Inventory includes units already owned at the current buy price. Limits never force a sale.", Order = 0)]
        [SettingPropertyGroup("Purchase Limits", GroupOrder = 6)]
        public Dropdown<BuyCapModeOption> PurchaseLimitScopeDropdown { get; set; } =
            new Dropdown<BuyCapModeOption>(BuyCapModeOptions, 0);

        // Fresh keys keep the old disabled 100 / 2000 defaults from becoming active caps.
        [SettingPropertyInteger("Maximum Units per Item", 0, 500, RequireRestart = false,
            HintText = "Maximum quantity per item under the selected scope. 0 disables the unit limit.", Order = 1)]
        [SettingPropertyGroup("Purchase Limits", GroupOrder = 6)]
        public int MaximumUnitsPerItem { get; set; }

        private int _maximumValuePerItem;
        [SettingPropertyInteger("Maximum Value per Item (denars)", 0, 50000, RequireRestart = false,
            HintText = "0 disables. Steps of 500d. Total Inventory caps owned units valued at the current buy price. Per Visit limits spending only.", Order = 2)]
        [SettingPropertyGroup("Purchase Limits", GroupOrder = 6)]
        public int MaximumValuePerItem
        {
            get => _maximumValuePerItem;
            set => _maximumValuePerItem = TradeSettingSteps.ValueLimit(value);
        }

        [SettingPropertyDropdown("Report Detail", RequireRestart = false,
            HintText = "Automatic settlement reports show the top items or every traded item. Manual drafts list all proposed trades.", Order = 0)]
        [SettingPropertyGroup("Trade Reporting", GroupOrder = 7)]
        public Dropdown<TradeReportDetailModeOption> TradeReportDetailDropdown { get; set; } =
            new Dropdown<TradeReportDetailModeOption>(TradeReportDetailModeOptions, 0);

        [SettingPropertyDropdown("Top Items Ranking", RequireRestart = false,
            HintText = "Choose how the concise in-game TradeOptimizer report selects top items.", Order = 1)]
        [SettingPropertyGroup("Trade Reporting", GroupOrder = 7)]
        public Dropdown<TradeReportSortModeOption> TradeReportSortDropdown { get; set; } =
            new Dropdown<TradeReportSortModeOption>(TradeReportSortModeOptions, 2);

        [SettingPropertyInteger("Top Items Limit", 1, 20, RequireRestart = false,
            HintText = "Number of item types in Top Items. Apply the limit per side or across the entire report below.", Order = 2)]
        [SettingPropertyGroup("Trade Reporting", GroupOrder = 7)]
        public int TopTradeGoodsToReport { get; set; } = 4;

        [SettingPropertyBool("Separate Buy and Sell Limits", RequireRestart = false,
            HintText = "If enabled, the max item count applies separately to sold and bought items. If disabled, the max applies to the combined report.", Order = 3)]
        [SettingPropertyGroup("Trade Reporting", GroupOrder = 7)]
        public bool ApplyTradeReportLimitPerSide { get; set; } = true;

        // Helper properties for cleaner logic access
        internal TradingStance Stance => TradingStanceDropdown.SelectedValue.Value;
        internal LootHandlingMode LootHandling => LootHandlingDropdown.SelectedValue.Value;

        internal TradingMode FoodTradingMode => FoodTradingModeDropdown.SelectedValue.Value;
        internal BuyCapMode PurchaseLimitScope => PurchaseLimitScopeDropdown.SelectedValue.Value;
        internal TradingMode LivestockTradingMode => LivestockTradingModeDropdown.SelectedValue.Value;
        internal TradingMode MountsTradingMode => MountsTradingModeDropdown.SelectedValue.Value;
        internal TradingMode CraftingMaterialsTradingMode => CraftingMaterialsTradingModeDropdown.SelectedValue.Value;
        internal TradeReportDetailMode TradeReportDetail => TradeReportDetailDropdown.SelectedValue.Value;
        internal TradeReportSortMode TradeReportSort => TradeReportSortDropdown.SelectedValue.Value;
    }
}
