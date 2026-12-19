# Trade Optimizer mechanics and evidence

See [Inventory saturation experiments and field observations](trade-saturation-experiment.md) for the four-model replay, caravan price indicators and village Felt sales.

See [Trading stance experiments](trade-stance-experiments.md) for the proposed travel assumptions, Amitatys estimates and open questions about player-visible signals. The economic parameter sweeps remain exploratory. The implemented signal rules are below.

Scope covers Trade Optimizer 1.0.0, Settlement Automation Core 0.7.1 and the local Native v1.5.7 installation. The vanilla findings below come from inspecting TaleWorlds.CampaignSystem.dll and TaleWorlds.CampaignSystem.ViewModelCollection.dll. Method names are included so a maintainer can recheck the installed assemblies with ILSpy after an update. The numerical experiment uses synthetic markets. The draft indicator still needs a live campaign check.

## Information available to a trader

Judge information use by whether it changes a trade. A value printed in a report may be more precise than a signal used to choose a purchase. Check eligibility, quantity, ranking, swaps and stop conditions separately. A useful test holds quotes and visible signals fixed and varies a hidden value within the same band.

| Signal | Vanilla calculation | Where to verify |
|---|---|---|
| Ordinary tooltip | Local item price divided by mean item price across all towns including this one, minus one. Shows a rounded percentage strictly below −20% or above +30%. | Helpers.TownHelpers.CalculatePriceDeviationRatio and ItemMenuVM |
| Tier 1 player row | Appraiser or Whole Seller compares the rounded recorded purchase average with the current integer sale quote. | SPItemVM.UpdateProfitType, TradeSkillCampaignBehavior.GetProjectedProfit |
| Tier 2 merchant row | Caravan Master or Market Dealer compares the local category factor with the unweighted mean of all other towns' factors, captured on opening inventory. A village uses its bound town here. The tooltip can use its trade-bound town. | InventoryLogic.InitializeCategoryAverages, SPItemVM.UpdateProfitType |
| Rumors | Reports from other settlements that pass the visibility checks below. | ItemMenuVM.SetMerchandiseComponentTooltip |

SPItemVM.GetProfitTypeFromDiff compares the first input with the second. Zero first input gives neutral. Below 80% gives strong green, below 95% green, above 105% red, otherwise neutral. The later above-120% branch is unreachable in this build. For a Tier 1 cost of 100, a quote of 125 is green and 126 is strong green. For Tier 2 the first input is the local factor, so green means cheap. The two perk checks are independent in vanilla.

### How far apart are item prices and category factors?

TownMarketData.GetPriceFactor and DefaultTradeItemPriceFactorModel.GetBasePriceFactor use the same buy-side factor F for ordinary goods. With no party or merchant, GetTradePenalty reduces 6% to 1.2%. GetPrice rounds purchases up and sales down. For an unmodified item of value V the neutral buy quote is max(1, ceil(V × F × 1.012)). Before rounding, the constant cancels when comparing the local quote to the mean of other towns. An actual player's sale can also include a stock adjustment and different penalties.

For a reproducible sensitivity check, use 101 other factors from 0.50 to 1.50 in 0.01 steps and 1,001 local factors from 0.500 to 1.500 in 0.001 steps. Construct each by dividing integers, using double precision. For each local factor compare F / mean(other factors) to quote(F) / mean(other quotes), excluding the local market from both. Classify both ratios with the vanilla bands above.

| V in denars | Mean absolute difference in percentage points | Different bands out of 1,001 |
|---:|---:|---:|
| 5 | 4.62 | 110 |
| 10 | 2.61 | 84 |
| 25 | 1.05 | 27 |
| 100 | 0.26 | 5 |
| 250 | 0.11 | 3 |

This isolates integer rounding. Real towns have a different distribution. Including the local town additionally shifts an external mean M toward the local quote P by (P − M) / N for N total towns. Prefer the vanilla category signal for Tier 2 eligibility and the executable quote for affordability. A future item comparison excluding this market needs a market-specific cache key.

### Current pricing and open design work

