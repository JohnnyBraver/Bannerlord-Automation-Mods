using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.ViewModelCollection.Inventory;
using TaleWorlds.Core;
using TaleWorlds.Library;
using SettlementAutomationCore;
using SettlementAutomationCore.Transactions;

namespace TradeOptimizer
{
    public class TradeOptimizerProvider : ITradeSequenceProvider, IAutomationReportProvider
    {
        public string ProviderName => "TradeOptimizer";

        public IReadOnlyList<string> BuildAutomationReportLines(AutomationReportContext context)
        {
            var lines = new List<string>();
            if (context == null || context.Stage != AutomationTransactionStage.FreeTrade)
            {
                return lines;
            }

            var settings = Settings.Instance;
            if (settings != null && !settings.ModEnabled)
            {
                return lines;
            }

            var reportMode = settings?.TradeReportDetail ?? TradeReportDetailMode.TopTradeGoods;
            var reportLines = BuildAutomationReportLines(
                context.Stage,
                context.BoughtItems,
                context.SoldItems,
                context.SlaughteredItems,
                reportMode,
                Math.Max(1, settings?.TopTradeGoodsToReport ?? 5),
                settings?.TradeReportSort ?? TradeReportSortMode.PaidPrice,
                settings?.ApplyTradeReportLimitPerSide ?? true,
                GetSettlementName(context));
            foreach (var line in reportLines)
            {
                TradingEngine.WriteLog($"[Execution Report] {line}");
            }

            return reportLines;
        }

        internal static IReadOnlyList<string> BuildAutomationReportLines(
            AutomationTransactionStage stage,
            IReadOnlyList<AutomationReportItem> boughtItems,
            IReadOnlyList<AutomationReportItem> soldItems,
            IReadOnlyList<AutomationReportItem> slaughteredItems,
            TradeReportDetailMode reportMode,
            int topTradeGoodsLimit,
            TradeReportSortMode sortMode,
            bool limitPerSide = true,
            string settlementName = "Settlement")
        {
            var lines = new List<string>();
            if (stage != AutomationTransactionStage.FreeTrade)
            {
                return lines;
            }

            if (reportMode == TradeReportDetailMode.Full)
            {
                string summary = BuildFullReportSummary(boughtItems, soldItems, slaughteredItems);
                if (!string.IsNullOrWhiteSpace(summary))
                {
                    lines.Add($"[Trade] Free trade @ {settlementName}: {summary}");
                }

                return lines;
            }

            string topItemsSummary = BuildTopItemsSummary(boughtItems, soldItems, topTradeGoodsLimit, sortMode, limitPerSide);
            if (string.IsNullOrWhiteSpace(topItemsSummary))
            {
                return lines;
            }

            lines.Add($"[Trade] Free trade @ {settlementName}: {topItemsSummary}");
            return lines;
        }

        private static string BuildTopItemsSummary(
            IReadOnlyList<AutomationReportItem> boughtItems,
            IReadOnlyList<AutomationReportItem> soldItems,
            int topTradeGoodsLimit,
            TradeReportSortMode sortMode,
            bool limitPerSide)
        {
            int limit = Math.Max(1, topTradeGoodsLimit);
            var parts = new List<string>();
            var sold = soldItems
                .Where(item => item.Quantity > 0)
                .Select(item => new ReportItemWithDirection(item, isSale: true))
                .ToList();
            var bought = boughtItems
                .Where(item => item.Quantity > 0)
                .Select(item => new ReportItemWithDirection(item, isSale: false))
                .ToList();

            IReadOnlyList<ReportItemWithDirection> topSold;
            IReadOnlyList<ReportItemWithDirection> topBought;
            if (limitPerSide)
            {
                topSold = SortReportItems(sold, sortMode).Take(limit).ToList();
                topBought = SortReportItems(bought, sortMode).Take(limit).ToList();
            }
            else
            {
                var combined = SortReportItems(sold.Concat(bought), sortMode)
                    .Take(limit)
                    .ToList();
                topSold = combined.Where(item => item.IsSale).ToList();
                topBought = combined.Where(item => !item.IsSale).ToList();
            }

            if (topSold.Count > 0)
            {
                parts.Add($"sold {FormatReportItems(topSold, includeGold: true)}");
            }
            if (topBought.Count > 0)
            {
                parts.Add($"bought {FormatReportItems(topBought, includeGold: true)}");
            }

            return string.Join("; ", parts);
        }

