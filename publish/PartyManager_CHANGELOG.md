# Changelog - Party Manager

## [v0.8.0] - Unreleased

- Credits all owned riding mounts toward the movement target and limits speed purchases to the lowest ordinary mount tier.
- Uses the mount category required by the next eligible troop upgrade. Existing mount buying and baseline selections carry over to market-based pricing.
- Requires Settlement Automation Core v0.7.0 or newer.

## [v0.7.1] - 2026-12-12

### Changed

- **Troop Classifier 0.4.0**: Added recruitment filters for lancers, slingers, mounted crossbowmen, and mounted slingers, and updated mounted prisoner prioritization. The new filters default to enabled; review them if you previously disabled broader roles. Existing settings are retained.

### Requirements

- Troop Classifier v0.4.0 or newer.

## [v0.7.0] - 2026-11-27

### Changed

- **Garrison Capacity**: Garrison donations and over-recruiting now stop at the game's calculated garrison limit; the Max Garrison Roster Size setting is removed and its saved value no longer applies.

### Fixed

- **Locked Prisoner Protection**: Prisoner stacks locked in the party screen are excluded from automatic donation and ransom.
- **Dungeon Donation Overflow**: When automatic donation and ransom are both enabled, eligible prisoners that do not fit in the dungeon are ransomed.

## [v0.6.0] - 2026-07-21

### Added

- **Classifier-Based Recruitment Roles**: Recruit light infantry, shield infantry, spear infantry, pike infantry, skirmishers, mounted skirmishers, cavalry, and ranged troops using the shared Troop Classifier categories.

### Changed

- **Settings Organization**: Reorganized MCM settings into Food, Mounts & Herding, Boats, recruitment policies and filters, prisoner keep policies, action-specific subsections, and prisoner alerts/reports. Group and setting order are now explicit and deterministic.
- **Clearer Automation Controls**: Split recruitment and prisoner evaluation tiers, clarified recruitment-policy bypasses for prisoners (including mercenaries), added muteable 10% default speed-warning thresholds, and improved labels and hints for boats, reports, garrison donation, and post-battle slaughter.
- **Settings Profile**: A new `PartyManager_v0_6` profile starts with fresh defaults because the recruitment filter model and required dependencies changed.
- **Role Classification**: Recruitment and mounted-prisoner handling now use Troop Classifier instead of Party Manager's local equipment heuristics.

### Requirements

- **Troop Classifier**: Party Manager now requires Troop Classifier v0.2.0 or newer.

## [v0.5.1] - 2026-06-28

### Fixed
- **Dynamic Speed Warnings**: Refactored cargo overburden and herding warnings to calculate actual percentage speed penalties relative to the party's actual pre-penalty speed, rather than displaying raw flat percentages.
- **Save Load Warn Suppression**: Added checks to skip herding and overburden warnings when loading a save directly inside a town, where the settlement entry speed is unknown.
- **MCM Settings Identification**: Updated MCM registration to target `PartyManager_v0_5` for version alignment.
