# Three-save benchmark

Mean change in portfolio value in denars using the three-town mark. Each row covers 100 paired ten-stop routes with seed 42. The two baskets use the same routes. See [method and limitations](README.md).

| Trade skill | Goods | Route | Cargo | Value | Dump | Depth |
|---|---|---|---:|---:|---:|---:|
| 18 | 20 | regional | 5796 | 6077 | 6431 | 6451 |
| 18 | 20 | balanced | 6033 | 6354 | 6693 | 6688 |
| 18 | 20 | international | 5636 | 6043 | 6450 | 6481 |
| 18 | 20 | random | 5912 | 6399 | 6767 | 6765 |
| 56 | 22 | regional | 7149 | 7499 | 7672 | 7694 |
| 56 | 22 | balanced | 6439 | 6879 | 7098 | 7102 |
| 56 | 22 | international | 6295 | 6737 | 6912 | 6921 |
| 56 | 22 | random | 8113 | 8566 | 8773 | 8787 |
| 273 | 24 | regional | 15439 | 19681 | 21520 | 20646 |
| 273 | 24 | balanced | 16369 | 20070 | 21793 | 20895 |
| 273 | 24 | international | 19517 | 23044 | 25281 | 24625 |
| 273 | 24 | random | 20109 | 22903 | 24943 | 23818 |
| 18 | 16 | regional | 4118 | 4321 | 4733 | 4743 |
| 18 | 16 | balanced | 4287 | 4485 | 4875 | 4883 |
| 18 | 16 | international | 3978 | 4254 | 4713 | 4787 |
| 18 | 16 | random | 4200 | 4527 | 4851 | 4847 |
| 56 | 16 | regional | 5275 | 5346 | 5464 | 5475 |
| 56 | 16 | balanced | 4647 | 4765 | 4939 | 4945 |
| 56 | 16 | international | 4812 | 4868 | 4983 | 4986 |
| 56 | 16 | random | 6043 | 6160 | 6317 | 6320 |
| 273 | 16 | regional | 12330 | 14593 | 15880 | 15337 |
| 273 | 16 | balanced | 12387 | 14624 | 15691 | 15121 |
| 273 | 16 | international | 14981 | 16868 | 18384 | 18033 |
| 273 | 16 | random | 14345 | 15965 | 17306 | 16579 |

## Full Dump resistance sweep

Mean three-town gain in denars over the same 300 geographic routes per save, using the full basket. Seed 42, 100 routes per style, ten stops. Cargo resistance stays at 10. The random control is excluded. Repeat the benchmark command with `--sweep` and separately with `--discount-test` in different output directories. The latter charges 75% at rounded discounts of at least 30%, otherwise 100%.

| Resistance | Trade 18 | Trade 56 | Trade 273 |
|---|---:|---:|---:|
| 0% | 5822 | 6627 | 17109 |
| 25% | 6040 | 6900 | 18053 |
| 50% | 6249 | 7088 | 21140 |
| 75% | 6433 | 7185 | 22770 |
| 100% | 6525 | 7228 | 22865 |
| 125% | 6533 | 7242 | 22332 |
| 150% | 6501 | 7232 | 21588 |
| Discount test | 6446 | 7209 | 22719 |

## Relative, absolute and geometric Full Dump costs

[Full sweep by route and save](normalization.csv). Pass `--normalization` to
`walk.py` with the same inputs as above. Use distinct output directories.
The five snapshots contain three distinct party and market inputs. The
later Trade 56 and 273 exports exactly duplicate the earlier replay inputs.
Each unique save contributes 100 paired routes per style and 28 settings
per route. The geographic rows pool the three nonrandom styles.

Multiply the fractional bid drop by the following basis and the slider fraction.

- Relative uses the current resale reference.
- Absolute uses the current bid, giving the denar drop.
- Hybrid uses the geometric mean of bid and reference.
- Discount-only uses the lower of bid and reference. This differs from the
  earlier binary 30% experiment. All simulator offers already require a
  discount above 20%, so this matched absolute on every paired route.