        private static string GetSettlementName(AutomationReportContext context)
        {
            return context.Settlement?.Name?.ToString() ?? "Settlement";
        }

        private static string BuildFullReportSummary(
            IReadOnlyList<AutomationReportItem> boughtItems,
            IReadOnlyList<AutomationReportItem> soldItems,
            IReadOnlyList<AutomationReportItem> slaughteredItems)
        {
            var parts = new List<string>();
            if (soldItems.Count > 0)
            {
                parts.Add($"sold {FormatReportItems(soldItems, includeGold: true, isSale: true)}");
            }
            if (boughtItems.Count > 0)
            {
                parts.Add($"bought {FormatReportItems(boughtItems, includeGold: true, isSale: false)}");
            }
            if (slaughteredItems.Count > 0)
            {
                parts.Add($"slaughtered {FormatReportItems(slaughteredItems, includeGold: false)}");
            }

            return string.Join("; ", parts);
        }

        private static IEnumerable<ReportItemWithDirection> SortReportItems(IEnumerable<ReportItemWithDirection> items, TradeReportSortMode sortMode)
        {
            switch (sortMode)
            {
                case TradeReportSortMode.Amount:
                    return items.OrderByDescending(item => item.Item.Quantity).ThenBy(item => item.Item.ItemName);
                case TradeReportSortMode.MarketValue:
                    return items.OrderByDescending(item => item.Item.MarketValue).ThenByDescending(item => item.Item.Gold).ThenBy(item => item.Item.ItemName);
                case TradeReportSortMode.PaidPrice:
                default:
                    return items.OrderByDescending(item => item.Item.Gold).ThenByDescending(item => item.Item.MarketValue).ThenBy(item => item.Item.ItemName);
            }
        }

        private static string FormatReportItems(IReadOnlyList<AutomationReportItem> items, bool includeGold, bool isSale = false)
        {
            return string.Join(", ", items.Select(item => FormatReportItem(item, includeGold, isSale)));
        }

        private static string FormatReportItems(IReadOnlyList<ReportItemWithDirection> items, bool includeGold)
        {
            return string.Join(", ", items.Select(item => FormatReportItem(item.Item, includeGold, item.IsSale)));
        }

        private static string FormatReportItem(AutomationReportItem item, bool includeGold, bool isSale)
        {
            if (!includeGold || item.Gold == 0)
            {
                return $"{item.Quantity}x {item.ItemName}";
            }

            string sign = isSale ? "+" : "-";
            return $"{item.Quantity}x {item.ItemName} ({sign}{Math.Abs(item.Gold)}d)";
        }

        private sealed class ReportItemWithDirection
        {
            public ReportItemWithDirection(AutomationReportItem item, bool isSale)
            {
                Item = item;
                IsSale = isSale;
            }

            public AutomationReportItem Item { get; }
            public bool IsSale { get; }
        }

