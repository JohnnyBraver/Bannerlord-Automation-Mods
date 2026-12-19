# Changelog - Trade Optimizer

## [v1.0.0] - Unreleased

Compared with the published tag `TradeOptimizer-v0.7.0`. The minimum Settlement Automation Core version rises from **0.7.0 to 0.7.1** for purchase history, market previews and staged exchanges.

### Upgrade and compatibility

- **MCM starts fresh.** The settings ID changes from `TradeOptimizer_v0_5` to `TradeOptimizer_v1_0`. No settings are imported or deleted. This resets manual-only configurations, category restrictions, purchase caps, reporting preferences and pricing overrides. Settlement automation starts enabled, with the existing 50-day settling period.
- Merged Enable Trade Optimizer and Auto-trade on Settlement Entry into one entry switch. The manual Auto button remains available with the switch off. No campaign save conversion is required.
- Replaced the independent Pricing Reference and Cost Basis selectors with Information Access. Vanilla Progression is the default. All Trade Information grants both levels of pricing access. Always Local and independent overrides for market and purchase data are gone.
- Replaced the cap policy and separate count and value scopes with a shared Per Visit or Total Inventory scope. Unit and denar caps are independently disabled at zero. Both default to disabled. Repurchases count toward per-visit limits.

### Pricing and trading decisions

- Replaced the default numeric buy and sell tests with Vanilla Indicators. The planner combines visible item discounts and premiums, Tier 1 profit colors on owned goods and Tier 2 category comparisons on merchant goods. A high market price can favor a profitable sale even when the merchant row is red.
- Separated the town tooltip's neutral price comparison from the player's actual bid and ask. The tooltip includes the current town in the item average. The Tier 2 category comparison excludes it. The planner updates local quotes as the draft changes and checks the executable margin separately.
- Custom Thresholds retains the 0.80 buy and 1.30 sell defaults. Town discounts and premiums use displayed percentages where available. Tracked sales with purchase information use the recorded average cost. Removed Good Buy's additional Balanced ceiling near capacity and Good Sell's separate conflict override.
- Reworked Max Profit as Selective and added Aggressive alongside Balanced. With Vanilla Indicators, Selective requires strong green buys, Balanced tightens its buy signal at the cargo threshold and Aggressive accepts weak green even near capacity. Tracked town sales also consider market color and cargo pressure.
- Replaced the old Always Local rumor behavior with freshness-weighted ranking of eligible town purchases before Tier 2. Rumor Weight defaults to 25%. Rumors cannot independently qualify an item or replace its purchase cost.
- Added a one-unit reverse check to ordinary town purchases and sales. The planner previews the next market quote and projected holdings, including the weighted purchase cost where available. It can hold a qualifying trade that would immediately reverse on reentry without storing visit history.

### Cargo, swaps and liquidity

- Added two independent, additive checks on the next unit. Inventory Saturation Resistance defaults to 10d per 10 weight scaled by the item's share of usable capacity. Market Saturation Resistance defaults to 100% of the estimated bid drop applied to the resale reference. It previews selling the unreserved stack against updated town stock, so draft purchases are counted only once. Neither check directly authorizes a sale.
- Replaced the opt-in, single-unit margin swap with a search for **one or more sales to make room for one purchase**. The planner compares expected profit per unit of weight, requotes successive sales and avoids changing the purchase category's price. Equal-weight replacements can qualify. Additional sales can free space toward the cargo threshold within the same opportunity-cost budget.
- Replaced Enable Margin Swapping with Swap Opportunity Cost. All three stances now default to a 50% opportunity-cost limit. Selective still requires a strong green buy under Vanilla Indicators. Zero disables cargo swaps without disabling ordinary purchases or retries.
- Separated affordability from opportunity cost. Sale proceeds plus spendable player gold must cover the purchase. A swap can spend or raise cash. The cost test sums potential future sale value forgone across the outgoing units, using a configurable 10% expected sale premium, and compares it with the incoming gain after saturation.
- Fixed the old capacity branch that could accept a swap before applying the ordinary buy safeguards. The replacement must pass the price signal, margin, category, same-stop, cargo, purchase cap and budget checks. Outgoing goods must be available after reservations and the merchant must be able to pay.
- Automatic planning can retry sales blocked by merchant gold after independently qualifying purchases replenish the purse. A blocked sale never relaxes purchase criteria. Manual drafts remain single-pass.

### Purchase records and Trade XP

- Replaced the whole-stack inference from a missing or zero average with Core's purchase count and average. The planner distinguishes unknown history, tracked units and an untracked remainder. Sales consume tracked units first. A ledger count above physical stock cannot authorize selling nonexistent units.
- Added Preserve XP, enabled by default. Automatic planning separates the purchased portion when including cheaper untracked units would lower its credited average sale price. Compatible sales share a receipt.
- Replaced XP Farm's activation purchases with Convert to Trade XP. Buying a few matching goods does not register the existing untracked quantity. Automatic town trading can instead sell and repurchase the eligible remainder once its tracked balance is zero. The round trip costs the spread and earns no guaranteed XP.
- Changed the default untracked policy from Profit to Convert to Trade XP. Without Tier 1 access all untracked modes use Profit. Conversion respects reservations, category policy, available gold and purchase limits. Restoring existing weight can qualify while overloaded. Additional purchases still need space and pass both saturation checks.

