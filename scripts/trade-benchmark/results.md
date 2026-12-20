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