At 100% in Trade 273, switching from relative to absolute added 406 purchases
and only 3.5 resales per route on average. Net accumulation increased by 403
units. Three-town gain fell 544d and one-town gain fell 3,957d. The simulator
uses fixed town snapshots, no swaps or perk-specific selling, and a ten-stop
horizon. Its results cannot measure the effect of changing swap seller scores.

CSV values are per-route means except for the 90th percentile of closing
Grapes and the count of routes beating relative 100% on the three-town mark.
`three` and `marked` include terminal liquidation over three towns and one
town respectively. `cash` is the cash change alone. `resold` counts units
bought and subsequently sold, assigning sales to opening stock first.
`net_units` is purchases less all sales in the simulated basket. Grape sales
include sales from opening stock. Zero credited grape resales does not mean
no grapes sold. Peak includes starting holdings.

## Empty start over 30 towns

Would a trader with plenty of room and cash benefit from buying more?
Each portfolio started with 50,000 free weight, 1,000,000 denars and no goods.
We kept each save's quotes and eligible basket. We ran 100 paired routes
(seed 42 onward) per economy, route style and resistance pair. Towns never
repeat. The [full results](empty-start.csv) include the random control.
The table averages the three geographic styles across three economies,
900 journeys per row. Inventory resistance is 10 except in the last row.

| Inventory | Market | Bought | Sold | Realized profit | Three-town gain | Ending units | Ending grapes | Routes reaching capacity |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 10 | 0% | 5660 | 1349 | 25564 | 31401 | 4311 | 105 | 338 |
| 10 | 25% | 5384 | 1353 | 25735 | 33596 | 4032 | 94 | 221 |
| 10 | 50% | 4883 | 1348 | 26012 | 39082 | 3535 | 78 | 62 |
| 10 | 75% | 4408 | 1338 | 26061 | 41685 | 3070 | 68 | 13 |
| 10 | 100% | 4035 | 1323 | 25827 | 41933 | 2712 | 60 | 1 |
| 10 | 125% | 3714 | 1306 | 25374 | 41074 | 2408 | 52 | 0 |
| 10 | 150% | 3464 | 1284 | 24752 | 39679 | 2180 | 48 | 0 |
| 0 | 100% | 5116 | 1375 | 25962 | 41865 | 3740 | 61 | 215 |

Realized profit counts completed resales at moving average cost. Three-town
gain adds the estimated liquidation value of remaining tradable goods to
the change in cash. The two measures answer different questions and should
never be added together. Each unit weighs 10.

Keep inventory resistance at 10 and market resistance at 100%. Reducing
market resistance to 75% produced the highest realized profit but added
only 15 sales for 373 extra purchases on average. The three-town estimate
favored 100% by 248d overall. The Trade 273 save slightly favored 75%
(66,310d versus 66,051d). Skill and economy vary together across saves.
Disabling inventory resistance at 100% barely changed estimated gain while
raising the number of journeys reaching capacity from 1 to 215.

These are estimates from static markets. The simulation omits replenishment,
swaps, conversions and perk-specific sales. See the [method](README.md)
for the command and limitations. Repeat with inventory cost 0 in a separate
output directory for the second half of the sweep. CSV values are means
except for the run count and number of journeys that reached capacity.

## Expensive goods and the ninth Jewelry unit