[PricingService](../TradeOptimizer/PricingService.cs) checks sale cost first. Vanilla Progression requires Tier 1. All Trade Information treats both tiers as unlocked for pricing, ledger inspection and XP handling. Caravans still need live comparison data. Vanilla Indicators uses the rounded cost for row color and checks the actual cost to avoid a loss. Custom Thresholds uses the recorded float for the threshold. At 1.30 the actual offer must reach 130% of recorded average cost for purchased units. A 130 denar offer on a 100 denar cost qualifies. Once the draft exhausts those units, the remainder returns to market pricing even within the same transaction.

In towns, Vanilla Indicators estimates a resale reference for saturation, purchase ranking, swaps and conversion from visible signals. Where a tooltip shows a percentage, divide the current sell quote by one plus the signed displayed percentage. Otherwise use the merchant band boundary. For strong green or green divide the buy quote by 0.80 or 0.95, for red divide the sell quote by 1.05, and for neutral keep the sell quote. These are estimates, especially for goods with large spreads. A band alone cannot predict the destination or guarantee profit. Rumors blend with the opening estimate only for ranking. Ordinary purchases and the preview of a repurchase use the current stock's estimate.

Custom Thresholds retains a separate numerical reference.

* With Tier 2, it uses InventoryLogic.GetAveragePriceFactorItemCategory with either Tier 2 perk. A missing table falls back to averaging the other towns' factors. Multiply by item value and the neutral buy multiplier from the game model to get an unrounded denar reference. Executable quotes still include the player's spread, so a green item can fail the profit check.
* Before Tier 2 the custom policy divides the player's sell quote by one plus the exact tooltip deviation for an estimated resale reference. It still uses that estimate for profit, ranking and thresholds within the neutral range. Applying the buy multiplier to this reference previously required the discount to cover the trading spread as well. For example, a 75 sell quote at −25% gives a 100 reference. An 85 buy now passes the 0.80 price check and has 15 of estimated margin.
* [TownPriceSignals](../TradeOptimizer/TownPriceSignals.cs) drives custom town buy and market sell thresholds and sell/buy conflicts at every perk level. Cache the other towns' neutral price sum for one pass, then include the current simulated neutral price in both the numerator and world mean. Check both strict boundaries before rounding like ItemMenuVM. A green 20% passes 0.80. Exactly −20% is neutral. Above 0.80, a non-green quote can still qualify against the existing market reference. On sale, exactly +30% is neutral. A visible 30% premium passes 1.30 even if the actual payout falls below 130% of the estimated market reference. Below 1.30 a quote without a visible premium can still qualify against that reference. Recheck after each unit. XP conversion, villages and caravans retain their own rules. See the [Marunath cases](../tests/TradeOptimizer.Tests/TradeBuyCandidateEvaluatorTests.cs).
* Same-day reference caching stabilizes benchmarks across visits while marginal quotes can change. The Tier 2 cache key is separate so a new perk takes effect immediately.
* Core's [PlayerMarketPricing](../SettlementAutomationCore/Transactions/PlayerMarketPricing.cs) remains available to other consumers.

Vanilla displays a remote buy below 90% of the local sell quote or a remote sale above 110% of the local buy quote. The buy line wins if both qualify. Opacity is clamp(floor(remaining days) / 5, 0.5, 1) for active reports. Opacity measures display freshness, with no calibrated probability of reaching the destination or getting that price.

[RumorPricing](../TradeOptimizer/RumorPricing.cs) captures visible resale lines before simulated transfers in Vanilla Progression before Tier 2. It weights each report by opacity and blends their mean with the market reference for ranking eligible buys by estimated gain per weight. A single report gets the full configured share. For a 100 reference and reports of 150 at full opacity and 120 at half opacity, the rumor mean is 140. The slider gives 100 at 0%, 110 at the 25% default and 140 at 100%. Missing reports leave the reference unchanged. Costs, thresholds, swap affordability and XP conversion use the original inputs.

## Villages, caravans and merchant gold

In Native v1.5.7, CaravansCampaignBehavior registers the caravan_buy_products dialogue choice. Its conversation_caravan_player_trade_end_on_condition opens the trade screen. OpenTradeWithCaravanOrAlleyParty calls GetCurrentMarketDataForPlayer, which uses the player's current settlement or nearest navigable town on the road. LastVisitedSettlement participates in caravan trade rumors. The player-facing quote uses the current market and the caravan merchant penalty. DefaultTradeItemPriceFactorModel.GetTradePenalty adds 1.0 when selling and 0.1 when buying from a caravan, plus another 2.0 when buying pack animals, before personal modifiers. The Silver Tongue perk can reduce the final purchase quote. Caravan stock changes leave the town's stock unchanged.

