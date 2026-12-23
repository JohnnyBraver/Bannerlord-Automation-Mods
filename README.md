# Bannerlord Automation Mods

Development has moved to six separate repositories. Use the links below
for current source code, releases and issue reports. This repository
preserves the combined source, shared tests and historical tags.

## Active repositories

| Mod | What it does |
| --- | --- |
| [Bannerlord Automation Core](https://github.com/JohnnyBraver/Bannerlord-Automation-Core) | Coordinates automation, budgets, inventory reservations and reports for the other five mods. |
| [Equipment Manager](https://github.com/JohnnyBraver/Bannerlord-Equipment-Manager) | Manages hero equipment upgrades and spare gear. |
| [Fief Manager](https://github.com/JohnnyBraver/Bannerlord-Fief-Manager) | Plans construction and manages fief priorities. |
| [Party Manager](https://github.com/JohnnyBraver/Bannerlord-Party-Manager) | Handles recruitment, prisoners, supplies and mounts. |
| [Smithing Optimizer](https://github.com/JohnnyBraver/Bannerlord-Smithing-Optimizer) | Helps optimize weapon designs at the forge. |
| [Trade Optimizer](https://github.com/JohnnyBraver/Bannerlord-Trade-Optimizer) | Automates trade purchases and sales. |

## Installing a mod

Install one copy of [Bannerlord Automation Core](https://github.com/JohnnyBraver/Bannerlord-Automation-Core/releases)
and enable it before the mods that depend on it. Core was previously called
**Settlement Automation Core**. Its module ID and installation folder are
still `SettlementAutomationCore`, so update the existing folder if you
already have it installed.

Check each mod's release notes for its minimum Core version and other
dependencies. On GitHub, download the packaged ZIP attached to a numbered
release. The automatic source archives contain development files.

## Following the history

In each split repository, the `migration/environment-v1` tag marks adoption
of the [shared development environment](https://github.com/JohnnyBraver/Bannerlord-Dev-Environment).
The v1 refers to that environment. For a playable version, look for a
numbered mod release with a ZIP attached.

To investigate how several mods interacted in an older build, start with
the corresponding tag or commit here. The split repositories reconstruct
each module's history separately, so commit IDs can differ. Their
`history/commits.tsv` files map original commits to the split histories.