### Execution, manual trading and reports

- Replaced the separate XP Farm pre-sale pass and free-trade proposal with a coordinated plan for sales, purchases, swaps and optional conversions. The plan tracks cash, merchant funds, cargo and purchase history across projected transfers.
- Compiles the plan into ordered Core exchanges. Splits and conversions share transactions where available gold and ledger order permit. Mixed exchanges require exact fills. When Core cannot stage optional conversions, it can try the ordinary plan without them. Conversion success requires matching sale and repurchase receipts.
- Manual Auto now acts on the inventory screen that received the click. Removed the cached active inventory and its Harmony constructor and finalization hooks. Settlement drafts use Core's live reservations in addition to locks and skip items already being transferred.
- Added manual caravan support. Vanilla Progression gates village and caravan trade on pricing perks. Tier 1 can support profitable tracked sales without a merchant reference. Caravan buys require a live comparison and never reuse an earlier town's data.
- Manual Auto still prepares a single editable draft. Reports label proposed transfers and explain when Preserve XP stops at the purchased portion. Automatic town entry supports separate receipts and conversion. Manual dry runs leave stock unchanged, so large draft estimates can differ from actual fills.
- Expanded diagnostics with settlement ID and prosperity, signal and hold decisions, swap costs and rejected sellers, ledger discrepancies, split receipts and conversion outcomes. Automatic reports distinguish confirmed operations from planning estimates.

### Engineering and repository tooling

- **Breaking assembly change.** `TradeOptimizerProvider`, `TradingEngine`, `PricingService`, `TradingPatches`, `InventoryVMExtensions`, `TradedItemInfo` and `TradeTransactionReport` are now internal. External callers of public helpers such as `RunOptimization` and `ManualTrigger` cannot rely on those entry points. Removed obsolete setting types and changed enum members. Framework-facing module, MCM and UI types remain discoverable. Trade Optimizer provides no supported standalone API.
- The provider now implements Core's `ITradeSequenceProvider` and retains automation reporting. It no longer registers an `IPreSellProvider`. Core handles transaction validation and execution. Trade Optimizer owns the decisions about pricing, ledger boundaries and which exchanges to combine.
- Added [regression coverage](../tests/TradeOptimizer.Tests) for town price boundaries, mixed inventory, weighted cost, cargo swaps, protected funds, reentry checks, sequence construction, receipt matching and release defaults. Several cases use quantities and quotes from campaign logs.
- Added the [offline trade simulator](../scripts/trade-benchmark/README.md) and [paired results](../scripts/trade-benchmark/results.md). It replays Core settlement exports along seeded routes with independent portfolios for cargo, value, full-dump and lookahead models. The simulator is repository tooling and is excluded from the game build.
- Recorded [trade mechanics](../docs/trade-mechanics.md), [stance experiments](../docs/trade-stance-experiments.md) and [saturation research](../docs/trade-saturation-experiment.md), including live observations, replay assumptions and limitations. The temporary comparison planner is excluded from the release.

## [v0.7.0] - 2026-12-16

### Changed

- **Always Local (Tooltips & Rumors):** Uses visible price indicators and trade rumors available to the player without requiring Trade perks. Buy and sell decisions use the conservative end of a visible price range. Threshold-based trades wait when there is no usable reference. Existing Always Local selections carry over.
- **Shared pricing queries:** Uses Core for vanilla market quotes, perk checks, and tracked purchase costs. Pricing Reference and Cost Basis are still configured in Trade Optimizer.

### Requirements

- Settlement Automation Core v0.7.0 or newer.

## [v0.6.1] - 2026-07-04

### Fixed
- **Village Cash-Aware Sell Planning**: Sell planning now respects the settlement's remaining trade gold, so Trade Optimizer does not propose profitable sells that a village cannot afford.
- **Village Sell Price Stability**: Sell planning now uses Core's static-price context flag to keep the first per-stack sell price for villages because village prices do not decay during the transaction. Town sell planning still rechecks demand-sensitive prices unit by unit.
- **Merchant-Gold Diagnostics**: Planner diagnostics now distinguish `MerchantGoldDepleted` and include a compact plan block summary in the runtime log when remaining candidates are blocked.
- **Merchant-Gold Simulation State**: Buy and sell simulation now keeps settlement-side gold in sync with planned transfers, including the experimental swap path.

## [v0.6.0] - 2026-07-03

