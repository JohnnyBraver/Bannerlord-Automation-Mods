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

    public class PricingReferenceModeOption
    {
        private readonly string _name;
        public PricingReferenceMode Value { get; }
        public PricingReferenceModeOption(string name, PricingReferenceMode value) { _name = name; Value = value; }
        public override string ToString() => _name;
    }

    public enum CostBasisMode
    {
        PerkBased,
        Always,
        Never
    }

    public class CostBasisModeOption
    {
        private readonly string _name;
        public CostBasisMode Value { get; }
        public CostBasisModeOption(string name, CostBasisMode value) { _name = name; Value = value; }
        public override string ToString() => _name;
    }

    public enum TradingStance
    {
        Balanced,
        MaxProfit,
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
        Crush,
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


    public enum BuyCapPolicy
    {
        None,
        Count,
        Value,
        Both
    }

    public class BuyCapPolicyOption
    {
        private readonly string _name;
        public BuyCapPolicy Value { get; }
        public BuyCapPolicyOption(string name, BuyCapPolicy value) { _name = name; Value = value; }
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
        internal static int PriceCrush(int value) => Snap(value, 100, 5000);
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

        private static readonly IReadOnlyList<PricingReferenceModeOption> PricingReferenceModeOptions = new List<PricingReferenceModeOption>
        {
            new PricingReferenceModeOption("Perk-Based (Vanilla-like)", PricingReferenceMode.PerkBased),
            new PricingReferenceModeOption("Always Global (Cheat/Sandbox)", PricingReferenceMode.AlwaysGlobal)
        };

        private static readonly IReadOnlyList<CostBasisModeOption> CostBasisModeOptions = new List<CostBasisModeOption>
        {
            new CostBasisModeOption("Perk-Based (Vanilla-like)", CostBasisMode.PerkBased),
            new CostBasisModeOption("Always Use (QoL/Cheat)", CostBasisMode.Always),
            new CostBasisModeOption("Never Use", CostBasisMode.Never)
        };

        private static readonly IReadOnlyList<TradingStanceOption> TradingStanceOptions = new List<TradingStanceOption>
        {
            new TradingStanceOption("Balanced", TradingStance.Balanced),
            new TradingStanceOption("Max Profit", TradingStance.MaxProfit),
            new TradingStanceOption("Aggressive", TradingStance.Aggressive)
        };

        private static readonly IReadOnlyList<LootHandlingModeOption> LootHandlingModeOptions = new List<LootHandlingModeOption>
        {
            new LootHandlingModeOption("Liquidate (Untracked Stacks)", LootHandlingMode.Liquidate),
            new LootHandlingModeOption("Price Crush (Rebuy Untracked)", LootHandlingMode.Crush),
            new LootHandlingModeOption("Profit (Treat as Normal)", LootHandlingMode.Profit)
        };

        private static readonly IReadOnlyList<TradingModeOption> TradingModeOptions = new List<TradingModeOption>
        {
            new TradingModeOption("None (Disabled)", TradingMode.None),
            new TradingModeOption("Sell Only", TradingMode.SellOnly),
            new TradingModeOption("Buy Only", TradingMode.BuyOnly),
            new TradingModeOption("Buy & Sell", TradingMode.BuyAndSell)
        };


        private static readonly IReadOnlyList<BuyCapPolicyOption> BuyCapPolicyOptions = new List<BuyCapPolicyOption>
        {
            new BuyCapPolicyOption("None", BuyCapPolicy.None),
            new BuyCapPolicyOption("Count", BuyCapPolicy.Count),
            new BuyCapPolicyOption("Value", BuyCapPolicy.Value),
            new BuyCapPolicyOption("Both", BuyCapPolicy.Both)
        };

        private static readonly IReadOnlyList<BuyCapModeOption> BuyCapModeOptions = new List<BuyCapModeOption>
        {
            new BuyCapModeOption("Per Visit", BuyCapMode.PerVisit),
            new BuyCapModeOption("Inventory", BuyCapMode.Inventory)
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
            HintText = "After you choose to trade in caravan dialogue, draft once for review. You confirm or cancel. Perk-Based needs Tier 1 for profitable tracked sales and a live Tier 2 comparison for purchases. Off by default.", Order = 2)]
        [SettingPropertyGroup("General", GroupOrder = 0)]
        public bool AutoDraftCaravanTrade { get; set; }

        [SettingPropertyDropdown("Trading Stance", RequireRestart = false,
            HintText = "Balanced becomes selective near capacity. Max Profit holds cheap items and never swaps. Aggressive uses the normal buy threshold up to capacity, allows swaps and prioritizes qualifying profitable Tier 1 sales even in cheap markets. More turnover can cost future profit.", Order = 3)]
        [SettingPropertyGroup("General", GroupOrder = 0)]
        public Dropdown<TradingStanceOption> TradingStanceDropdown { get; set; } =
            new Dropdown<TradingStanceOption>(TradingStanceOptions, 0);

        [SettingPropertyBool("Simulation Mode (Dry Run)", RequireRestart = false,
            HintText = "Preview one trade pass without executing it. The second half of a split sale requires a confirmed transaction and is not previewed.", Order = 4)]
        [SettingPropertyGroup("General", GroupOrder = 0)]
        public bool SimulationMode { get; set; } = false;

        [SettingPropertyInteger("Initial Economy Settling Days", 0, 200, RequireRestart = false,
            HintText = "Campaign days to wait before automatic or manual optimization. Core item requests continue. Default 50.", Order = 5)]
        [SettingPropertyGroup("General", GroupOrder = 0)]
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

        private Dropdown<PricingReferenceModeOption> _pricing = new Dropdown<PricingReferenceModeOption>(PricingReferenceModeOptions, 0);

        [SettingPropertyDropdown("Pricing Reference Mode", RequireRestart = false,
            HintText = "Perk-Based unlocks profitable tracked sales in villages and caravans at Tier 1. Tier 2 enables market trades when the current screen provides merchant comparisons. Always Global uses the all-town average at any level. Party supply requests are independent.", Order = 0)]
        [SettingPropertyGroup("Price References", GroupOrder = 2)]
        public Dropdown<PricingReferenceModeOption> PricingReferenceDropdown
        {
            get
            {
                // MCM persists a numeric index. Retired Local (2) falls back to Perk-Based.
                if (_pricing.SelectedIndex < 0 || _pricing.SelectedIndex >= PricingReferenceModeOptions.Count)
                    _pricing.SelectedIndex = 0;
                return _pricing;
            }
            set => _pricing = value;
        }

        [SettingPropertyDropdown("Cost Basis Mode", RequireRestart = false,
            HintText = "Perk-Based uses tracked purchase cost after the first Trade perk. Always uses it even before that perk. Select Never to use only market references. Missing costs fall back to market prices.", Order = 1)]
        [SettingPropertyGroup("Price References", GroupOrder = 2)]
        public Dropdown<CostBasisModeOption> CostBasisDropdown { get; set; } =
            new Dropdown<CostBasisModeOption>(CostBasisModeOptions, 0);

        [SettingPropertyInteger("Rumor Weight (%)", 0, 100, RequireRestart = false,
            HintText = "Before Tier 2 in Perk-Based, rank eligible buys using visible resale rumors. 0 ignores them. 100 uses only the freshness-weighted rumor estimate when available. Never changes thresholds or purchase costs.", Order = 2)]
        [SettingPropertyGroup("Price References", GroupOrder = 2)]
        public int RumorWeightPercent { get; set; } = 25;

        private float _buyPriceThresholdFactor = 0.80f;
        [SettingPropertyFloatingInteger("Buy Price Threshold", 0.5f, 1.30f, "#0.00", RequireRestart = false,
            HintText = "Perk-Based town buys use the green tooltip discount. 0.80 accepts green, 0.75 requires 25% cheaper. Above 0.80, ordinary prices can also qualify against the market reference. Profit, cargo and other limits still apply. Default 0.80.", Order = 0)]
        [SettingPropertyGroup("Price Thresholds", GroupOrder = 3)]
        public float BuyPriceThresholdFactor
        {
            get => _buyPriceThresholdFactor;
            set => _buyPriceThresholdFactor = (float)System.Math.Round(value / 0.05f) * 0.05f;
        }

        private float _sellPriceThresholdFactor = 1.30f;
        [SettingPropertyFloatingInteger("Sell Price Threshold", 0.80f, 2.0f, "#0.00", RequireRestart = false,
            HintText = "At 1.30, Perk-Based town sales require a visible premium of 30% or more. With Tier 1 and Perk-Based cost, tracked units instead require an actual offer at least 30% above average purchase cost. Below 1.30, ordinary prices can qualify against the market estimate.", Order = 1)]
        [SettingPropertyGroup("Price Thresholds", GroupOrder = 3)]
        public float SellPriceThresholdFactor
        {
            get => _sellPriceThresholdFactor;
            set => _sellPriceThresholdFactor = (float)System.Math.Round(value / 0.05f) * 0.05f;
        }

        private float _goodBuyThreshold = 0.50f;
        [SettingPropertyFloatingInteger("Good Buy Threshold", 0.10f, 0.80f, "#0.00", RequireRestart = false,
            HintText = "Balanced applies this tighter buy limit at the Cargo Limit Threshold. All stances use it for price crush. Default: 0.50.", Order = 2)]
        [SettingPropertyGroup("Price Thresholds", GroupOrder = 3)]
        public float GoodBuyThreshold
        {
            get => _goodBuyThreshold;
            set => _goodBuyThreshold = (float)System.Math.Round(value / 0.05f) * 0.05f;
        }

        private float _goodSellThreshold = 2.00f;
        [SettingPropertyFloatingInteger("Good Sell Threshold", 1.50f, 3.00f, "#0.00", RequireRestart = false,
            HintText = "Balanced and Aggressive allow qualifying sales at this multiplier even in a buy market. Aggressive also allows qualifying Tier 1 sales above purchase cost. Default: 2.00.", Order = 3)]
        [SettingPropertyGroup("Price Thresholds", GroupOrder = 3)]
        public float GoodSellThreshold
        {
            get => _goodSellThreshold;
            set => _goodSellThreshold = (float)System.Math.Round(value / 0.10f) * 0.10f;
        }

        private float _cargoLimitThreshold = 0.75f;
        [SettingPropertyFloatingInteger("Cargo Limit Threshold", 0.10f, 0.90f, "#0.00", RequireRestart = false,
            HintText = "Balanced restricts buys above this fullness. Balanced and Aggressive allow qualifying sales in cheap markets at or above this fullness. Default: 0.75.", Order = 0)]
        [SettingPropertyGroup("Cargo and Swaps", GroupOrder = 4)]
        public float CargoLimitThreshold
        {
            get => _cargoLimitThreshold;
            set => _cargoLimitThreshold = (float)System.Math.Round(value / 0.05f) * 0.05f;
        }

        [SettingPropertyInteger("Swap Opportunity Cost (%)", 0, 100, RequireRestart = false,
            HintText = "Balanced and Aggressive. Allow early sales to free cargo or extra purchases to help a trader pay for a sale. At 50%, a 20d sale premium allows up to 10d of overpayment. 0 disables both. Gold reserves and buy caps still apply.", Order = 1)]
        [SettingPropertyGroup("Cargo and Swaps", GroupOrder = 4)]
        public int SwapOpportunityCostPercent { get; set; } = 50;

        public bool EnableMarginSwapping => Stance != TradingStance.MaxProfit && SwapOpportunityCostPercent > 0;

        [SettingPropertyDropdown("Untracked Goods", RequireRestart = false,
            HintText = "Profit uses normal thresholds. Price Crush also sells and repurchases fully untracked goods at a qualifying town buy price within budget on automatic entry. Later profitable resale earns XP. Liquidate sells fully untracked goods at any positive price. Before Tier 1 all modes use Profit.", Order = 0)]
        [SettingPropertyGroup("Loot and Trade XP", GroupOrder = 5)]
        public Dropdown<LootHandlingModeOption> LootHandlingDropdown { get; set; } =
            new Dropdown<LootHandlingModeOption>(LootHandlingModeOptions, 1);

        [SettingPropertyBool("Preserve XP", RequireRestart = false,
            HintText = "With Tier 1, separate purchased units from untracked units in mixed sales to protect their average sale price. Automatic trade reassesses the remainder after confirmation. Manual drafts stop at the split.", Order = 1)]
        [SettingPropertyGroup("Loot and Trade XP", GroupOrder = 5)]
        public bool PreserveXp { get; set; } = true;

        private int _priceCrushBudget;
        [SettingPropertyInteger("Price Crush Budget (denars)", 0, 5000, RequireRestart = false,
            HintText = "Net cost per town visit in 100d steps. 0 disables. Requires Tier 1. Price Crush uses the normal buy threshold for untracked goods. Aggressive can also sell tracked units above cost and rebuy them at Good Buy prices. The spread can exceed future profit. Buy caps apply.", Order = 2)]
        [SettingPropertyGroup("Loot and Trade XP", GroupOrder = 5)]
        public int PriceCrushBudget
        {
            get => _priceCrushBudget;
            set => _priceCrushBudget = TradeSettingSteps.PriceCrush(value);
        }

        [SettingPropertyBool("Sell Surplus Food", RequireRestart = false,
            HintText = "Balanced and Aggressive with a first Trade perk can sell excess untracked food at a lower threshold. Preserve XP also allows sales down to purchase cost on mixed stacks. Automatic trade only. Core reservations still apply.", Order = 0)]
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

        [SettingPropertyDropdown("Buy Cap Policy", RequireRestart = false,
            HintText = "Choose which optional buy caps apply. Caps only stop new purchases; they never force selling existing inventory. None lets TradeOptimizer buy every profitable stack allowed by price, cargo, budget, and merchant stock. Default: None.", Order = 0)]
        [SettingPropertyGroup("Purchase Limits", GroupOrder = 7)]
        public Dropdown<BuyCapPolicyOption> BuyCapPolicyDropdown { get; set; } =
            new Dropdown<BuyCapPolicyOption>(BuyCapPolicyOptions, 0);

        [SettingPropertyDropdown("Buy Count Cap Mode", RequireRestart = false,
            HintText = "Per Visit limits units bought during this town stop. Inventory limits total owned units after simulated buys. Used when Buy Cap Policy includes Count. Never forces selling.", Order = 1)]
        [SettingPropertyGroup("Purchase Limits", GroupOrder = 7)]
        public Dropdown<BuyCapModeOption> BuyCountCapModeDropdown { get; set; } =
            new Dropdown<BuyCapModeOption>(BuyCapModeOptions, 0);

        [SettingPropertyInteger("Max Stack Size to Buy", 1, 500, RequireRestart = false,
            HintText = "Optional count cap for any single item type. Meaning is controlled by Buy Count Cap Mode. Default: 100.", Order = 2)]
        [SettingPropertyGroup("Purchase Limits", GroupOrder = 7)]
        public int MaxStackSizeToBuy { get; set; } = 100;

        [SettingPropertyDropdown("Buy Value Cap Mode", RequireRestart = false,
            HintText = "Per Visit limits denars spent on this item during this town stop. Inventory limits total owned stack value at current local buy price. Used when Buy Cap Policy includes Value. Never forces selling.", Order = 3)]
        [SettingPropertyGroup("Purchase Limits", GroupOrder = 7)]
        public Dropdown<BuyCapModeOption> BuyValueCapModeDropdown { get; set; } =
            new Dropdown<BuyCapModeOption>(BuyCapModeOptions, 0);

        private int _maxStackValueToBuy = 2000;

        [SettingPropertyInteger("Max Stack Total Value", 500, 50000, RequireRestart = false,
            HintText = "Optional value cap for any single item type in denars. Meaning is controlled by Buy Value Cap Mode. Default: 2000 denars. Snapping step: 500.", Order = 4)]
        [SettingPropertyGroup("Purchase Limits", GroupOrder = 7)]
        public int MaxStackValueToBuy
        {
            get => _maxStackValueToBuy;
            set => _maxStackValueToBuy = ((value + 250) / 500) * 500;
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
        public PricingReferenceMode PricingReference => PricingReferenceDropdown.SelectedValue.Value;
        public CostBasisMode CostBasis => CostBasisDropdown.SelectedValue.Value;
        public TradingStance Stance => TradingStanceDropdown.SelectedValue.Value;
        public LootHandlingMode LootHandling => LootHandlingDropdown.SelectedValue.Value;
        public bool ShouldSplitTransactions => PreserveXp && PricingService.HasTier1Perks();

        public TradingMode FoodTradingMode => FoodTradingModeDropdown.SelectedValue.Value;
        public BuyCapPolicy BuyCapPolicy => BuyCapPolicyDropdown.SelectedValue.Value;
        public BuyCapMode BuyCountCapMode => BuyCountCapModeDropdown.SelectedValue.Value;
        public BuyCapMode BuyValueCapMode => BuyValueCapModeDropdown.SelectedValue.Value;
        public TradingMode LivestockTradingMode => LivestockTradingModeDropdown.SelectedValue.Value;
        public TradingMode MountsTradingMode => MountsTradingModeDropdown.SelectedValue.Value;
        public TradingMode CraftingMaterialsTradingMode => CraftingMaterialsTradingModeDropdown.SelectedValue.Value;
        public TradeReportDetailMode TradeReportDetail => TradeReportDetailDropdown.SelectedValue.Value;
        public TradeReportSortMode TradeReportSort => TradeReportSortDropdown.SelectedValue.Value;
    }
}