        private static IEnumerable<RoundTripQuote> PlanRoundTrips(TradeContext context, TradePlan plan)
        {
            var settings = Settings.Instance;
            if (settings == null || !settings.ModEnabled || !settings.AutoTradeOnEnterSettlement ||
                !context.Settlement.IsTown || !PricingService.HasTier1Perks() ||
                settings.LootHandling != LootHandlingMode.ConvertToTradeXp ||
                Campaign.Current.Models.CampaignTimeModel.CampaignStartTime.ElapsedDaysUntilNow < settings.InitialSettlementDaysDelay) yield break;

            // A staged conversion restores exactly the released units. Core
            // validates the pair and still exposes real headroom to ordinary buys.

            var signals = new TownPriceSignals(context);
            var vanilla = settings.VanillaIndicators ? new VanillaSignals(context, signals) : null;
            // Only the net spread consumes spendable gold. Core also checks both staged legs.
            int budget = plan.Projection.CurrentBalance;
            int purse = plan.Projection.CurrentMerchantGold;
            if (!(context.Logic.MarketData is TownMarketData town)) yield break;
            float capacity = plan.Projection.UsableCapacity;
            bool nearLimit = plan.Projection.CargoFullness >= settings.CargoLimitThreshold;
            var merchant = context.Logic.GetElementsInRoster(InventoryLogic.InventorySide.OtherInventory).ToList();
            var candidates = new List<RoundTripQuote>();
            foreach (var stack in context.Logic.GetElementsInRoster(InventoryLogic.InventorySide.PlayerInventory))
            {
                var element = stack.EquipmentElement;
                var item = element.Item;
                if (item == null || stack.Amount <= 0 || item.IsAnimal || item.IsMountable ||
                    !TradeCandidatePolicy.IsCommodityCandidate(item)) continue;

                string key = TradingEngine.GetTradeIdentityKey(element);
                if (!plan.Cargo.TryGetValue(key, out var position)) continue;
                int? purchased = position.RemainingLedger;
                int retained = position.Owned - position.Sold;
                int added = plan.Projection.GetBoughtCount(key);
                int spent = plan.Projection.GetBuyGold(key);
                // Fully tracked goods are ordinary inventory, never conversion candidates.
                if (purchased >= retained) continue;
                void Skip(string why) => TradingEngine.WriteLog($"[XP conversion skipped] {item.Name}: owned={stack.Amount}, sold={position.Sold}, retained={retained}, {why}");
                if (!TradeCandidatePolicy.CanConvert(purchased))
                {
                    Skip(purchased.HasValue ? $"mixed stack, tracked={purchased}" : "unknown purchase history");
                    continue;
                }
                if (element.ItemModifier != null || !TradeCandidatePolicy.CanTradeByMode(item, settings.FoodTradingMode,
                        settings.LivestockTradingMode, settings.MountsTradingMode, settings.CraftingMaterialsTradingMode, true) ||
                    !TradeCandidatePolicy.CanTradeByMode(item, settings.FoodTradingMode, settings.LivestockTradingMode,
                        settings.MountsTradingMode, settings.CraftingMaterialsTradingMode, false))
                {
                    Skip(element.ItemModifier != null ? "modified item" : "category must allow both buying and selling");
                    continue;
                }
                if (position.Sold == 0 && !merchant.Any(m => m.Amount > 0 && m.EquipmentElement.Equals(element)))
                {
                    Skip("merchant has no matching stock");
                    continue;
                }
                int quantity = position.Available(context.SellableItems.FirstOrDefault(s => s.Matches(element))?.AvailableQuantity ?? 0);
                if (quantity <= 0 || quantity > stack.Amount)
                {
                    Skip($"locked, reserved or unavailable, sellable={quantity}");
                    continue;
                }
                // Price the retained tail after permanent sales, before any new
                // purchases. Category siblings would move the same demand curve.
                if (plan.Actions.Any(a => a.IdentityKey != key && a.EquipmentElement.Item.ItemCategory == item.ItemCategory))
                {
                    Skip("shared demand with another planned trade");
                    continue;
                }
                var market = new SimulatedTownMarketData(town);
                var unit = new ItemRosterElement(element, 1);
                if (position.Sold > 0) market.OnRosterUpdated(unit, position.Sold);
                float reference = vanilla?.Reference(element, preview: market) ?? PricingService.GetReferencePrice(context.Logic, element, null, 0, false);
                int price = market.GetPrice(element, context.Party, false, context.Logic.OtherParty);
                float pressure = TradeCandidatePolicy.SaturationCost(settings.InventorySaturationResistance,
                    retained, item.Weight, capacity);
                var reason = TradeCandidatePolicy.BuyPrice(price, reference, settings.Stance, nearLimit,
                    settings.BuyPriceThresholdFactor, reference * settings.GoodBuyThreshold, vanilla?.Market(element, preview: market),
                    vanilla == null ? signals.GetDiscount(element, market.GetPrice(element, null!, false, null!)) : null, saturation: pressure);
                if (reason != TradeBlockReason.None)
                {
                    Skip($"{reason}, quote={price}d, margin={reference - price:F2}d, saturation={pressure:F2}d");
                    continue;
                }
                // Rebuying retraces cheaper stock levels. Never exceed the opening quote.
                float limit = price;
                if (settings.MaximumUnitsPerItem > 0)
                {
                    int units = settings.PurchaseLimitScope == BuyCapMode.PerVisit ? quantity + added : retained + added;
                    if (units > settings.MaximumUnitsPerItem)
                    {
                        Skip($"{units} units exceed {settings.PurchaseLimitScope} cap {settings.MaximumUnitsPerItem}");
                        continue;
                    }
                }
                int valueLimit = int.MaxValue;
                if (settings.MaximumValuePerItem > 0)
                {
                    if (settings.PurchaseLimitScope == BuyCapMode.PerVisit) valueLimit = settings.MaximumValuePerItem - spent;
                    else if ((long)(retained + added) * price > settings.MaximumValuePerItem)
                    {
                        Skip($"inventory value {(long)(retained + added) * price}d exceeds cap {settings.MaximumValuePerItem}d");
                        continue;
                    }
                }
                var quote = RoundTripQuote.Estimate(context, element, quantity, market, purse - spent, budget, valueLimit, limit, out string rejection);
                if (quote == null)
                {
                    Skip(rejection);
                    continue;
                }
                // The final history buys the conversion and ordinary additions together.
                market.OnRosterUpdated(unit, -quantity - added);
                int offer = market.GetPrice(element, context.Party, true, context.Logic.OtherParty);
                float projected = (float)(quote.Cost + spent) / (quote.Quantity + added);
                bool wouldSell = vanilla != null
                    ? VanillaSignals.AuthorizeSale(settings.Stance, VanillaSignals.ProfitBand(projected, offer),
                        vanilla.Market(element, preview: market), nearLimit)
                    : TradeCandidatePolicy.SellPrice(settings, true, offer, projected, null);
                if (wouldSell)
                {
                    Skip($"[Hold] rebuy average={projected:F2}d would trigger a fresh sale at {offer}d");
                    continue;
                }
                candidates.Add(quote);
            }

            var usedCategories = new HashSet<ItemCategory>();
            foreach (var quote in candidates.OrderBy(q => (double)q.NetCost / q.Quantity))
            {
                if (quote.NetCost > budget)
                {
                    TradingEngine.WriteLog($"[XP conversion skipped] {quote.Element.Item.Name}: net cost {quote.NetCost}d exceeds remaining {budget}d");
                    continue;
                }
                int deferred = plan.Projection.GetBuyGold(TradingEngine.GetTradeIdentityKey(quote.Element));
                if ((long)quote.Revenue + deferred > purse || !usedCategories.Add(quote.Element.Item.ItemCategory))
                {
                    TradingEngine.WriteLog($"[XP conversion skipped] {quote.Element.Item.Name}: insufficient intermediate merchant funds or shared demand");
                    continue;
                }
                purse -= quote.Revenue + deferred;
                budget -= quote.NetCost;
                if (settings.SimulationMode)
                    TradingEngine.WriteLog($"[XP conversion preview] {quote.Quantity}x {quote.Element.Item.Name}: sell {quote.Revenue}d, rebuy {quote.Cost}d, cost {quote.NetCost}d. XP requires a later profitable sale.");
                else
                {
                    TradingEngine.WriteLog($"[XP conversion planned] {quote.Quantity}x {quote.Element.Item.Name}, sale={quote.Revenue}d, rebuy={quote.Cost}d, net cost={quote.NetCost}d, opening cargo balance={context.CargoCapacityBalance:F1}");
                    yield return quote;
                }
            }
        }

