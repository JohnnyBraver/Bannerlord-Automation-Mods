# Trading stance experiments

Design notes after `c26e7c8`. The installed behavior is documented in [Trade Optimizer mechanics](trade-mechanics.md). No settings changes, renames or parameter values have been approved. Selective below is a working name for the current Max Profit stance.

## What should make a trader hold?

The player knows where they expect to travel. The planner only sees the current trade. Use stance to express how likely the player thinks it is that waiting will bring a better opportunity. All three seek profitable trades under the same gold, cargo, time and information constraints.

* **Selective** assumes wide travel and access to exceptional markets. Favor high returns on capital, but check how long capital stays tied up and whether bulky goods crowd out better trades.
* **Balanced** assumes incidental travel and occasional long stays in one area. Keep it useful without route planning, including when repeated looting concentrates one item. The current two-way hold is the baseline.
* **Aggressive** assumes repeated visits to nearby markets. Accept smaller profitable swings, resist regional accumulation and realize profit and XP sooner. Leaving the region should allow a quick sell-off if prices improve. Buying more of everything would defeat this purpose.

An unchanged ordinary town trade should converge under the **same stance**, without remembering visits. Switching stances may trigger trades in either direction. Keep the fresh reverse-quote check, including after the last tracked unit is sold and its cost signal disappears. Test the whole resulting inventory on reentry as well as each individual transfer. Check explicit XP conversion, liquidation and per-visit limits separately.

## Amitatys evidence

Compare automatic entries on 2026-12-18 at 21:26:32 and 21:38:50 in TradeOptimizer_Log.txt and SettlementAutomationCore_Log.txt. Same save, Aggressive, Vanilla Indicators, Tier 1 only, usable capacity 28,404. The later buy pass reported 96% fullness. The earlier run sold 292 units for 14,605d and repurchased goods on reentry. The fixed run sold 118 units for 7,537d and 9 tools for 1,887d on the first entry. No purchases or trades on either subsequent entry.

The following are the first rejected marginal sales in the fixed run. Replacement is the projected fresh buy after selling one more unit. Prices are denars. The reference is the mod's estimate and may be more precise than the player's information.

| Item | Opening owned | Cost | Reference | Sell | Replacement | Units sold in fixed run |
|---|---:|---:|---:|---:|---:|---:|
| Clay | 561 | 10.18 | 16.89 | 12 | 14 | 20 |
| Grapes | 230 | 22.83 | 31.96 | 26 | 30 | 9 |
| Wine | 123 | 78.78 | 118.65 | 95 | 107 | 3 |
| Planks | 80 | 86.17 | 122.69 | 98 | 110 | 12 |
| Pottery | 66 | 76.56 | 112.42 | 91 | 101 | 10 |
| Flax | 60 | 8.63 | 14.24 | 11 | 14 | 0 |
| Raw Silk | 54 | 21.69 | 34.85 | 28 | 32 | 4 |
| Fur | unknown | 173.7 | 231.69 | 187 | 208 | 0 |

Flax illustrates the conflict. Selling at 11d realizes about 27.5% over cost. Buying at 14d leaves only 0.24d to the estimated reference. Buying one also projects a qualifying sale at 12d. Of 60 units, 59 were tracked. A rule that favors realizing XP must still explain why the **next** visit would decline the purchase with no tracked units left. Raw Silk offers more estimated replacement upside at 32d. Can we distinguish those opportunities using only what the player sees?

## Exploratory arithmetic

For each marginal unit, estimate future sale value as reference × (1 + premium). Estimate holding value as future sale value × (1 − waiting discount) − saturation. Saturation in denars is resistance × min(1, owned × unit weight / usable capacity) × unit weight / 10. Recalculate after each unit. In the sales experiment, sell only while the offer exceeds holding value and the observed profitable sale sequence continues.

| Parameter | Selective | Balanced | Aggressive |
|---|---:|---:|---:|
| Expected sale premium tested | 20% | 10% | 0% |
| Saturation resistance tested | 5d | 10d | 20d |
| Minimum expected purchase return to test next | 25% | 15% | 5% |
| Maximum cargo pressure discount to test next | 20% | 25% | 30% |

