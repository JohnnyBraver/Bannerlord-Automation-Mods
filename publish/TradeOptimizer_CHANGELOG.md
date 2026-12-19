# Changelog - Trade Optimizer

## [v0.8.0] - Unreleased

Requires Settlement Automation Core v0.7.1 or newer for purchase history and multi-transaction trading.

- **Market Saturation Resistance** adds the simulated percentage drop in a town's bid after selling your unreserved stack to the margin required for another unit, scaled by the resale reference. All stances default to 100%. Set it to 0 for cargo resistance alone. Converting existing goods to Trade XP keeps the cargo check alone.
- Town planning logs include the settlement ID and prosperity.

### Fixed

- **Convert to Trade XP** can now sell and repurchase the unreserved portion of a fully untracked stack while over the cargo limit. Ordinary purchases still need space. The log distinguishes skipped, planned and confirmed conversions.

- Ordinary town trades now stop before the next unit would qualify for an immediate reverse trade on reentry. Look for `[Hold]` in the log to compare both prices.

- Convert to Trade XP reports success only after Core confirms both the quoted sale and the repurchase. The log records the sale separately and flags incomplete exchanges.

### Changed

- Automatic trade now plans sales, purchases and swaps together before deciding which retained goods to convert. Purchases can fund another attempt at sales blocked by merchant gold. The optimizer combines compatible trades and checks each confirmation against the plan.

- Balanced and Aggressive can sell multiple low-margin units to buy one higher-margin item. The combined opportunity cost must fit a single budget. Exchanges can maintain or reduce an existing cargo overload. Automatic swaps require Core to confirm the full exchange.

- **Expected Future Sale Premium** defaults to 10% for cargo swaps. Set it to 0 to use the market reference alone. The log includes planned swaps and sample rejected candidates with their inventory, price, saturation and opportunity cost calculations.

- **Inventory Saturation Resistance** in Cargo and Swaps raises the profit required to add to large stacks. At the default of 10, an item occupying 20% of usable cargo requires more than 2d profit per 10 weight. Set 0 to disable. It affects purchases and swaps without forcing sales.
- **Vanilla Indicators** now combines owned profit and market colors in towns. A red market tooltip favors selling any profitable green stack. Balanced usually waits for strong profits, Selective favors expensive markets, and Aggressive accepts smaller gains. Cargo Selectivity Threshold also controls early sales. Custom Thresholds keeps your saved numerical rules.
- Town purchase ranking, saturation and swaps under Vanilla Indicators use visible quotes and price bands. A fresh reverse quote can stop an eligible trade, including a conversion that would immediately resell. Check [Sale signals] and [Hold] in the log.
- **Custom Sell Price Threshold** now follows the visible premium for ordinary town sales. At 1.30, a displayed premium of 30% qualifies. With Tier 1, purchased units require an actual offer 30% above average cost. Remaining untracked units use market pricing.
- **Custom Buy Price Threshold** uses the visible town discount in Vanilla Progression mode. At 0.80, green prices pass the ordinary price check. The planner updates the discount after each transfer and still checks estimated profit, cargo, category rules and spending limits.
- **Village and caravan trading** in Vanilla Progression starts with profitable tracked sales at Tier 1. Market purchases require a live Tier 2 merchant comparison. Use Auto on a caravan trade screen. Prices from earlier settlement visits are never carried into caravan trades.
- **Merchant gold** can now trigger a swap in Balanced and Aggressive. The optimizer can buy goods to help the trader pay for a qualifying sale. Swap Opportunity Cost limits overpayment against the sale premium. Set it to 0 to disable swaps.
- **MCM** separates item categories, pricing, cargo, loot, surplus food and purchase limits. Surplus Food Stock Limit rounds to the nearest 10 units per food type and caps at 200. Existing values follow the same rules.
- **Information Access** replaces the separate market and purchase history overrides. Vanilla Progression follows your Trade perks. All Trade Information grants both signals and purchase tracking wherever the comparison exists. Old overrides reset to Vanilla Progression.
- **Purchase Limits** share one scope. Set maximum units and maximum value independently, with zero disabling each. Both start off so old inactive slider values cannot enable limits. Reapply any previous caps.
- **Cargo Selectivity Threshold** governs Balanced pricing near capacity. Ordinary buys, sale conflicts and XP conversion share the same marginal price checks.
- **Balanced trading** can sell cargo to make room for a better buy. The new Swap Opportunity Cost slider replaces the toggle and defaults to 50%. A purchase with 20d of expected profit can give up at most 10d by selling early. Set it to 0 to disable swaps. Selective never forces a swap.
- **Preserve XP** is now a separate switch, enabled by default. Its old dropdown position selects Convert to Trade XP. Existing Profit and Liquidate choices remain in place. Buying a few matching units cannot make the rest of a stack eligible for Trade XP.
- With either first Trade perk, Preserve XP can sell purchased units from a mixed stack separately when selling cheaper units would lower the tracked average. Manual drafts stop at the purchased quantity. Before Tier 1, all loot modes use Profit rules.

### Added

- Manual settlement drafts respect current Core reservations and the surplus food policy. Caravan drafts skip negative profit rows and log displayed and executable prices for each commodity.
- **Draft on Caravan Trade Screen** optionally prepares an exchange when you choose to trade in caravan dialogue. Default off. You review and confirm the draft. Manual Auto clicks, skipped runs and draft results appear in the Trade Optimizer log.
- **Convert to Trade XP** replaces Price Crush in the same dropdown slot. Automatic town trade can sell and rebuy unreserved goods only with Tier 1 access and a fully untracked remainder. The buy must qualify after permanent sales and saturation. Additional purchases are optional. Conversion spends the spread and requires a later profitable sale for XP.
- **Aggressive** keeps its regular buy limit near capacity and accepts qualifying profitable sales. Conversion never repurchases tracked units.
- **Rumor Weight** defaults to 25%. Before Tier 2, Vanilla Progression can rank eligible buys using visible resale rumors. Set 0% to ignore them or 100% for rumor-only ranking estimates where available. Purchase costs and eligibility stay unchanged.
- **Sell Surplus Food** is optional in Balanced and Aggressive with Tier 1. Its relaxed threshold defaults to market price above 100 units per food type. Preserve XP can sell the purchased portion of mixed food at break-even or better. Core reservations still apply.
- Reports show confirmed swaps, split sales and XP conversion costs. Inventory logs distinguish tracked purchases from untracked stock, which can include loot, gifts and production.

### Fixed

- Simulated town prices respond to quantity changes. Market benchmarks remain stable across visits on the same campaign day.
- Purchase costs now come from the game's ledger. The previous lookup could classify purchased goods as unpriced.
- Swaps check category, price, expected profit, cargo, buy caps and available gold after reserves. Goods sold to free cargo cannot be bought back during that stop.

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