Caravan trading is manual. Press Auto on the open trade screen to draft an exchange. The planner skips items already being transferred. Review the draft before confirming. See [Manual Trade] and [Caravan] in the log.

In Vanilla Progression mode, Trade Optimizer skips optional village and caravan trades before pricing perks. Core requests for supplies remain independent. With only Tier 1, the planner can sell units carrying a positive purchase record when the player profit indication is green and the ordinary sell rules pass. The sale stops at the tracked count regardless of loot mode.

VillageMarketData.GetPrice uses the trade-bound town's category data with village penalties. The offer stays constant while transferring village stock. Using the penalized quote to reconstruct the market reference cancels the penalty in a sale ratio. The optimizer now waits for the native Tier 2 comparison for market trades. It never substitutes the bound town's item quote.

For a caravan, use Auto in the open trade screen. Helpers.InventoryScreenHelper.OpenTradeWithCaravanOrAlleyParty installs a caravan listener with its own purse. SPItemVM.UpdateProfitType requires Settlement.CurrentSettlement to be a village or fortification for merchant rows. InventoryLogic.InitializeCategoryAverages also returns early without a settlement. The checks depend on the encounter, so a caravan with that live comparison can use it. No previous settlement estimates are stored for caravans. In an open-road encounter without that table, Tier 1 sales still work. ItemMenuVM can show a separate colored tooltip using the nearest town. The tooltip alone does not activate market trades. Check the [Caravan] log line for settlement, colored rows, category averages and available gold when testing.

When a merchant cannot pay for the next eligible unit, the planner records that stack and moves on. It does not buy goods to cover the shortfall. After independently qualifying purchases, staged automatic planning retries just the blocked stacks at their new quotes and available gold. It stops when a retry sells nothing, no purchases occur, or the shared planning limits are reached (eight passes and 1,000 buy iterations). Manual drafts use one pass. Setting Swap Opportunity Cost to zero still permits automatic retries after ordinary purchases.

## Drafts, purchase history and XP

SPInventoryVM updates the affected rows after transfers, calls SPItemVM.UpdateTradeData and refreshes category quotes. InventoryLogic.GetItemPrice can return the previous transfer price when reversing direction in a draft. The Tier 1 profit calculation reads the rounded average by item and ignores draft quantity. Modified items return zero projected profit. InventoryLogic.DoneLogic dispatches the inventory exchange that updates TradeSkillCampaignBehavior. A pending transfer can refresh the UI without consuming a purchased unit in the ledger.

**Live check still needed.** Start with 10 purchased grain at 5 and 40 untracked in a town paying 12. Record player row price and color, merchant row color and tooltip separately after drafting 9, 10 and 11 units. Undo, then confirm 10 and reopen. With a stable player quote of 12 and the same purchase record, the player row should stay strong green during the draft. The merchant category or tooltip can change while an integer quote stays constant. A player-row change at 12 warrants tracing ItemCost, ProfitType and the exchange event before inferring a boundary. Neutral also occurs near cost.

TradeSkillCampaignBehavior.RecordPurchases adds bought units and their paid total to the existing weighted purchase record. Untracked additions contribute neither units nor zero-cost purchases. Buying 10 more at 8 in the example gives 20 tracked at 6.5 and 40 untracked. RecordSales on a non-trading exchange caps tracked quantity at remaining stock or removes a depleted record. Check which events a consumption or slaughter path actually emits before inferring item provenance. Untracked can include loot, production and gifts.

For a completed trade sale of Q units for T denars, let K be min(Q, tracked count) and C the recorded average. RecordSales credits max(0, round(K × T / Q) − floor(K × C)) profit and consumes K tracked units. DefaultSkillLevelingManager.OnTradeProfitMade grants 0.5 base Trade XP per credited denar before learning effects. Higher transaction count alone earns nothing. A large mixed sale can dilute the profit credited to purchased units as prices fall.