### Fixed
- **Re-Entry Sell Behavior & Drift**: Resolved a reference pricing bug where passed local transaction prices took precedence over native average purchase prices. Reference prices are now calculated correctly by prioritizing tracked average purchase prices from `TradeSkillCampaignBehavior`, preventing unprofitable selling on settlement re-entry.
- **Planner Completion on Town Entry**: Reworked the free-trade path around an internal planner that simulates balance, cargo, merchant stock, owned counts, same-stop exclusions, and demand-sensitive prices before returning executable actions. One settlement entry now exhausts the direct trades it can justify at that moment instead of leaving a decaying continuation for immediate re-entry.
- **Direct-Trade Adapter Accuracy**: Replaced final-inventory diff reconstruction with planner-recorded actions that preserve the exact `EquipmentElement` identity. This avoids display-name matching errors and keeps Core execution aligned with the items the planner actually selected.
- **Concise Report Food Visibility**: The concise in-game Trade Optimizer report now selects top traded items across all categories, so profitable food trades such as Date Fruit are no longer hidden while Core reports them as Food.
- **Execution vs Planning Log Clarity**: Planner gold is now labeled as estimated, and the actual post-Core execution report is written back into `TradeOptimizer_Log.txt` for easier reconciliation with Core's runtime log.
- **Simulation Mode Safety**: Dry-run mode now keeps planner diagnostics and reports without returning executable Core actions.
- **Loot and Policy Application**: Loot handling and XP-farm activation now respect the configured category trading policies, and loot liquidate/XP-farm modes explicitly force loot sale only where intended.
- **Eager Swap Break**: Corrected the buy loop so that it evaluates all merchant items to find the absolute best item by profit density, instead of breaking on the first item that exceeds cargo and greedily swapping.
- **XP Farm Activation Route**: Replaced the simple pre-sell loot dumping with an advanced activation route. Looted item stacks are now locked and kept in player inventory during the sell phase. In the buy phase, the mod automatically calculates and buys the minimum necessary activation units from the merchant to raise the stack's average price $\ge 1$ denar, unlocking the cost basis so they can be sold for massive Trade XP in future markets.
- **InventorySide Namespace Qualification**: Fixed a namespaces compilation issue by fully qualifying `InventorySide` to `InventoryLogic.InventorySide`.
- **Simulation Cargo Balance Alignment**: Resolved a discrepancy where the simulation clamped starting cargo capacity to `0` when overburdened (via `FreeCargoHeadroom`), causing it to greedily plan buys using space freed by sells, whereas the Core execution logic used the raw negative capacity (preventing buys until the entire overburdened capacity was cleared). Now uses `CargoCapacityBalance` in both places to match Core execution perfectly.

### Added
- **MCM Margin Swapping Toggle**: Introduced a new checkbox setting **"Enable Margin Swapping"** (Order 10) in MCM. This allows players to enable or disable the cargo swap-selling behavior depending on their preferences.
- **Buy Cap Policy Controls**: Added a **Buy Cap Policy** dropdown (`None`, `Count`, `Value`, `Both`) plus per-cap mode dropdowns (`Per Visit`, `Inventory`). The default is **None**, so Trade Optimizer buys every profitable item allowed by price, cargo, budget, merchant stock, and policy settings.
- **Typed Planner Diagnostics**: Added typed block reasons for stack count cap, stack value cap, cargo/overburden, budget, price threshold, herding, same-stop exclusion, unknown average/reference price, no profit, and category policy. Completion logs now summarize why remaining candidates were blocked.
- **Mod Version Load Log**: Dynamically retrieves assembly metadata to report the mod version on module load and at the start of every optimization run.
- **Detailed XP Farm Activation Logs**: Added logging output indicating full stack unlocks or partial activations (listing resulting average price and the remaining units needed to unlock).

### Optimized
- **O(N + M) Swapping Complexity**: Optimized the worst owned item search to run once per buy loop iteration rather than nested inside the merchant item loops, reducing complexity from `O(N * M)` to `O(N + M)` to prevent city-entry lag.
- **Dual-Worst Swap Fallback**: Pre-calculates the top two worst owned items per iteration, automatically falling back to the second worst if the absolute worst matches the buy candidate's type, maintaining 100% swap correctness.
- **World Average Price Cache**: Added a transient, thread-safe cache for world average prices in `PricingService` (cleared at the beginning of each optimization run) to prevent thousands of redundant loops over ~53 towns during item reference price initialization, eliminating city-entry frame drops.
- **O(1) Herding Penalty Protection Check**: Replaced the nested loop that summed simulated animal purchases on every candidate evaluation with a running counter (`totalAnimalsBoughtInSim`), reducing the herding check complexity from $O(N)$ to $O(1)$ per item.

### Changed
- **Margin Swapping Defaulted Off**: Margin swapping remains available as an explicit experimental opt-in, but the default path is now direct sell/buy only. When swapping is disabled, insufficient cargo resolves to overburdened instead of triggering cargo-for-profit swaps or selling merely to make room.
- **Main Loop Structure**: Split the old monolithic trading routine into focused planning phases for snapshot capture, sells, XP-farm activation, direct buys, and experimental margin swaps.
- **Buy Caps Are Buy-Only**: Count/value limits only block future purchases. They never force Trade Optimizer to sell down existing inventory.
- **Top Report Naming**: The concise report mode is now labeled **Top Items** because it can include food, livestock, mounts, and trade goods when those categories are enabled.
- **Log Condensation & Clarity**: Replaced spammy, repetitive unit-by-unit logs with aggregated sell summaries, swap pairings, and a structured optimization run results table detailing starting/ending prices, margins, gold, and reference valuations.
