# Village pricing fixture

The JSON contains four item rows from a Bannerlord v1.5.7 settlement export. Each row records the same item and modifier in a village and its trade-bound town. The saved tooltip percentage is the displayed rounded value. A null percentage represents the gold price band. The captured reference bounds and cap decisions use Core's default price multipliers.

Only the prices, item and market identifiers, and expected price decisions are retained. Campaign metadata, player identity, party data, full settlement stock, and unrelated records are omitted. The town quotes provide context for comparing the two markets. The test replays the village reference and cap calculation and does not simulate stock changes or Trade Optimizer's planner.