**0.8.0 review decision — accepted bookkeeping advantage.** With Vanilla Progression, keep exact purchase history behind Tier 1. A player can count loot as it arrives. A favorable quote may also help identify the boundary through the trade screen, especially across confirmed sales. Whether drafting alone reveals the exact boundary remains open pending the live check above. Untracked quantity alone cannot establish that goods were stolen.

The planner reads history for items in the player's inventory. It does not look up absent stacks to choose a purchase. Consumption can leave a ledger count greater than the quantity still held. The extra units cannot be sold, but the full recorded count can affect the projected average used to veto an immediate reversal after buying more.

### Stable plugin boundary

Trade Optimizer 1.0 starts with MCM ID `TradeOptimizer_v1_0`. The earlier file is left alone. Keep this ID and dropdown index meanings stable for compatible updates. The supported integration is through Core provider registration. Trade Optimizer offers no standalone programming API. Bannerlord, UIExtenderEx and MCM need discoverable module, UI and settings types. The planner, pricing, reports and provider implementation remain internal.

Auto-trade on Settlement Entry controls the Core provider. Switching it off leaves the manual Auto button available. One click adds to the open draft without confirming anything. Preserve XP reports when it stops at the purchased prefix. Confirming and reopening allows another assessment. Only automatic town entry supports coordinated receipts and XP conversion. A manual dry run leaves stock unchanged, so its totals can differ from a draft with moving prices.

### One operation per automatic visit

[TradeMarketSnapshot](../TradeOptimizer/TradePlanningModels.cs) records physical quantities and full purchase history when Tier 1 access permits it. A failed lookup remains unknown. Only a successful lookup can establish zero tracked units. Consumption can leave more recorded purchases than owned units.

1. [TradePlanner](../TradeOptimizer/TradePlanner.cs) simulates permanent trades on cloned rosters. It takes eligible sales first, then ranks purchases and builds swaps. Purchases replenish the merchant's purse for any later retry. Every sale, including each unit of a swap, updates one cargo position. Its tracked prefix records actual marginal proceeds. Ordinary trades cannot reverse direction on the same stack.
2. Purchases can restore the merchant's ability to pay. Retry only sales blocked by that purse, stopping on no progress or after eight passes. The ordinary buy loop shares its 1,000 iteration guard across passes. These are work limits in the optimizer. Core has no fixed transaction count for free trade.
3. [TradeOptimizerProvider](../TradeOptimizer/TradeOptimizerProvider.cs) evaluates **Convert to Trade XP** on retained inventory. A mixed stack becomes eligible only after independent permanent sales exhaust its purchase ledger. Selling tracked goods just to convert them is never a goal. A swap can permanently give up untracked units. Only retained units can acquire a new cost basis.
4. [TradeOperation](../TradeOptimizer/TradeOperation.cs) compiles quantities and gold into exact vanilla transfer histories. Core stages them before confirmation. The optimizer's continuation issues no additional orders. Simulation previews trades without submitting orders.

For opening inventory O, ledger L, sellable quantity S and permanent sales P, the remaining ledger is max(0, L - P). The most that can convert is max(0, min(O, S) - P). Price that amount after P sales and before ordinary additions of this item. Saturation uses O - P. The town must have matching stock at that point. Skip conversions sharing demand with other planned trades. Select at most one conversion per category.

Rank conversions by spread per unit using cash left after ordinary trades. The merchant must fund the temporary sale before receiving the repurchase or any deferred purchases. Combined purchases must fit unit and value limits. Check the final bid against the combined new average to veto an immediate resale. No additional purchase is required. XP still requires a later profitable sale.

| Situation | Transfer histories |
| --- | --- |
| Permanent sales, purchases and swaps, including partial tracked sales | One net exchange |
| Preserve XP enabled and cheaper units would dilute the tracked average | Tracked prefix, then remaining exchange |
| Conversion | Permanent disposal and temporary sale together, then repurchase plus extra buys of that item |
| Independent split and conversion | Share two histories if the merchant can fund both early sales, otherwise use three |
| One item needs both a protected prefix and conversion | Tracked sale, untracked sale, then repurchase |

Preserve XP defaults on. A mixed stack alone does not require an extra confirmation. Compare the tracked average with the entire sale including temporary units. Manual drafts have only one history and stop at the protected boundary.