The [Lageta field observation](../../docs/trade-saturation-experiment.md#why-pass-up-jewelry-at-40-off)
prompted a check for profitable purchases lost to market resistance.
We repeated the empty-start protocol above with inventory resistance 10,
using the Trade 56 and 273 snapshots with complete Jewelry data. Each
setting covers 600 journeys across the three geographic styles. Only Trade
273 had complete Velvet quotes, so Velvet has 300 journeys. All 4,200
ordinary sweep runs matched the previous portfolio results exactly.
Three additional experimental variants brought the total to 6,000 runs.

### Turnover per 30-town journey

Profit counts completed resales at moving average cost. The last two
columns each estimate the full gain including remaining stock, assuming
either one liquidation town or the best available marginal bids across
three. Units and denars are route means, including routes with no trades.

| Good | Resistance | Bought | Sold | Left | Profit | One town | Three towns |
|---|---:|---:|---:|---:|---:|---:|---:|
| Jewelry | 0% | 8.73 | 2.88 | 5.84 | 647.43 | 481.55 | 957.96 |
| Jewelry | 25% | 8.74 | 2.88 | 5.85 | 647.77 | 486.8 | 962.86 |
| Jewelry | 50% | 8.3 | 2.88 | 5.42 | 649.19 | 542.68 | 978.42 |
| Jewelry | 75% | 7.36 | 2.84 | 4.52 | 647.2 | 618.6 | 978.87 |
| Jewelry | 100% | 6.59 | 2.81 | 3.79 | 643.31 | 664.53 | 963.78 |
| Jewelry | 125% | 5.94 | 2.7 | 3.24 | 624.07 | 665.98 | 922.99 |
| Jewelry | 150% | 5.48 | 2.64 | 2.84 | 613.93 | 672.73 | 896.92 |
| Velvet | 0% | 19.6 | 5.78 | 13.82 | 969.19 | 935.18 | 1746.0 |
| Velvet | 25% | 19.87 | 5.78 | 14.09 | 969.62 | 931.42 | 1757.74 |
| Velvet | 50% | 18.3 | 5.8 | 12.5 | 979.58 | 1046.04 | 1776.03 |
| Velvet | 75% | 15.55 | 5.83 | 9.72 | 995.24 | 1168.21 | 1736.97 |
| Velvet | 100% | 13.3 | 5.65 | 7.65 | 973.82 | 1184.27 | 1636.04 |
| Velvet | 125% | 11.43 | 5.41 | 6.02 | 937.05 | 1148.78 | 1508.87 |
| Velvet | 150% | 10.12 | 5.17 | 4.95 | 900.35 | 1102.4 | 1401.7 |
| Tools | 0% | 262.72 | 27.45 | 235.27 | 2878.07 | -3666.5 | 2006.09 |
| Tools | 25% | 262.0 | 27.47 | 234.53 | 2882.86 | -3514.25 | 2138.93 |
| Tools | 50% | 195.59 | 28.02 | 167.57 | 2960.6 | -111.8 | 4109.34 |
| Tools | 75% | 138.0 | 28.04 | 109.97 | 2996.83 | 2044.26 | 4943.48 |
| Tools | 100% | 103.98 | 27.2 | 76.78 | 2956.73 | 2853.89 | 4956.16 |
| Tools | 125% | 82.67 | 25.32 | 57.35 | 2823.33 | 3052.53 | 4675.55 |
| Tools | 150% | 68.54 | 22.94 | 45.6 | 2627.48 | 2995.17 | 4318.71 |
| Silver Ore | 0% | 25.86 | 4.17 | 21.69 | 292.64 | 122.55 | 669.21 |
| Silver Ore | 25% | 25.46 | 4.14 | 21.32 | 294.2 | 164.2 | 696.31 |
| Silver Ore | 50% | 25.28 | 4.12 | 21.16 | 294.87 | 179.84 | 706.07 |
| Silver Ore | 75% | 23.89 | 4.12 | 19.77 | 296.99 | 247.52 | 734.63 |
| Silver Ore | 100% | 22.23 | 4.12 | 18.11 | 299.15 | 311.24 | 753.09 |
| Silver Ore | 125% | 20.25 | 4.12 | 16.13 | 302.11 | 366.27 | 757.61 |
| Silver Ore | 150% | 18.35 | 4.1 | 14.26 | 303.56 | 407.12 | 750.76 |

At 50% resistance, Tools purchases nearly doubled for less than one extra
sale per journey. Silver Ore earned slightly less realized profit. Velvet
was the strongest exception. At 50% it beat the default on the three-town
measure on 265 of 300 routes, lost on 18 and tied on 17. Most of that
advantage depended on the value assigned to unsold Velvet.

### Would a discount on resistance for expensive goods help?

We held resistance at 100% elsewhere. The two luxury variants used 75% or
50% for base values of at least 500d (Jewelry and Velvet). Progressive
scaling multiplied resistance by `min(1, sqrt(250 / base value))`, giving
Jewelry about 61% and Velvet 66%. This also affected Fur and Oil.
These were exploratory variants in an offline copy of the simulator.
The shipped settings and the standard benchmark sweep are unchanged.

| Variant | Realized profit | One town | Three towns | Three-town wins / losses / ties vs default |
|---|---:|---:|---:|---:|
| Default | 30879.31 | 29803.6 | 50127.76 | - |
| Luxury 75% | 30893.92 | 29749.44 | 50193.57 | 350 / 110 / 140 |
| Luxury 50% | 30888.04 | 29610.59 | 50214.13 | 369 / 147 / 84 |
| Progressive | 30918.64 | 29589.58 | 50249.98 | 465 / 130 / 5 |

Progressive scaling gained 39d in completed trades and 122d on the
three-town measure per journey, while the one-town estimate fell 214d.
The frequent three-town wins amount to about 0.24% more portfolio gain.
For a player with uncertain future destinations, the default remains a
reasonable compromise. These paired routes reuse two static economies and
do not measure the live planner's perk-aware selling or swaps.

The [item results](item-resistance.csv) and [portfolio results](portfolio-resistance.csv)
include each save separately. Rows labeled `both` pool only goods present in
both baskets. Wins and losses count paired three-town differences exceeding
0.01d in either direction. All other performance columns are per-route means.

## Progressive scaling across three economies

**Decision for 1.0.0. Keep Full Dump at the configured resistance for every
commodity.** The best three-town result gained less than 0.4% on either
journey length. Every variant reduced average one-town liquidation value
on both lengths. The extra purchases rarely led to another sale.

### Method

Starting from inventory resistance 10 and market resistance 100%, we
multiplied the market penalty by `min(1, (pivot / base value)^exponent)`.
Goods at or below the pivot kept the full penalty. We crossed pivots of
100, 150, 200, 250, 300 and 400 denars with exponents of 0.25, 0.5, 0.75
and 1. The unscaled control and 24 variants shared the same routes.

Each model ran 100 seeds starting at 42 for each of three geographic route
styles and three saves, with the full eligible basket for each save.
Ten-stop journeys began with the save's inventory, capacity and gold.
Thirty-stop journeys began empty with 50,000 capacity and 1,000,000d.
That gives 900 paired journeys per model and starting condition, or 45,000
simulations. The random control was excluded. This extends the earlier
two-save comparison to Trade 18, whose eligible basket excludes Jewelry
and Velvet. Differences between the two protocols also reflect starting
resources and inventory, so they cannot isolate the effect of trip length.

### Results

Mean changes from the unscaled control in denars per journey. Realized
profit covers goods bought and resold along the route. The two liquidation
measures include cash changes and the change in surplus cargo value.

| Stops | Selection | Pivot | Exponent | Realized | Three towns | One town |
|---:|---|---:|---:|---:|---:|---:|
| 10 | Best three-town gain | 150 | 0.25 | +11.51 | +21.69 | -236.46 |
| 10 | Original proposal | 250 | 0.5 | +0.04 | +6.45 | -72.77 |
| 10 | Best realized profit | 100 | 0.75 | +28.31 | -464.06 | -1,877.19 |
| 30 | Best three-town gain | 200 | 0.5 | +90.59 | +144.52 | -608.70 |
| 30 | Original proposal | 250 | 0.5 | +42.67 | +107.17 | -138.13 |
| 30 | Best realized profit | 150 | 0.75 | +145.36 | -227.64 | -2,839.34 |

On the long routes the best three-town variant bought 25.82 more units
and sold 1.53 more on average. It tied up an additional 2,603d in net
spending for a 145d improvement over the default three-town gain of 41,933d.
With only one liquidation market, the estimated gain fell by 609d from
23,917d. The original proposal won 727 of 900 three-town comparisons,
yet added just 107d per journey. A frequent advantage can still be small.

The winners were selected on the same routes used to measure them. These
are exploratory estimates from three static economies. The small upside,
dependence on several future buyers and different winning parameters across
protocols leave little reason to add a pivot or exponent to the planner.

[Full parameter search](progressive-scaling.csv) includes breakdowns by
save and route style. Model names give pivot and exponent. Default rows
report absolute means. Other rows report paired changes from default.
`marked` is the one-town measure. Wins and losses count changes in the
three-town measure exceeding 0.01d in either direction. The remaining
routes tied. Aggregate rows overlap the breakdowns.