        private static TradeProposal Empty() => new TradeProposal(new List<TradeAction>());

        public TradeSequence? PlanSequence(TradeContext context)
        {
            var plan = Analyze(context, staged: true);
            if (plan == null) return new TradeSequence(new[] { Empty() }, _ => Empty());
            var quotes = PlanRoundTrips(context, plan).ToList();
            if (Settings.Instance!.SimulationMode || (plan.Actions.Count == 0 && quotes.Count == 0))
                return new TradeSequence(new[] { Empty() }, _ => Empty());

            TradeSequence Build(IReadOnlyList<RoundTripQuote> selected)
            {
                var batches = TradeOperation.Compile(plan, selected, Settings.Instance!.PreserveXp, context.AvailableMerchantGold);
                var settlement = context.Settlement;
                var sequence = new TradeSequence(batches, _ => Empty());
                int confirmed = 0;
                if (selected.Count > 0 || quotes.Count == 0)
                    TradingEngine.WriteLog($"[Operation] {settlement.Name}: {batches.Count} histories, conversions={selected.Count}, " +
                        $"final spendable={plan.Projection.CurrentBalance - selected.Sum(q => q.NetCost)}d, " +
                        $"cargo balance={context.CargoCapacityBalance - plan.Projection.NetWeightAdded:F1}");
                foreach (var batch in batches)
                {
                    batch.OnConfirmed = (sales, buys) =>
                    {
                        bool complete = TradeOperation.Matches(batch, confirmed == batches.IndexOf(batch), sales, buys);
                        if (complete) confirmed++;
                        if (complete && batch != batches.Last())
                        {
                            var later = batches.Skip(confirmed).SelectMany(b => b.Actions);
                            foreach (var action in batch.Actions.Where(a => a.ActionType == TradeActionType.Sell))
                            {
                                var element = action.EquipmentElement;
                                if (later.Any(a => a.ActionType == TradeActionType.Sell && a.EquipmentElement.Equals(element)))
                                    TradingEngine.WriteLog($"[Split sale confirmed] {settlement.Name}: {action.Quantity}x {element.Item.Name} for {action.ExpectedGold}d");
                                else if (selected.FirstOrDefault(q => q.Element.Equals(element)) is RoundTripQuote q)
                                    TradingEngine.WriteLog($"[XP conversion sale confirmed] {settlement.Name}: {q.Quantity}x {element.Item.Name} for {q.Revenue}d");
                            }
                        }
                        if (batch != batches.Last()) return;
                        if (!complete)
                        {
                            TradingEngine.WriteLog($"[Trade] {settlement.Name}: incomplete operation receipts.");
                            return;
                        }
                        foreach (var q in selected)
                            ReportConversion($"[XP conversion] {settlement.Name}: sold {q.Quantity}x {q.Element.Item.Name} for {q.Revenue}d, rebought for {q.Cost}d. Net cost {q.NetCost}d. XP requires a later profitable sale.");
                        ReportSwaps(plan, settlement);
                    };
                }
                sequence.OnConfirmationFailed = () => ReportConversion($"[Trade] {settlement.Name}: interrupted after an earlier receipt. Check inventory.");
                return sequence;
            }

            var result = Build(quotes);
            if (quotes.Count > 0 && plan.Actions.Count > 0) result.Fallback = Build(Array.Empty<RoundTripQuote>());
            return result;
        }