[Core](../SettlementAutomationCore/FreeTrade.cs) checks transfer histories, stock, reservations, quotes, purses and capacity. Linked exchanges settle against the net amount of that history. A later history cannot fund an earlier one. If staging fails, reset the draft and retry the physical plan without conversions when available. Rejection of the sequence allows the ordinary single-draft analyzer to run. Already confirmed histories cannot be rolled back if a later confirmation fails. Log interruption and require exact receipts in order before reporting success.

Manual settlement drafts use current Core reservations on the live roster, including Party Manager food targets. Caravan drafts use locks alone and skip negative profit rows. A pending manual sale blocks a buy of the same item. Once a draft is cleared the item is eligible again. Use Maximum Units per Item with Total Inventory scope to limit repeated purchases across towns. Aggressive accepts even a small positive projected margin on a qualifying buy.

### Live campaign results, 2026-12-19

**Confirmed food consumption.** The player confirmed that troops ate one grain between Dunglanys and Aster. Physical grain fell from 266 to 265 while the purchase ledger stayed at 258 units at 7d each. The untracked remainder fell from eight to seven. For a mixed stack this has the same accounting effect as consuming untracked food first. The test establishes how the counts changed. It does not establish that the game selects individual units by origin.

The same campaign confirmed both legs of two conversions and the subsequent profitable sales. Match the dated entries in `TradeOptimizer_Log.txt` with the receipts in `SettlementAutomationCore_Log.txt`. Each conversion left eight reserved units untouched.

| Event | Owned | Ledger | Untracked | Recorded average |
|---|---:|---:|---:|---:|
| Meat before conversion at Marunath, 08:18:15 | 526 | 0 | 526 | — |
| Meat at Ebereth, 08:21:26 | 526 | 518 | 8 | 20.74d |
| Meat after selling 67 for 1,916d at Dunglanys, 08:21:52 | 459 | 451 | 8 | 20.74d |
| Grain before conversion at Dunglanys, 08:21:52 | 266 | 0 | 266 | — |
| Grain at Aster after consumption, 08:24:32 | 265 | 258 | 7 | 7.00d |
| Grain after selling 257 for 2,395d at Car Banseth, 08:24:58 | 8 | 1 | 7 | 7.00d |

Marunath bought 518 slaughtered meat for 9,290d and sold it back for 10,743d, costing the player 1,453d. Dunglanys bought 258 grain for 1,526d and sold it back for 1,806d, costing 280d. In both cases the next settlement confirmed the purchase quantity and average. Later sales reduced the ledger by exactly the quantity sold and preserved the average. The grain sale left one tracked unit alongside seven untracked units because the reserve protected eight total. The logs did not measure XP awarded.

#### Loot covered by an existing purchase record

The player reported looting cheese after leaving Car Banseth. The logs show a net gain of two units by Druimmor, with no recorded cheese purchase, sale or XP conversion. Party Manager reserved eight throughout.

| Settlement and time | Owned | Ledger | Untracked | Average cost | Above reserve |
|---|---:|---:|---:|---:|---:|
| Car Banseth, 08:24:58 | 8 | 33 | 0 | 32.56d | 0 |
| Druimmor, 08:36:16 | 10 | 33 | 0 | 32.56d | 2 |
| Car Banseth, 08:36:35 | 9 | 33 | 0 | 32.56d | 1 |

The existing record covered both additional units. Trade Optimizer counted all ten as tracked and evaluated the surplus against the unchanged 32.56d average. The ledger still exceeded physical stock by 24 units on return. The logs do not establish why one cheese disappeared on the way back.

This confirms that zero untracked units can include loot. Aster also showed eight beer owned against 126 recorded purchases, but only the cheese test followed a reported loot gain. Druimmor offered 17d and Car Banseth offered 28d, so the optimizer held the cheese at both stops. Profit credit and XP from selling loot covered by an existing record remain unverified.

### Conversion receipts

Starting over the usable cargo limit does not prevent a cargo-neutral conversion. Core uses the same provider's earlier exact sales minus repurchases of the same equipment element. Restoration is bounded by the weight released since opening. The larger of ordinary headroom and this allowance applies to the staged buy. Ordinary purchases continue to see the actual remaining balance. Animal slots, reservations and gold limits are unchanged.