The last two rows were **not** used in the sweep. The table below shows estimated units sold and gross receipts under a common flat waiting discount.

| Discount | Selective | Balanced | Aggressive |
|---|---:|---:|---:|
| 0% | 0 / 0d | 0 / 0d | 9 / 117d |
| 5% | 0 / 0d | 0 / 0d | 37 / 1,357d |
| 10% | 0 / 0d | 0 / 0d | 85 / 3,826d |
| 15% | 0 / 0d | 23 / 1,368d | 137 / 7,401d |
| 20% | 8 / 712d | 79 / 4,796d | 176 / 10,556d |
| 25% | 45 / 3,170d | 112 / 8,493d | 243 / 13,222d |

At 20%, estimated realized profits were 143d, 850d and 1,685d respectively, against about 1,547d in the fixed run. The estimates interpolate declining integer quotes between recorded prices while matching observed quantities and receipts. They assume 10 weight per unit and use a small illustrative Fur stock of four. The logs lack a full marginal price trace. All models drew from the same observed Aggressive sales. This isolates valuation but omits stance-specific eligibility, subsequent buys, reverse checks, swaps and XP conversion. It cannot establish convergence or profit per campaign day.

The undiscounted model barely trades. A flat 20% discount simply turns the three premiums into effective holding multipliers of 0.96, 0.88 and 0.80. Avoid separate controls for terms that always cancel or combine. Test continuous cargo pressure against both empty and full parties. Avoid counting the same cargo cost again in swaps. At 1,032 Grain and an 8d quote even Selective has only about 0.43d estimated upside after saturation before waiting costs. Check whether the required return justifies that cargo.

## Open question — translating estimates into visible decisions

Before tuning numbers, compare the numerical model above with a version limited to visible evidence under Vanilla Progression. Treat the precise estimate as a research benchmark. A green eligibility gate alone cannot prevent hidden precision from deciding the last unit, ranking a purchase or changing a swap.

| Available evidence | Candidate decision rule | What to verify |
|---|---|---|
| No perks | Use displayed town discount or premium where shown. Treat neutral as a band. Use executable quotes, visible stock, gold and cargo. | Never infer a tracked profit or distinguish two hidden deviations inside the same visible band. |
| Tier 1 | Use the game's sale color on each drafted unit and the observable transition to untracked goods. Keep the ordinary town tooltip for buys until Tier 2. | Check when a color change actually identifies exhaustion versus a price change. A profit band alone does not reveal an exact historical average. |
| Tier 2 | Use the game's merchant category indicator for buys, including changes during drafting. Keep sale evidence separate. | Compare category bands with the item tooltip. Avoid silently substituting an exact global price for a color. |

One candidate is to let stance choose which visible bands justify action at low and high cargo pressure. Where a displayed rounded percentage supports a range of values, test whether the decision holds across that range. For ambiguous cases compare holding with a tie-break based on visible cargo concentration. Keep rumors advisory and test missing data separately. Custom thresholds and All Trade Information are independent choices.

**Fairness test.** Freeze all visible evidence and vary hidden cost, market reference or ledger size within the indistinguishable range. Compare direction, marginal quantity, ranking, funding, swaps and projected reversal. Record the first differing decision. In particular, repeat Flax without giving the model 8.63d or 14.24d unless those numbers can be reconstructed from visible evidence.

## Next campaign sample

Keep the current build as a baseline. Compare cheap production towns, expensive destinations, repeated regional stops and the first stop after leaving a region. Separate perk transitions and low versus high cargo fullness. Match planner decisions to Core confirmations and distinguish same-save retries from travel.

For each useful case, recover the opening inventory, reserves, quotes, visible signals, purchase history where available, first rejected unit, reverse quote and actual transfers. Mark absent signals or intermediate quotes as unknown. If the logs lack the visible band needed to settle a decision, identify that gap before adding diagnostics. Compare turnover, realized return, cargo concentration, cash tied up, credited XP where observable and unchanged reentries. Choose parameters only after checking several markets.