        private static void ReportConversion(string message)
        {
            TradingEngine.WriteLog(message);
            if (AutomationRegistry.ReportsEnabled)
                InformationManager.DisplayMessage(new InformationMessage(message));
        }

        public TradeProposal AnalyzeMarket(TradeContext context)
        {
            var plan = Analyze(context, staged: false);
            if (plan == null || Settings.Instance!.SimulationMode) return Empty();
            var proposal = plan.ToTradeProposal();
            if (proposal.RequireExactExchange)
                proposal.OnConfirmed = (_, _) => ReportSwaps(plan, context.Settlement);
            return proposal;
        }

        private static TradePlan? Analyze(TradeContext context, bool staged)
        {
            var settings = Settings.Instance;
            if (settings == null || !settings.ModEnabled || !settings.AutoTradeOnEnterSettlement)
                return null;

            if (!TradeCandidatePolicy.AllowsMarket(context.Settlement.IsVillage, false,
                PricingService.HasTier1Perks(), PricingService.HasTier2Perks()))
            {
                TradingEngine.WriteLog($"[Trade] {context.Settlement.Name}: village skipped until a Trade pricing perk is unlocked.");
                return null;
            }

            var party = context.Party;
            var settlement = context.Settlement;

            // Check settling period
            float elapsedDays = Campaign.Current.Models.CampaignTimeModel.CampaignStartTime.ElapsedDaysUntilNow;
            if (elapsedDays < settings.InitialSettlementDaysDelay)
            {
                TradingEngine.WriteLog($"[Settling Period] Skipped free trade for {settlement.Name} (Day {elapsedDays:F1} < Limit {settings.InitialSettlementDaysDelay})");
                return null;
            }

            // Run demand-sensitive planning on cloned trade rosters so price shifts are preserved
            // without mutating the live party or settlement inventory.
            using var pricingSession = TradePricingSession.CreateSimulated(party, settlement);
            if (pricingSession == null) return null;
            var tempLogic = pricingSession.Logic;

            Func<TaleWorlds.Core.WeaponComponentData, TaleWorlds.Core.ItemObject.ItemUsageSetFlags> dummyFunc = w => (TaleWorlds.Core.ItemObject.ItemUsageSetFlags)0;
            var vm = new SPInventoryVM(tempLogic, false, dummyFunc);

            var excluded = new HashSet<string>(StringComparer.Ordinal);
            var planningContext = new TradeContext(
                context.Settlement,
                context.Party,
                tempLogic,
                context.AvailableGold,
                context.AvailableMerchantGold,
                context.SellPricesAreStatic,
                context.CargoCapacityBalance,
                context.EnforceCargoLimit,
                context.FreeAnimalSlots,
                context.MaxPackAnimalPurchases,
                context.SellableItems);

            return TradingEngine.PlanOptimization(vm, true, true, planningContext, excluded,
                applyTransfers: true, automatic: true, staged: staged);
        }

        private static void ReportSwaps(TradePlan plan, Settlement settlement)
        {
            var swaps = plan.Actions.Where(a => a.Phase == TradePlanPhase.MarginSwap || a.Phase == TradePlanPhase.MerchantSwap).ToList();
            if (swaps.Count == 0) return;
            string Describe(PlannedTradeActionKind kind) => string.Join(", ", swaps.Where(a => a.Kind == kind)
                .Select(a => $"{a.Quantity}x {a.ItemName}"));
            string message = swaps.All(a => a.Phase == TradePlanPhase.MerchantSwap)
                ? $"[Merchant Swap] {settlement.Name}: bought {Describe(PlannedTradeActionKind.Buy)} and sold {Describe(PlannedTradeActionKind.Sell)}."
                : $"[Margin Swap] {settlement.Name}: sold {Describe(PlannedTradeActionKind.Sell)} to buy {Describe(PlannedTradeActionKind.Buy)}.";
            TradingEngine.WriteLog(message);
            if (AutomationRegistry.ReportsEnabled)
                InformationManager.DisplayMessage(new InformationMessage(message));
        }
    }
}