The automated overweight test uses 526 meat with six reserved, allowing 520 to sell and repurchase. A 521st unit needs ordinary capacity. The live Marunath conversion above had eight reserved and 94.8 free cargo, so it did not exercise the overweight exception. The purchase signal, saturation, full quote and immediate resale check still apply. Look for `[XP conversion skipped]` for the reason or `[XP conversion planned]` for the proposed amounts. If staging fails, check Core for a rejected transfer. Only count a conversion after the sale receipt and final `[XP conversion]` message.

Regression case from Amitatys: sell 54 clay for 640d and repurchase 54 for 765d without any other sale. Both staged inventories share rosters, so the final roster can match the initial one before the first confirmation. Core must check each batch's own transfer history before treating it as empty. Expect two confirmations, a net cost of 125d and 54 newly tracked units for a fully untracked stack. Both callbacks check equipment, quantity and total. A combined purchase must exactly match the compiled amount, including any extra units.

[RoundTripQuote](../TradeOptimizer/RoundTripQuote.cs) prices each sale and corresponding repurchase in reverse stock order. [Receipt regressions](../tests/TradeOptimizer.Tests/TradeOperationTests.cs) use logged transactions from December 18 and 19. At Amitatys, ten sales totaling 127 units and 9,424d fit one history because none crossed the tracked boundary. The Pen Cannoc fixture uses all nine swap evaluations and derives direct buys by subtraction from the Core summary. The meat and grain fixtures check conversion totals and later ledger depletion. These tests replay recorded decisions and totals. The logs omit complete demand curves and individual unit prices, so the fixtures distribute totals only within a single ledger segment. Separate hypothetical cases exercise boundary crossings.

## Stances and settings

For ordinary town trades, the planner previews one unit of stock movement and asks whether a fresh trade would reverse it. The draft's undo price can refund the original transfer, so the preview queries the market directly. After a sale the buy test includes saturation at the remaining quantity. After a purchase the tracked sale test includes the projected weighted purchase average, excluding untracked units. A qualifying reversal stops that direction and logs the quotes under `[Hold]`. This uses no visit history. Explicit liquidation, staged XP conversion and limits that reset per transaction can still change what is possible on another visit.

Vanilla Indicators is the default. The Trading Stance dropdown changes the signal requirements without rewriting any sliders. Pricing Policy switches to Custom Thresholds to use the two saved multipliers. The Information Access dropdown independently selects Vanilla Progression or All Trade Information.

### Vanilla Indicators in towns

[VanillaSignals](../TradeOptimizer/VanillaSignals.cs) uses the ordinary tooltip for the extremes. A displayed green discount means very cheap and a red premium means very expensive, even if a category band disagrees. Without Tier 2 everything between those extremes is ordinary. With Tier 2, recalculate the merchant band at current draft stock against the opening mean of the other towns. The market band in logs runs from +2 (very cheap) to -2 (very expensive). The profit band is separate. Positive means profitable.

| Stance | Ordinary purchase | At or above Cargo Selectivity Threshold |
|---|---|---|
| Selective | Very cheap | Very cheap |
| Balanced | Cheap or very cheap | Very cheap |
| Aggressive | Cheap or very cheap | Cheap or very cheap |

For purchased units with Tier 1, **Pressure** means sell only at or above Cargo Selectivity Threshold. Recheck after each unit. The table decides eligibility before reserves, merchant gold and reversal checks.

| Stance and owned profit | Very cheap | Cheap | Ordinary | Expensive | Very expensive |
|---|---|---|---|---|---|
| Selective, strong green | Hold | Hold | Pressure | Sell | Sell |
| Balanced, strong green | Hold | Pressure | Sell | Sell | Sell |
| Aggressive, strong green | Pressure | Sell | Sell | Sell | Sell |
| Selective, green | Hold | Hold | Hold | Pressure | Sell |
| Balanced, green | Hold | Hold | Pressure | Sell | Sell |
| Aggressive, green | Hold | Pressure | Sell | Sell | Sell |

