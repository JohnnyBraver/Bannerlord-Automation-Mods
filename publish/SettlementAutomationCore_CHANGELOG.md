# Changelog - Settlement Automation Core

## [v0.7.1] - Unreleased

Required by Trade Optimizer v1.0.0. The existing single-transaction provider interface remains available.

- Settlement exports now include town prosperity.

### Fixed

- Fixed a bug that could make Core report both Trade perks as missing after loading another save in the same game session. Core now checks perks against the active campaign.

### Changed

- Staged exact exchanges now check net spending within each transaction. Every order must fill at its quoted total and both parties must be able to settle before the next transaction.

- Routine requests now default to 1.30 so a neutral town tooltip alone can verify the opening single-item quote. Existing saved limits are preserved.

### Fixed

- Exact exchanges can replace cargo with different goods while over the usable limit, provided the exchange does not increase the overload. Ordinary purchases still respect reserved capacity.
- Whole-denar price caps now accept equality even when floating-point rounding puts the cap just below the quote. The Routine tooltip explains the neutral price band.

- When a party starts over its cargo limit, a staged trade can restore matching cargo sold by the same provider in an earlier batch. The allowance cannot increase the opening overload or carry into ordinary purchases.

- Providers can preview a town stock change on an isolated market to check fresh quotes without changing the draft.

- Core now settles each staged exchange with recorded transfers even when a later exchange has already restored the original inventory. This prevents a sale from losing its gold and trade history during a repurchase.

### Added

- Simulated town markets expose the category price factor after draft transfers for perk-based merchant comparisons.
- Manual trade planners can request sellable quantities for the open draft. Core applies locks and current settlement reservations without carrying settlement targets into caravan trades.
- Free trade providers can request an exact exchange with linked sales and purchases. Core checks both parties' net gold limits and reverses the draft if the quantities or prices change. Manual caravan trade contexts use the active trader's funds.
- Providers can submit ordered buy and sell batches through `ITradeSequenceProvider`. Core checks quantities, optional price totals, budgets and inventory reservations before confirmation. The final batch can include ordinary trades.
- Providers can supply a fallback sequence for failed staging and callbacks for confirmed transfers or interrupted sequences.
- Purchase history queries return the recorded quantity and average cost. The query distinguishes an unavailable ledger from an item with no purchases.

### Fixed

- **Settlement access:** Check vanilla's Trade and Recruit Troops actions independently before running market or recruitment automation in towns and villages.
- **Food reserves:** Apply general food targets across the whole inventory after accounting for variety targets and locked supplies, so excess food is available to sell.
- **Town trade simulation:** Update simulated town stock after each transfer so that price and profit estimates reflect the planned quantity without modifying the live market.

## [v0.7.0] - 2026-12-16

### Changed

- **Market-based purchase limits:** Essential, Routine, and Opportunistic requests use vanilla market evidence instead of static item values. The new Purchase Price Reference setting offers Perk-Based and Tooltip Only. Perk-Based also considers eligible buy rumors the player can see. Village orders combine the village's buy quote with the visible price indicator from its trade-bound town.
- **Purchase execution:** Core checks each unit's quote before buying, respects the request's cap and gold reserve, and reports the amount the party actually spent. If available price evidence cannot verify the cap, Core skips that offer and logs why.

### Added

- **Settlement diagnostics:** Run `settlement_automation.export_settlements` after loading a campaign to export market quotes and stock, recruitment, projects, garrisons, and prisoners. Pass settlement IDs to limit the JSON report to specific settlements.
- **Shared pricing queries:** Dependent mods can use Core to read vanilla market quotes, Trade perks, and tracked purchase costs while applying their own trade policies.

## [v0.6.0] - 2026-11-27

### Changed

- **Donation Capacity Enforcement**: Garrison troop and dungeon prisoner transfers now stop at each destination's calculated in-game capacity, leaving unaccepted prisoners available for later ransom orders.

## [v0.5.4] - 2026-07-04

### Fixed
- **Settlement Gold Sell Cap**: Free-trade execution now caps sell quantities by the settlement's available trade gold before transferring items, preventing villages from accepting more goods than they can pay for.
- **Chained Trade Budget Tracking**: Core now carries settlement-side trade gold through the automation context, reducing it after sells and replenishing it after buys so later providers see the correct remaining merchant cash.
- **Trade Pricing Context**: Core now exposes whether settlement sell prices are static through `TradeContext`, allowing trade providers to follow settlement pricing rules without hardcoding settlement-type checks.

## [v0.5.3] - 2026-07-03

### Added
- **Ignore Weight Limit Bypass setting**: Added a new dropdown setting **"Ignore Weight Limit for"** (defaulting to **"All Requests"**) in MCM under Trading Policies. This allows vital/prioritized item requests (like emergency food) to bypass carry capacity limits and execute even when the party is overburdened.

### Changed
- **Prioritized Request Cargo Handling**: Item request fulfillment now applies the ignore-weight tier when deciding whether cargo capacity should block a purchase. This keeps Core needs such as food restoration separate from Trade Optimizer's profit-trading cargo rules.

## [v0.5.2] - 2026-06-28

### Fixed
- **Gold Discrepancy Tracking**: Replaced estimated item gold values with actual transaction debt differences reported by the game's native `InventoryLogic` after executing trades, ensuring accurate gold reporting in all core logs.
- **Background Trade Load Safety**: Introduced a `_justLoadedTicks` delay guard that prevents background trade tasks from executing immediately upon loading a save, resolving potential timing issues before game systems are initialized.
- **Price Limit Multiplier Customization**: Integrated settings from the MCM profile to dynamically apply custom essential, routine, and opportunistic price multipliers during the item request fulfillment phase.

### Added
- **Settlement Entry Speed Tracking**: Added speed tracking logic (`LastSettlementEntrySpeed`) that captures the player party's speed when entering a settlement, which is exposed to other sub-modules (like `PartyManager`) to calculate warning thresholds.
