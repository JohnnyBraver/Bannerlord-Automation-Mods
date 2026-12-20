# Offline trade benchmark

The [experiment notes](../../docs/trade-saturation-experiment.md) connect the replay results to live trades and explain the limits of each model.

Run with Python 3.10+ and Core's settlement export. Load a campaign, run
`settlement_automation.export_settlements` without filters, and retain the matching
SandBox map. No game process is needed during replay.

```powershell
python scripts/trade-benchmark/walk.py $snapshot --map $settlementsXml --runs 100 --stops 10 --seed 42 --out .tmp/walk
python scripts/trade-benchmark/walk.py $snapshot --map $settlementsXml --empty-start 50000 1000000 --inventory-cost 10 --runs 100 --stops 30 --seed 42 --sweep --out .tmp/empty30
python -B scripts/trade-benchmark/test_walk.py
```

Use a separate output directory per save. The console prints mean three-town
gains in cargo, value, dump, depth order. Use --common to restrict the basket
to 16 goods available across the three December snapshots. Otherwise the
simulator selects all supported goods with complete inputs across every town.
Goods outside this set remain fixed cargo. Each supported good weighs 10 and
occupies its own category. Verify item values against SIGNAL logs for other game
versions. The snapshot lacks item definitions.

## Design

The same seed and sorted town IDs give each model the same starting town,
itinerary and valuation markets. Each journey starts fresh with the save's
inventory, cash, occupied weight and capacity. Positions carry through the
journey independently. Regional routes favor two nearby candidates in a cluster
around the start. Balanced destinations use distance ranks 3 to 12. International
destinations come from the ten farthest remaining towns. Geographic legs visit
intermediate towns with forward progress and a cumulative 12% detour allowance.
The last leg can end before the chosen destination. Random is an unrestricted
control. Distance uses map coordinates, ignoring terrain, access and travel time.
Each town appears once at most. There is no simulated economy tick.

The benchmark isolates saturation in a simplified common trader. It uses
the save's opening quotes, the game's ordinary commodity price factor and a
midpoint estimate of rounding to reprice each unit. Neutral price estimates
use a 6% penalty. Sell above a 30% premium, then greedily buy below a 20%
discount by estimated net margin. World means update after each stop.
Reserve eight units of each food. Available money, merchant stock, merchant
cash and remaining cargo limit actual transactions. Starting overload is allowed.
No perks beyond what opening quotes reflect, XP, ledger, swaps, conversion,
rumors, party changes, animal trading, travel costs or replenishment are modeled.

Use `--empty-start CAPACITY GOLD` to clear all starting cargo while retaining the
save's market quotes. `realized_resales` tracks proceeds minus moving average
purchase cost on goods bought and resold during the route. Opening goods sell
first above the food reserve and contribute no realized profit to this column.

Cargo resistance defaults to 10. Alternatives add one penalty to cargo.
Value charges 10% of reference per 5,000d of surplus base value, capped at 100%.
Dump charges reference times the fractional decline after selling all surplus
into the current draft market. Dump and depth use the current reference and quote bids at the current stock delta and that delta plus surplus. Depth fits this decline to a hypothetical 10% premium
and spreads inventory across two markets. These are experimental proxies.
The script is independent of the temporary in-game comparison build.

## Reading results

* results.csv contains paired run IDs, route, distance, transaction counts,
  cash delta and changes in total portfolio value. full counts stops with
  no remaining whole slot. marked averages immediate liquidation at each
  unvisited town. three averages optimal splits into groups of three unseen
  towns, ignoring any incomplete final group. Both include price impact and
  value the opening and closing surplus in the same markets. These terminal
  valuations ignore merchant cash, travel and sale thresholds. base_mark uses
  fixed base values. None measures realized trade XP.
* turnover.csv records purchases and resales per item. Sell opening surplus
  first, then count sales from new purchases. An unsatisfied food reserve
  absorbs new purchases before resale. Items without purchases have no row.
* first-route.json records each step of run zero for each model and route
  style. Positive quantities are purchases. Negative quantities are sales.

Compare models within each save and route. Averages across different characters
also reflect different opening wealth, cargo and prices. Sampling more routes
does not create more independent economies.