A red **market** tooltip favors selling any green profit. A red or neutral **owned** band never authorizes an ordinary tracked sale. At Amitatys the game rounds Flax cost 8.63 to 9, making 11 green. Raw Silk at 28 on rounded cost 22 is strong green. Without purchase evidence ordinary town sales require the red premium. Explicit liquidation and swaps retain their own rules. Vanilla cargo swaps require a positive profit band for tracked units. Static village and caravan quotes still follow their separate merchant rules.

**Authorization and stabilization.** A visible signal authorizes an ordinary trade. The precise one-unit reverse preview may stop it, never start it or move it up the ranking. Only block for a reverse price signal the same stance would accept at projected stock and cargo pressure. A hidden 19% discount with no visible buy band cannot block a sale. For XP conversion check the new receipt against the restored market before submitting either leg. Inspect [Sale signals] for initial eligibility, [Hold] for a veto and Core confirmations for execution. Test reentry with the same settings. Changing stance can legitimately trigger new actions.

Purchase Limit Scope applies to both Maximum Units per Item and Maximum Value per Item. Zero disables each independently. Per Visit counts purchases and repurchases during the plan. Total Inventory values the projected stack at the current buy quote. Neither limit forces a sale or changes purchase priority.

[TradeCandidatePolicy](../TradeOptimizer/TradeCandidatePolicy.cs) checks the same marginal price, positive margin and current cargo fullness for purchases, conflicting sales and XP conversion.

### Inventory Saturation Resistance

All three stances add two independent costs. Inventory Saturation Resistance prices cargo space. Market Saturation Resistance prices the difficulty of unloading more stock. Both affect the margin required after an item qualifies under the stance's usual signals.

For each additional unit, require estimated resale margin above `resistance × min(1, owned × unit weight / usable capacity) × unit weight / 10`. The default is 10 denars. Zero disables it. Use current holdings including drafted transfers and reserved cargo. Animals and mounts use separate limits. At 30,000 usable capacity, 300 units weighing 10 each require more than 1d profit on the next unit.

### Market Saturation Resistance

**What could the next unit sell for after we unload the stock we already carry?** The [Full Dump model](trade-saturation-experiment.md) previews selling every unreserved unit of one item. It compares the town's bid now (`B`) with its bid for one more unit afterward (`E`). Both quotes are on the selling side, so the buy/sell spread does not count as price impact.

With resale reference `R` and resistance `w` (100% = 1), the penalty is `R * max(0, 1 - E/B) * w`. At 100%, when the bid falls, the calculation simplifies to

```text
Estimated resale value of the next unit = R * E/B
Remaining margin = estimated resale value - purchase price - cargo penalty
```

If the bid halves and the reference is 32d, the default penalty is 16d. At 50% resistance it is 8d, and at 200% it is 32d. Zero disables market resistance. Villages and caravans use cargo resistance alone.

