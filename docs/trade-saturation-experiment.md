# Inventory saturation experiments and field observations

December 2026 · Trade Optimizer 0.8.0 development through 1.0.0 playtesting · Core 0.7.1 · Native v1.5.7

## Why pass up Jewelry at 40% off?

During Trade Optimizer 1.0.0 playtesting at Lageta on December 20, the player
would have bought Jewelry on sight. The merchant showed strong green, the
tooltip showed a 40% discount, and a ninth unit would take only 10 weight.
The Aggressive planner passed. The visit ended with 563,794d spendable and
1,890 free weight. The interesting question was who would buy the ninth unit.

The 08:25:08 log recorded eight tracked units at an average cost of 517.73d,
a 315d asking price and a 260d bid. The historical cost explains the poor
sale signal. It plays no part in the following purchase calculation.

| Step | Result |
|---|---:|
| Estimate resale value from the bid and visible discount | 260 / 0.60 = 433.33d |
| Subtract the asking price | 118.33d potential margin |
| Infer the bid after selling all eight from the logged penalty | 162d |
| Apply the relative bid drop at 100% resistance | 433.33 x (1 - 162 / 260) = 163.33d |
| Add the inventory charge | 0.04d |
| Margin left on the ninth unit | **-45.04d** |

The simple check asks how much the next buyer might still pay **after
absorbing the eight units already in the bag**. Here the bid retains about
62% of its value. Applying that fraction to 433.33d leaves a marginal resale
estimate of 270d. The first unit can be a bargain even when the ninth looks
expensive. The planner needs only two local quotes to estimate this effect.

### What happened when we let the trader buy more?

Across 600 empty-start journeys of 30 towns, halving market resistance
raised average Jewelry purchases from 6.59 to 8.30. Sales rose from 2.81
to 2.88. **About 96% of the additional units were still in the bag at the
end.** Realized Jewelry profit increased by just 5.88d per journey. The
default trader bought fewer Jewelry units over the entire trip than the
player already held at Lageta.

