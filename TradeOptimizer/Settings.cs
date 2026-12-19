using System.Collections.Generic;
using MCM.Abstractions.Attributes;
using MCM.Abstractions.Attributes.v2;
using MCM.Abstractions.Base.Global;
using MCM.Common;

namespace TradeOptimizer
{
    public enum PricingReferenceMode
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
        public TradingStanceOption(string name, TradingStance value) { _name = name; Value = value; }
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
        public LootHandlingModeOption(string name, LootHandlingMode value) { _name = name; Value = value; }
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
        public TradingModeOption(string name, TradingMode value) { _name = name; Value = value; }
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
        public BuyCapModeOption(string name, BuyCapMode value) { _name = name; Value = value; }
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
        public TradeReportDetailModeOption(string name, TradeReportDetailMode value) { _name = name; Value = value; }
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
        public TradeReportSortModeOption(string name, TradeReportSortMode value) { _name = name; Value = value; }
        public override string ToString() => _name;
    }

    // MCM integer attributes specify bounds only. Apply the same steps to
    // slider edits and existing saved values, rounding halfway values up.
    internal static class TradeSettingSteps
    {
        internal static int ValueLimit(int value) => Snap(value, 500, 50000);
        internal static int FoodStock(int value) => Snap(value, 10, 200);

        private static int Snap(int value, int step, int maximum) =>
            ((System.Math.Max(0, System.Math.Min(value, maximum)) + step / 2) / step) * step;
    }

    public class Settings : AttributeGlobalSettings<Settings>
    {
        public override string Id => "TradeOptimizer_v0_5";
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

        [SettingPropertyBool("Enable Trade Optimizer", RequireRestart = false,
            HintText = "Controls settlement automation and automatic caravan drafts. The manual Auto button still works when disabled.", Order = 0)]
        [SettingPropertyGroup("General", GroupOrder = 0)]
        public bool ModEnabled { get; set; } = true;

        [SettingPropertyBool("Auto-trade on Settlement Entry", RequireRestart = false,
            HintText = "Automatically evaluate and execute trades when entering a town or village.", Order = 1)]
        [SettingPropertyGroup("General", GroupOrder = 0)]
        public bool AutoTradeOnEnterSettlement { get; set; } = true;

        [SettingPropertyBool("Draft on Caravan Trade Screen", RequireRestart = false,
            HintText = "After you choose to trade in caravan dialogue, draft once for review. You confirm or cancel. Vanilla Progression needs Tier 1 for profitable tracked sales and a live Tier 2 comparison for purchases. Off by default.", Order = 2)]
        [SettingPropertyGroup("General", GroupOrder = 0)]
        public bool AutoDraftCaravanTrade { get; set; }

        [SettingPropertyDropdown("Trading Stance", RequireRestart = false,
            HintText = "In towns, Selective waits for expensive markets or strong profits under cargo pressure. Balanced normally sells strong green and Aggressive accepts either green. A red market tooltip favors selling any green profit. Selective buys strong green only and never swaps.", Order = 0)]
        [SettingPropertyGroup("Trading Strategy", GroupOrder = 2)]
        public Dropdown<TradingStanceOption> TradingStanceDropdown { get; set; } =
            new Dropdown<TradingStanceOption>(TradingStanceOptions, 0);

        [SettingPropertyBool("Simulation Mode (Dry Run)", RequireRestart = false,
            HintText = "Preview one trade pass without executing it. The second half of a split sale requires a confirmed transaction and is not previewed.", Order = 4)]
        [SettingPropertyGroup("Advanced", GroupOrder = 9)]
        public bool SimulationMode { get; set; } = false;

        [SettingPropertyInteger("Initial Economy Settling Days", 0, 200, RequireRestart = false,
            HintText = "Campaign days to wait before automatic or manual optimization. Core item requests continue. Default 50.", Order = 5)]
        [SettingPropertyGroup("Advanced", GroupOrder = 9)]
        public int InitialSettlementDaysDelay { get; set; } = 50;

        [SettingPropertyDropdown("Food Trading Policy", RequireRestart = false,
            HintText = "Control how food items are auto-traded.", Order = 0)]
        [SettingPropertyGroup("Item Categories", GroupOrder = 1)]
        public Dropdown<TradingModeOption> FoodTradingModeDropdown { get; set; } =
            new Dropdown<TradingModeOption>(TradingModeOptions, 3); // Default: Buy & Sell (index 3)

        [SettingPropertyDropdown("Livestock Trading Policy", RequireRestart = false,
            HintText = "Control how livestock (animals) are auto-traded.", Order = 1)]
        [SettingPropertyGroup("Item Categories", GroupOrder = 1)]
        public Dropdown<TradingModeOption> LivestockTradingModeDropdown { get; set; } =
            new Dropdown<TradingModeOption>(TradingModeOptions, 0); // Default: None (index 0)

        [SettingPropertyDropdown("Mounts Trading Policy", RequireRestart = false,
            HintText = "Control how mounts (horses, camels) are auto-traded.", Order = 2)]
        [SettingPropertyGroup("Item Categories", GroupOrder = 1)]
        public Dropdown<TradingModeOption> MountsTradingModeDropdown { get; set; } =
            new Dropdown<TradingModeOption>(TradingModeOptions, 0); // Default: None (index 0)

        [SettingPropertyDropdown("Crafting Materials Trading Policy", RequireRestart = false,
            HintText = "Control how smithing materials such as charcoal and ingots are auto-traded.", Order = 3)]
        [SettingPropertyGroup("Item Categories", GroupOrder = 1)]
        public Dropdown<TradingModeOption> CraftingMaterialsTradingModeDropdown { get; set; } =
            new Dropdown<TradingModeOption>(TradingModeOptions, 0); // Default: None (index 0)

        [SettingPropertyDropdown("Pricing Policy", RequireRestart = false,
            HintText = "Vanilla Indicators follows town tooltips, Tier 1 sale colors and Tier 2 merchant colors. Custom Thresholds activates the four price sliders. Switching policy keeps your values.", Order = 1)]
        [SettingPropertyGroup("Trading Strategy", GroupOrder = 2)]
        public Dropdown<string> PricingPolicyDropdown { get; set; } =
            new Dropdown<string>(new[] { "Vanilla Indicators", "Custom Thresholds" }, 0);

        public bool VanillaIndicators => PricingPolicyDropdown.SelectedIndex == 0;
        public string SellRule(bool cost) => VanillaIndicators
            ? (cost ? "profit and market bands" : "visible premium")
            : SellPriceThresholdFactor.ToString("P1");

        [SettingPropertyDropdown("Information Access", RequireRestart = false,
            HintText = "Vanilla Progression follows your Trade perks. All Trade Information unlocks purchase history, XP handling and merchant comparisons without perks. It never borrows a settlement for a caravan.", Order = 2)]
        [SettingPropertyGroup("Trading Strategy", GroupOrder = 2)]
        public Dropdown<string> InformationAccessDropdown { get; set; } =
            new Dropdown<string>(new[] { "Vanilla Progression", "All Trade Information" }, 0);

        public bool AllTradeInformation => InformationAccessDropdown.SelectedIndex == 1;

        [SettingPropertyInteger("Rumor Weight (%)", 0, 100, RequireRestart = false,
            HintText = "Before Tier 2, rank eligible buys using visible resale rumors. 0 ignores them. 100 uses only the freshness-weighted rumor estimate when available. Never changes thresholds or purchase costs.", Order = 3)]
        [SettingPropertyGroup("Trading Strategy", GroupOrder = 2)]
        public int RumorWeightPercent { get; set; } = 25;

        private float _buyPriceThresholdFactor = 0.80f;
        [SettingPropertyFloatingInteger("Buy Price Threshold", 0.5f, 1.30f, "#0.00", RequireRestart = false,
            HintText = "Town buys use the green tooltip discount. 0.80 accepts green, 0.75 requires 25% cheaper. Above 0.80, ordinary prices can also qualify against the market reference. Profit, cargo and other limits still apply. Default 0.80.", Order = 0)]
        [SettingPropertyGroup("Custom Thresholds", GroupOrder = 3)]
        public float BuyPriceThresholdFactor
        {
            get => _buyPriceThresholdFactor;
            set => _buyPriceThresholdFactor = (float)System.Math.Round(value / 0.05f) * 0.05f;
        }

        private float _sellPriceThresholdFactor = 1.30f;
        [SettingPropertyFloatingInteger("Sell Price Threshold", 0.80f, 2.0f, "#0.00", RequireRestart = false,
            HintText = "At 1.30, town sales require a visible premium of 30% or more. With Tier 1, tracked units instead require an actual offer at least 30% above average purchase cost. Below 1.30, ordinary prices can qualify against the market estimate.", Order = 1)]
        [SettingPropertyGroup("Custom Thresholds", GroupOrder = 3)]
        public float SellPriceThresholdFactor
        {
            get => _sellPriceThresholdFactor;
            set => _sellPriceThresholdFactor = (float)System.Math.Round(value / 0.05f) * 0.05f;
        }

        private float _goodBuyThreshold = 0.50f;
        [SettingPropertyFloatingInteger("Good Buy Threshold", 0.10f, 0.80f, "#0.00", RequireRestart = false,
            HintText = "Balanced applies this tighter buy limit at the Cargo Selectivity Threshold. Default: 0.50.", Order = 2)]
        [SettingPropertyGroup("Custom Thresholds", GroupOrder = 3)]
        public float GoodBuyThreshold
        {
            get => _goodBuyThreshold;
            set => _goodBuyThreshold = (float)System.Math.Round(value / 0.05f) * 0.05f;
        }

        private float _goodSellThreshold = 2.00f;
        [SettingPropertyFloatingInteger("Good Sell Threshold", 1.50f, 3.00f, "#0.00", RequireRestart = false,
            HintText = "Balanced and Aggressive allow qualifying sales at this multiplier even in a buy market. Aggressive also allows qualifying Tier 1 sales above purchase cost. Default: 2.00.", Order = 3)]
        [SettingPropertyGroup("Custom Thresholds", GroupOrder = 3)]
        public float GoodSellThreshold
        {
            get => _goodSellThreshold;
            set => _goodSellThreshold = (float)System.Math.Round(value / 0.10f) * 0.10f;
        }

        private float _cargoLimitThreshold = 0.75f;
        [SettingPropertyFloatingInteger("Cargo Selectivity Threshold", 0.10f, 0.90f, "#0.00", RequireRestart = false,
            HintText = "At this fullness Balanced requires stronger buys. With Vanilla Indicators, cargo pressure also allows earlier profitable town sales for all stances. Default: 0.75.", Order = 0)]
        [SettingPropertyGroup("Cargo and Swaps", GroupOrder = 4)]
        public float CargoLimitThreshold
        {
            get => _cargoLimitThreshold;
            set => _cargoLimitThreshold = (float)System.Math.Round(value / 0.05f) * 0.05f;
        }

        [SettingPropertyInteger("Swap Opportunity Cost (%)", 0, 100, RequireRestart = false,
            HintText = "Balanced and Aggressive can sell multiple units for one purchase, even at capacity. At 50%, a 20d gain allows up to 10d total forgone profit. Also limits overpayment to fund a sale. 0 disables both.", Order = 1)]
        [SettingPropertyGroup("Cargo and Swaps", GroupOrder = 4)]
        public int SwapOpportunityCostPercent { get; set; } = 50;

        [SettingPropertyInteger("Inventory Saturation Resistance", 0, 50, RequireRestart = false,
            HintText = "Extra profit required per 10 weight, scaled by the share of usable cargo already occupied by this item. At 10, a stack using 20% requires 2d extra per 10 weight. Favors releasing crowded stacks in swaps. Never forces a sale. 0 disables.", Order = 2)]
        [SettingPropertyGroup("Cargo and Swaps", GroupOrder = 4)]
        public int InventorySaturationResistance { get; set; } = 10;

        [SettingPropertyInteger("Market Saturation Resistance (%)", 0, 100, RequireRestart = false,
            HintText = "At towns, simulate selling all unreserved units. At 100%, a 25% bid drop adds 25% of the resale reference to the margin required for another unit. Adds to inventory resistance. 0 disables this check. Applies to all stances.", Order = 3)]
        [SettingPropertyGroup("Cargo and Swaps", GroupOrder = 4)]
        public int MarketSaturationPercent { get; set; } = 100;

        [SettingPropertyInteger("Expected Future Sale Premium (%)", 0, 50, RequireRestart = false,
            HintText = "Cargo swaps only. At 10%, holding a good with a 100d market reference is valued at 110d. Selling it for 105d gives up 5d. 0 uses the market reference. Ordinary sale thresholds are unchanged.", Order = 4)]
        [SettingPropertyGroup("Cargo and Swaps", GroupOrder = 4)]
        public int ExpectedFutureSalePremiumPercent { get; set; } = 10;

        public bool EnableMarginSwapping => Stance != TradingStance.Selective && SwapOpportunityCostPercent > 0;

        [SettingPropertyDropdown("Untracked Goods", RequireRestart = false,
            HintText = "Profit uses ordinary sales. Convert to Trade XP sells and rebuys the unreserved, untracked remainder after planned trades on automatic town entry when the buy signal and saturation check pass. Costs the spread. XP requires a later profitable sale. Liquidate sells fully untracked goods at any positive price. Without Tier 1 access all modes use Profit.", Order = 0)]
        [SettingPropertyGroup("Loot and Trade XP", GroupOrder = 5)]
        public Dropdown<LootHandlingModeOption> LootHandlingDropdown { get; set; } =
            new Dropdown<LootHandlingModeOption>(LootHandlingModeOptions, 1);

        [SettingPropertyBool("Preserve XP", RequireRestart = false,
            HintText = "With Tier 1, separate purchased units from untracked units in mixed sales to protect their average sale price. Automatic trade splits the receipt if cheaper units would lower the tracked average. Manual drafts stop at the split.", Order = 1)]
        [SettingPropertyGroup("Loot and Trade XP", GroupOrder = 5)]
        public bool PreserveXp { get; set; } = true;

        [SettingPropertyBool("Sell Surplus Food", RequireRestart = false,
            HintText = "Balanced and Aggressive with a first Trade perk can sell excess untracked food at a lower threshold. Preserve XP also allows sales down to purchase cost on mixed stacks. Core reservations still apply.", Order = 0)]
        [SettingPropertyGroup("Surplus Food", GroupOrder = 6)]
        public bool SellSurplusFood { get; set; }

        private int _foodStockLimit = 100;
        [SettingPropertyInteger("Surplus Food Stock Limit", 0, 200, RequireRestart = false,
            HintText = "Keep 0 to 200 units per food type in steps of 10 when selling surplus. At 0, all unreserved units can qualify. Ordinary sales still follow Core reservations.", Order = 1)]
        [SettingPropertyGroup("Surplus Food", GroupOrder = 6)]
        public int FoodStockLimit
        {
            get => _foodStockLimit;
            set => _foodStockLimit = TradeSettingSteps.FoodStock(value);
        }

        [SettingPropertyFloatingInteger("Surplus Food Sell Threshold", 0.5f, 1.5f, "#0.00", RequireRestart = false,
            HintText = "Minimum fraction of the market reference for surplus sales. 1.00 means market price.", Order = 2)]
        [SettingPropertyGroup("Surplus Food", GroupOrder = 6)]
        public float FoodSurplusThreshold { get; set; } = 1f;

        [SettingPropertyDropdown("Purchase Limit Scope", RequireRestart = false,
            HintText = "Per Visit counts purchases including repurchases. Total Inventory includes units already owned at the current buy price. Limits never force a sale.", Order = 0)]
        [SettingPropertyGroup("Purchase Limits", GroupOrder = 7)]
        public Dropdown<BuyCapModeOption> PurchaseLimitScopeDropdown { get; set; } =
            new Dropdown<BuyCapModeOption>(BuyCapModeOptions, 0);

        // Fresh keys keep the old disabled 100 / 2000 defaults from becoming active caps.
        [SettingPropertyInteger("Maximum Units per Item", 0, 500, RequireRestart = false,
            HintText = "Maximum quantity per item under the selected scope. 0 disables the unit limit.", Order = 1)]
        [SettingPropertyGroup("Purchase Limits", GroupOrder = 7)]
        public int MaximumUnitsPerItem { get; set; }

        private int _maximumValuePerItem;
        [SettingPropertyInteger("Maximum Value per Item (denars)", 0, 50000, RequireRestart = false,
            HintText = "0 disables. Steps of 500d. Total Inventory caps owned units valued at the current buy price. Per Visit limits spending only.", Order = 2)]
        [SettingPropertyGroup("Purchase Limits", GroupOrder = 7)]
        public int MaximumValuePerItem
        {
            get => _maximumValuePerItem;
            set => _maximumValuePerItem = TradeSettingSteps.ValueLimit(value);
        }

        [SettingPropertyDropdown("Level of Detail", RequireRestart = false,
            HintText = "Top Items reports only the most important item types. Full Item List reports every traded item.", Order = 0)]
        [SettingPropertyGroup("Trade Reporting", GroupOrder = 8)]
        public Dropdown<TradeReportDetailModeOption> TradeReportDetailDropdown { get; set; } =
            new Dropdown<TradeReportDetailModeOption>(TradeReportDetailModeOptions, 0);

        [SettingPropertyDropdown("Sorting Mode", RequireRestart = false,
            HintText = "Choose how the concise in-game TradeOptimizer report selects top items.", Order = 1)]
        [SettingPropertyGroup("Trade Reporting", GroupOrder = 8)]
        public Dropdown<TradeReportSortModeOption> TradeReportSortDropdown { get; set; } =
            new Dropdown<TradeReportSortModeOption>(TradeReportSortModeOptions, 2);

        [SettingPropertyInteger("Max Items to Print Details For", 1, 20, RequireRestart = false,
            HintText = "Maximum item types shown for buys and for sells in the concise in-game TradeOptimizer report.", Order = 2)]
        [SettingPropertyGroup("Trade Reporting", GroupOrder = 8)]
        public int TopTradeGoodsToReport { get; set; } = 4;

        [SettingPropertyBool("Apply Max Items Per Side", RequireRestart = false,
            HintText = "If enabled, the max item count applies separately to sold and bought items. If disabled, the max applies to the combined report.", Order = 3)]
        [SettingPropertyGroup("Trade Reporting", GroupOrder = 8)]
        public bool ApplyTradeReportLimitPerSide { get; set; } = true;

        // Helper properties for cleaner logic access
        public TradingStance Stance => TradingStanceDropdown.SelectedValue.Value;
        public LootHandlingMode LootHandling => LootHandlingDropdown.SelectedValue.Value;

        public TradingMode FoodTradingMode => FoodTradingModeDropdown.SelectedValue.Value;
        public BuyCapMode PurchaseLimitScope => PurchaseLimitScopeDropdown.SelectedValue.Value;
        public TradingMode LivestockTradingMode => LivestockTradingModeDropdown.SelectedValue.Value;
        public TradingMode MountsTradingMode => MountsTradingModeDropdown.SelectedValue.Value;
        public TradingMode CraftingMaterialsTradingMode => CraftingMaterialsTradingModeDropdown.SelectedValue.Value;
        public TradeReportDetailMode TradeReportDetail => TradeReportDetailDropdown.SelectedValue.Value;
        public TradeReportSortMode TradeReportSort => TradeReportSortDropdown.SelectedValue.Value;
    }
}