**Why demand cancels out.** For ordinary goods, let `D` be category demand and `S` the effective stock term `0.1 * supply + 0.04 * stocked value + 2`, including the next unit in the sale quote. Selling the stack increases that term by `dS`. Ignoring rounding and price clamps, and holding demand and the price multiplier `K` fixed during the preview, the [native price model](trade-saturation-experiment.md#rules-tested) gives

```text
B = K * (D / S)^0.6
E = K * (D / (S + dS))^0.6
E/B = (S / (S + dS))^0.6
```

Demand and any common multiplicative trade penalty cancel in the ratio. A fall from 60d to 45d therefore gives the same 25% impact as a fall from 140d to 105d. This separates how cheap the item is from how large your stack is relative to local supply. Demand still affects the quotes and can influence the resale reference. The game rounds prices and applies clamps, so cancellation is approximate in practice, especially for cheap goods like Grain.

**Lageta Planks.** The town asked 88d and offered 78d. With 24 Planks already owned, the logged penalty implies a bid of 57d after unloading them. At a 111.43d reference, the next unit was worth an estimated `111.43 * 57/78 = 81.43d`. After the 88d purchase and 0.07d cargo penalty, the margin was **-6.64d** despite the green 30% discount. Selling across several towns might yield more. The model assumes a single destination with similar relative price impact.

Both bids use the current draft stock. Purchased units leave the town before the preview adds them back. The reverse purchase check uses the projected post-sale market to represent a fresh visit.

Subtract the combined amount from ordinary purchase ranking, including rumor ranking, and from the gain available to fund a cargo swap. When choosing cargo to release, reduce the holding score by the pressure on the last unit. The monetary opportunity cost is the positive difference between expected future sale and the current quote. Resistance cannot authorize an ordinary sale. XP conversion checks only cargo saturation after permanent sales and before the temporary sale because it restores the same quantity. Any additional purchases face both checks. Reports retain actual prices.

### Cargo swap valuation

Read `[Swap seller skipped]` alongside `[Swap Evaluation]`. The first example for each stack and reason is logged separately for the current draft and hypothetical additional sales. `owned` includes draft transfers, `openingLedger` is the purchase record before this pass, and `trialSales` counts extra units considered only in a preview. `WouldRebuy` includes the next buy quote, signal and saturation. Check Core receipts before counting sales.

At Pen Cannoc on 2026-12-19 at 09:20:53, 146 of 224 untracked Grain sold for 1,190d in swaps. Conversion failed the buy threshold both before the swaps and on reentry with 78 Grain. The original log cannot establish the exact seller veto at 78. The planner now evaluates the 70 unreserved units remaining after swaps. The reentry quote was 10d against an 8d estimate, so this case still offers no conversion. Selling those units frees cargo but earns no purchase-ledger profit on them.

When a qualifying unit will not fit, all three stances can exchange several units from one or more stacks for it. A party already above the usable limit can replace equal weight. Only the weight of the new purchase needs covering in that case. Ordinary purchases cannot deepen the deficit.

The planner takes the lowest remaining profit per weight first and requotes each subsequent unit against simulated stock. It prefers to release additional cargo toward the Cargo Selectivity Threshold while the entire group fits the same opportunity-cost budget. Each seller must improve profit density, respect reserves and pass the reversal check. The merchant must afford the sales and player funds after sales must cover the buy. Sale proceeds alone need not fund it. This greedy search considers one stack per category and excludes the purchase category to avoid changing its quote. It can miss combinations. A valid single-unit swap can still qualify when a larger group fails.

For example, at Pen Cannoc a 136d Linen purchase had about 34.41d estimated gain after saturation. At 50% the **whole** sale group may give up at most 17.21d. Four hypothetical sales giving up 16d in total can release 40 weight for 10 incoming. This example does not establish that the live inventory had four eligible units.

Automatic cargo swaps use Core's exact exchange path. Core stages sales first, checks the remaining weight allowance after each purchase and undoes the exchange if quantities, gold or limits fail. This allowance ends with that exchange. The same-element requirement for staged XP conversions remains separate.

Expected Future Sale Premium defaults to 10% and ranges from 0 to 50%. A 100d market reference gives an expected sale of 110d. Selling for 105d gives up 5d. The cost must fit the Swap Opportunity Cost percentage of the replacement profit after saturation and leave a positive gain. The premium applies only to cargo swaps.

The [Swap Evaluation] log records every planned pair and the first block per item and reason in each buy pass for saturation or an insufficient swap advantage. Blocked rows may have no feasible seller. The sell side includes the remaining tracked quantity and average, the profit band under Vanilla Indicators, or the custom cost target and the lower of that target and expected resale (hybrid). Only expected resale drives the financial check. Match plans to confirmation logs before counting realized trades.

### Custom Thresholds

One buy multiplier and one sell multiplier apply at every cargo level. The former Good Buy ceiling affected Balanced purchases, conversions and reversal checks. The former Good Sell override only resolved conflicts outside towns. Neither slider remains.

In towns the reverse preview can veto a sale in every stance. At static merchants, if both sides qualify, Selective holds. Balanced can sell under cargo pressure. Aggressive favors a profitable tracked sale and otherwise requires cargo pressure for untracked goods. Each sale must first pass the ordinary threshold. All stances can swap cargo. Under Vanilla Indicators, Selective still needs a strong green purchase signal.

Liquidate remains an explicit exception. Food follows the selected category policy and ordinary sale rules. Zero swap opportunity cost disables swaps. The planner retains budget, cargo, category, same-stop exclusion and buy caps. See [candidate tests](../tests/TradeOptimizer.Tests/TradeBuyCandidateEvaluatorTests.cs) and [test instructions](testing.md).