That makes a strong case for checking market depth even with ample cargo
space. The replay cannot establish what would have happened to this particular
ninth unit. Velvet also shows why the distinction matters. Giving expensive
goods more room can pay when the trader can reach several buyers. See the
[item-level replay](../scripts/trade-benchmark/results.md#expensive-goods-and-the-ninth-jewelry-unit)
for the counterexample and the cost of liquidating in one town.

### Decision for 1.0.0

Keep Full Dump unchanged. The game's bid already responds to how much
stock the town can absorb. We tested whether expensive goods deserved
a smaller penalty on top of that. Across [45,000 simulations](../scripts/trade-benchmark/results.md#progressive-scaling-across-three-economies),
even the best three-town variant gained less than 0.4% on each route
length. All 24 variants reduced average one-town liquidation value on
both lengths. The default preserves the option to unload at a single
good market without needing a rule for which goods count as luxuries.

## Findings for the next design pass (earlier 0.8.0 experiments)

The simple full-stack dump is a credible candidate for production. Keep the
cargo-only rule as a control. Test the strength of the extra penalty independently
of XP conversion, which preserves cargo. The results below describe experiments.
The installed diagnostic build still executes the cargo-only planner.

A cheap purchase can be hard to unwind. Cargo resistance measures the space
already committed. Market resistance asks how much worse the next sale quote
would be if we sold our unreserved stock. Higher resistance can also enable a
sale. When repurchasing stops being attractive, the existing one-unit reverse
check no longer vetoes the sale. The new penalty alone never authorizes a sale.

## Rules tested

Let R be the resale reference (current for dump and depth, opening for value), q the available units after reservations,
B the merchant bid and E the next bid after selling q. Compare bids on the same
side of the spread. A stock update of q units on a simulated town market is
sufficient to obtain E. The endpoint drop is not the average loss on the sale.

| Variant | Marginal penalty in denars |
| --- | --- |
| Cargo | Resistance × min(1, owned weight / usable capacity) × unit weight / 10 |
| Value | Cargo plus R × min(1, q × item base value / 50,000) |
| Full dump | Cargo plus R × max(0, 1 − E/B) |
| Lookahead | Cargo plus the projected marginal bid loss across two favorable markets |

The trial used cargo resistance 10 and full strength additive market costs.
The value rule charges 10% at 5,000d. These are calibration choices.
For example, a 50% drop at a reference of 32d adds 16d to the next purchase's
required margin. A flat integer bid can conceal small changes or a price floor.

For ordinary trade goods the native base factor is proportional to
`(demand / (0.1 × supply + 0.04 × stocked value + 2))^0.6` inside its clamps.
Selling prices include the transferred item's value. The game adjusts category
stock by base value. See TownMarketData, DefaultTradeItemPriceFactorModel and
[the cloned market](../SettlementAutomationCore/Transactions/SimulatedTownMarketData.cs).
DefaultSettlementEconomyModel scales base demand with prosperity and adds a
luxury term above 3,000 prosperity for applicable categories. Demand smoothing
retains 85% of the previous demand per update.

Lookahead fits a normalized slope from B and E, re-anchors the curve at
T = 1.10 × R and assigns the next unit to the least loaded market. For q > 0
and positive falling quotes, the fitted slope is
`((B/E)^(1/0.6) - 1) × (T/B)^(1/0.6) / q`. The loss is
`T × (1 - (1 + slope × floor(q / horizons))^(-0.6))`.
The diagnostic defaults were 2, 3 and 5 markets for Aggressive, Balanced and
Selective. The benchmark uses two. A projected market count to R is a proxy.
Actual stops also depend on perks, cost basis, reverse checks and merchant gold.

## What the live comparison established

The diagnostic compared the pre-refactor planner at 5621d8b with 14d30af,
then simulated additional variants on separate clones. Only the current plan
was submitted to Core. Use the visit ID to match TradeOptimizerComparison_Log
with TradeOptimizer_Log and confirm actual fills in SettlementAutomationCore_Log.
SIGNAL separates category band, tooltip percentages and actual quotes.
DEPTH includes the opening, current and simulated dumps against one fixed market.
The alternative plans share the player's opening inventory at every stop.

* Jalmarys, 19 December 14:37:03, visit 05dc46760a. The 35 signal and dump
  records reconciled with inventory and receipts. 348 surplus Grapes moved
  the bid from 30d to 5d. 352 Meat moved it from 33d to 14d. Despite similar
  weights, the drops were 83% and 58%.
* Rhotae, 14:48:23, bef835fec2. Cargo bought 68 Grapes on a 50% discount.
  Value bought 64. Dump and depth held. The alternatives also proposed selling
  22 Planks instead of six because the reverse purchase lost its appeal.
* Diathma, 14:59:49, 71db788713. Cargo held 425 Grapes and bought another
  34 Cheese. The alternatives sold 16 Grapes and bought no Cheese.
* Marunath, 15:10:28, 73508961e6. Cargo and value converted 59 Meat for 194d
  spread. Dump and depth skipped it. Reconsider charging a purchase penalty
  when the conversion restores the same goods.

**Do not sum alternative profits across live visits.** At Amitatys, 14:42:43,
the player started with 35 Felt. Cargo bought 54, value nine, dump 26 and
depth 24. At Rhotae all three alternatives proposed selling 72, even though
their independent holdings would have been only 44, 61 and 59. They also
proposed selling 75 Beer with only 47, 36 and 37 available after the observed
one-unit reduction and eight reserved. Repeated visits can count the same
sale opportunity again. These discrepancies motivated independent portfolios.

## Saneopa regression and replay correction

At 21:31:47 on 19 December, Aggressive started with 38 Grain, eight reserved.
Core confirmed purchases of 93, 93 and 85 at 7d over three entries. The
fourth visit held at 309. The former preview sold projected holdings into
opening stock, counting purchases twice. The corrected preview uses the
current draft for both bids. Buying 93 removes 93 from town before the
123 surplus units return, leaving the same net addition of 30 as at entry.
The regression uses a synthetic 6d to 5d bid step inferred from the logged
penalty. On the live replay at 21:48:35, Core confirmed a single purchase
of 178 Grain at 7d each (1,246d), taking holdings from 131 to 309. At
21:48:44 the planner held at 309 with 282 tracked and 27 untracked. Both
passes rejected the next unit at the same −0.0026d adjusted margin.
The original 38-unit save was unavailable for a live replay.

## Independent portfolios

The results below and the paired tables were rerun after correcting both
dump and depth to use projected stock and the current reference. The
historic live shadow observations above used opening stock. All 24 cargo
and value row means matched the earlier results.

See the [replay method](../scripts/trade-benchmark/README.md) and
[complete paired results](../scripts/trade-benchmark/results.md). Use the
three December 16 and 19 settlement exports, seed 42, 100 runs, ten stops.
Run each save once with complete available goods and once with --common.
Four route types and four models give 9,600 portfolios and 96,000 trade stops.
No town repeats. No updates for caravans, consumption or travel occur.

The table averages the three geographic styles excluding random. Each cell
is the change in cash plus the change in surplus liquidation value across
three unseen markets, in denars. Starting stock is valued in the same markets.

| Trade skill | Initial free weight | Cargo | Value | Dump | Depth |
| --- | ---: | ---: | ---: | ---: | ---: |
| 18 | −121 | 5,822 | 6,158 | 6,525 | 6,540 |
| 56 | −1,456 | 6,627 | 7,038 | 7,228 | 7,239 |
| 273 | 33,022 | 17,109 | 20,932 | 22,865 | 22,056 |

The trading-only character bought 3,162 units and resold 402 on average
under cargo. Dump bought 1,962 and resold 381. Depth bought 1,632 and
resold 377. Count opening surplus first. Dump beat depth on 277 of 300
geographic routes for this save. The common 16-good basket preserved the
ranking by save. **Changing the endpoint matters.** With only one unseen
liquidation market, depth led on all three saves. The Trade 273 results
were 20,157d for depth and 18,633d for dump.

The offline trader approximates the game's marginal prices, uses common
tooltip thresholds and omits swaps, perk-specific decisions and conversion.
The three saves differ in starting inventory, wealth, prices and capacity.
This does not isolate the effect of skill. Neither terminal valuation charges
travel time or limits merchant cash. Use these results for model selection,
not as a forecast of realized campaign income or XP.

## Prosperity snapshots verified on 19 December

The 15:50:16 UTC export matches the 13:48:07 Trade 273 save. The 15:51:09 export matches the 13:47:34 Trade 56 save. Both pairs have identical campaign time, party data and market records for all 53 towns. Both new exports contain 53 positive town prosperity values and zero export errors. Join earlier routes by save and settlement ID. The Trade 18 export has no matching prosperity snapshot.

| Trade skill | Lowest | Median | Highest |
| --- | ---: | ---: | ---: |
| 273 | Tyal 1,270 | 4,114 | Sanala 6,625 |
| 56 | Odokh 1,466 | 3,986 | Ortysia 7,852 |

These snapshots support grouping results by prosperity without changing the original routes or quotes. The captured market data already reflects local conditions. Avoid applying a second prosperity multiplier to observed prices or demand.

## Deferred question about shallow towns

Full Dump measures local liquidity. In a shallow town, a steep projected
bid drop can make a repurchase unattractive and lift the reverse-buy veto
on an otherwise eligible sale. A large stack could then sell profitably
in a town where the same goods are unusually cheap by world standards.
Each unit still has to qualify. The preview itself sells nothing.

The Tier 2 merchant band compares category price factors against other
towns. The tooltip compares the item's neutral price against all towns,
including this one. Both describe relative price. Even agreement on a
strong discount gives little evidence about how many units another town
could absorb. The expectation that towns tend toward prosperity levels
their bound villages can sustain is a campaign hypothesis. These static
exports cannot establish long-term growth or a hard prosperity cap.

Leave the rules unchanged. Revisit if repeated large sales in strongly
green markets clear the reverse-buy veto only with market resistance
enabled. Compare the proceeds with what the same units could fetch along
the next stops, accounting for falling bids and the cargo space freed.

## Roadside caravan and village tests

### Muinser the Silversmith, 19 December 15:17:28

Both perks were active. The caravan log says settlement=none, merchantRows=2,
colored=0, categoryAverages=0. Hardwood showed an 18d ask, an 8d bid,
merchant row 0, player row −1 and 60 owned with 53 tracked at 10.99d.
The crafting category blocked buying. Butter independently failed its reference
check. Neither failure establishes a cargo veto.

SPItemVM.UpdateProfitType initializes the row to zero and exits the merchant
branch without a current village or fortification. The player's profit row
compares their bid against recorded cost independently. A low bid from the
caravan cannot turn the merchant row red. InventoryLogic.CurrentSettlementComponent
comes from Settlement.CurrentSettlement. ItemMenuVM falls back to the nearest
town to the main party on the road. TownHelpers.CalculatePriceDeviationRatio
compares that town's neutral item quote to the mean across all towns.

The screenshot's 61% discount therefore describes the nearby town's relative
price. Dividing the caravan ask by 0.39 does not recover the world average.
The visible Marunath sale rumor at 36d implies 18d gross upside on a first
unit bought for 18d if still available. Even a fresh rumor cannot establish
a sale at that price for all 249 units. A future test could compare the live ask
with visible destination bids and verify them on arrival. Keep stale settlement
state out of the decision. No caravan or village rules changed in this study.

### Felt from Marunath to Dunglanys, 19 December

Marunath sold the player 58 Felt for 5,121d at 15:10:28. Diantogmail, Imlagh,
Morihig and Aster each bought nine at 104d between 15:13:19 and 15:13:40.
Each purse finished below 104d. Diantogmail started with 1,028d and the
others with 1,000d. The villages paid 3,744d and released 360 weight.
Dunglanys bought the last 22 for 3,455d at 15:13:46. Total receipts were
7,199d and the trading gain was 2,078d before travel expenses.

Dunglanys had 63,751d, an opening bid of 182d, a last sale at 137d and a
post-sale bid of 136d. Estimate the alternative by fitting the unclamped
native curve above at fixed demand and penalty. For each unrounded opening
bid x in [182,183) and post-sale bid y in [136,137), sample both at 0.005d
intervals. Set k = ((x/y)^(1/0.6) − 1) / 22. Price unit i from zero as
floor(x / (1 + k × i)^0.6). Keep curves with unit 21 at 137d and first
22 totaling 3,455d. The 1,155 matching grid points give **7,645–7,670d**
for 58 units, 446–471d above the mixed route. The last bid falls to 101–102d.
This is a conditional estimate, not a confidence interval. The extra units
were never sold there. Native rounding, intervening market changes and the
optimizer's stopping rules could change the result.

The much smaller benefit of combining markets appears at the tail. Selling
53–54 units to Dunglanys first and the last four or five at 104d would
beat the town-only estimate by 3–7d across the fitted curves, assuming a
village was still accessible. Only two to four units strictly beat the town
bid. The rest tie. This says little about another town with shallower demand.
