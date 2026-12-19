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

        private static IEnumerable<RoundTripQuote> PlanRoundTrips(TradeContext context)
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
            int budget = context.AvailableGold;
            float weight = SettlementAutomationCore.Helpers.InventoryHelper.GetRosterWeight(context.Party.ItemRoster);
            float capacity = weight + context.CargoCapacityBalance;
            bool nearLimit = capacity > 0 && weight / capacity >= settings.CargoLimitThreshold;
            var merchant = context.Logic.GetElementsInRoster(InventoryLogic.InventorySide.OtherInventory).ToList();
            var candidates = new List<RoundTripQuote>();
            foreach (var stack in context.Logic.GetElementsInRoster(InventoryLogic.InventorySide.PlayerInventory))
            {
                var element = stack.EquipmentElement;
                var item = element.Item;
                if (item == null || stack.Amount <= 0 || item.IsAnimal || item.IsMountable ||
                    !TradeCandidatePolicy.IsCommodityCandidate(item)) continue;

                int? purchased = MarketPriceQueries.TryGetPurchaseHistory(stack, out int count, out _, TradingEngine.WriteLog)
                    ? count : (int?)null;
                // Fully tracked goods are ordinary inventory, never conversion candidates.
                if (purchased >= stack.Amount) continue;
                void Skip(string why) => TradingEngine.WriteLog($"[XP conversion skipped] {item.Name}: owned={stack.Amount}, {why}");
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
                if (!merchant.Any(m => m.Amount > 0 && m.EquipmentElement.Equals(element)))
                {
                    Skip("merchant has no matching stock");
                    continue;
                }
                int quantity = context.SellableItems.FirstOrDefault(s => s.Matches(element))?.AvailableQuantity ?? 0;
                if (quantity <= 0 || quantity > stack.Amount)
                {
                    Skip($"locked, reserved or unavailable, sellable={quantity}");
                    continue;
                }
                float reference = vanilla?.Reference(element) ?? PricingService.GetReferencePrice(context.Logic, element, null, 0, false);
                int price = context.Logic.GetItemPrice(element, true);
                // Test the next unit against the full opening stack, before the
                // conversion temporarily releases cargo or changes town demand.
                float pressure = TradeCandidatePolicy.SaturationCost(settings.InventorySaturationResistance,
                    stack.Amount, item.Weight, capacity);
                var reason = TradeCandidatePolicy.BuyPrice(price, reference, settings.Stance, nearLimit,
                    settings.BuyPriceThresholdFactor, reference * settings.GoodBuyThreshold, vanilla?.Market(element),
                    vanilla == null ? signals.GetDiscount(element) : null, saturation: pressure);
                if (reason != TradeBlockReason.None)
                {
                    Skip($"{reason}, quote={price}d, margin={reference - price:F2}d, saturation={pressure:F2}d");
                    continue;
                }
                // Rebuying retraces cheaper stock levels. Never exceed the opening quote.
                float limit = price;
                if (settings.MaximumUnitsPerItem > 0)
                {
                    int units = settings.PurchaseLimitScope == BuyCapMode.PerVisit ? quantity : stack.Amount;
                    if (units > settings.MaximumUnitsPerItem)
                    {
                        Skip($"{units} units exceed {settings.PurchaseLimitScope} cap {settings.MaximumUnitsPerItem}");
                        continue;
                    }
                }
                int valueLimit = int.MaxValue;
                if (settings.MaximumValuePerItem > 0)
                {
                    if (settings.PurchaseLimitScope == BuyCapMode.PerVisit) valueLimit = settings.MaximumValuePerItem;
                    else if ((long)stack.Amount * price > settings.MaximumValuePerItem)
                    {
                        Skip($"inventory value {(long)stack.Amount * price}d exceeds cap {settings.MaximumValuePerItem}d");
                        continue;
                    }
                }
                var quote = RoundTripQuote.Estimate(context, element, quantity, budget, valueLimit, limit, out string rejection);
                if (quote == null)
                {
                    Skip(rejection);
                    continue;
                }
                // Conversion restores the opening stock but creates a new
                // purchase receipt. Veto an immediate sale at that same stock.
                int offer = context.Logic.MarketData.GetPrice(element, context.Party, true, context.Logic.OtherParty);
                float projected = (float)quote.Cost / quote.Quantity;
                bool wouldSell = vanilla != null
                    ? VanillaSignals.AuthorizeSale(settings.Stance, VanillaSignals.ProfitBand(projected, offer),
                        vanilla.Market(element), nearLimit)
                    : TradeCandidatePolicy.SellPrice(settings, true, offer, projected, null);
                if (wouldSell)
                {
                    Skip($"[Hold] rebuy average={projected:F2}d would trigger a fresh sale at {offer}d");
                    continue;
                }
                candidates.Add(quote);
            }

            foreach (var quote in candidates.OrderBy(q => (double)q.NetCost / q.Quantity))
            {
                if (quote.NetCost > budget)
                {
                    TradingEngine.WriteLog($"[XP conversion skipped] {quote.Element.Item.Name}: net cost {quote.NetCost}d exceeds remaining {budget}d");
                    continue;
                }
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

        public TradeSequence? PlanSequence(TradeContext context)
        {
            var splits = Analyze(context, true, Array.Empty<TradeAction>(), Array.Empty<RoundTripQuote>());
            var quotes = PlanRoundTrips(context).ToList();
            if (splits.Actions.Count == 0 && quotes.Count == 0) return null;

            TradeSequence MakeSequence(IReadOnlyList<RoundTripQuote> selected)
            {
                // Mixed-stack splits and fully untracked conversions are disjoint.
                var remainingSplits = splits.Actions;
                var sales = new TradeProposal(new List<TradeAction>(remainingSplits));
                var buys = new TradeProposal(new List<TradeAction>());
                foreach (var q in selected)
                {
                    sales.Actions.Add(new TradeAction(q.Element, q.Quantity, TradeActionType.Sell) { ExpectedGold = q.Revenue });
                    buys.Actions.Add(new TradeAction(q.Element, q.Quantity, TradeActionType.Buy) { ExpectedGold = q.Cost });
                }
                // Receipts belong to this staged sequence only, never its fallback.
                var confirmedSales = new HashSet<RoundTripQuote>();
                sales.OnConfirmed = (sold, _) =>
                {
                    foreach (var q in selected)
                    {
                        if (!sold.Any(f => f.Stack.EquipmentElement.Equals(q.Element) &&
                            f.Stack.Amount == q.Quantity && f.Gold == q.Revenue)) continue;
                        confirmedSales.Add(q);
                        TradingEngine.WriteLog($"[XP conversion sale confirmed] {context.Settlement.Name}: {q.Quantity}x {q.Element.Item.Name} for {q.Revenue}d");
                    }
                    foreach (var (stack, gold) in sold.Where(f => remainingSplits.Any(a => a.EquipmentElement.Equals(f.Stack.EquipmentElement))))
                        TradingEngine.WriteLog($"[Split sale confirmed] {context.Settlement.Name}: {stack.Amount}x {stack.EquipmentElement.Item.Name} for {gold}d");
                };
                buys.OnConfirmed = (_, bought) =>
                {
                    foreach (var q in selected)
                    {
                        var receipt = bought.FirstOrDefault(f => f.Stack.EquipmentElement.Equals(q.Element));
                        if (!RoundTripQuote.Confirmed(confirmedSales.Contains(q), q.Quantity, q.Cost,
                            receipt.Stack.Amount, receipt.Gold))
                        {
                            ReportConversion($"[XP conversion incomplete] {context.Settlement.Name}: {q.Element.Item.Name}, sale confirmed={confirmedSales.Contains(q)}, expected rebuy={q.Quantity}x for {q.Cost}d, purchase receipt={receipt.Stack.Amount}x for {receipt.Gold}d.");
                            continue;
                        }
                        ReportConversion($"[XP conversion] {context.Settlement.Name}: sold {q.Quantity}x {q.Element.Item.Name} for {q.Revenue}d, rebought for {q.Cost}d. Net cost {q.NetCost}d. XP requires a later profitable sale.");
                    }
                };
                return new TradeSequence(new[] { sales, buys }, next => Analyze(next, false, remainingSplits, selected));
            }

            var sequence = MakeSequence(quotes);
            if (quotes.Count > 0)
            {
                if (splits.Actions.Count > 0) sequence.Fallback = MakeSequence(Array.Empty<RoundTripQuote>());
                sequence.OnConfirmationFailed = () => ReportConversion("[XP conversion incomplete] Repurchase could not be confirmed.");
            }
            return sequence;
        }

        private static void ReportConversion(string message)
        {
            TradingEngine.WriteLog(message);
            if (AutomationRegistry.ReportsEnabled)
                InformationManager.DisplayMessage(new InformationMessage(message));
        }

        public TradeProposal AnalyzeMarket(TradeContext context) =>
            Analyze(context, false, Array.Empty<TradeAction>(), Array.Empty<RoundTripQuote>());

        private static TradeProposal Analyze(TradeContext context, bool initial, IReadOnlyList<TradeAction> sold,
            IReadOnlyList<RoundTripQuote> rebuys)
        {
            var actions = new List<TradeAction>();
            var settings = Settings.Instance;
            if (settings == null || !settings.ModEnabled || !settings.AutoTradeOnEnterSettlement)
                return new TradeProposal(actions);

            if (!TradeCandidatePolicy.AllowsMarket(context.Settlement.IsVillage, false,
                PricingService.HasTier1Perks(), PricingService.HasTier2Perks()))
            {
                if (!initial) TradingEngine.WriteLog($"[Trade] {context.Settlement.Name}: village skipped until a Trade pricing perk is unlocked.");
                return new TradeProposal(actions);
            }

            if (initial && (!settings.ShouldSplitTransactions || settings.SimulationMode))
                return new TradeProposal(actions);

            if (sold.Count > 0 && settings.ShouldSplitTransactions)
            {
                string summary = string.Join(", ", sold.Take(3).Select(s => $"{s.Quantity}x {s.EquipmentElement.Item.Name}"));
                string extra = sold.Count > 3 ? $" and {sold.Count - 3} more" : "";
                if (AutomationRegistry.ReportsEnabled)
                    InformationManager.DisplayMessage(new InformationMessage($"[Trade] Split sale confirmed at {context.Settlement.Name}: {summary}{extra}."));
            }

            var party = context.Party;
            var settlement = context.Settlement;

            // Check settling period
            float elapsedDays = Campaign.Current.Models.CampaignTimeModel.CampaignStartTime.ElapsedDaysUntilNow;
            if (elapsedDays < settings.InitialSettlementDaysDelay)
            {
                TradingEngine.WriteLog($"[Settling Period] Skipped free trade for {settlement.Name} (Day {elapsedDays:F1} < Limit {settings.InitialSettlementDaysDelay})");
                return new TradeProposal(actions);
            }

            // Run demand-sensitive planning on cloned trade rosters so price shifts are preserved
            // without mutating the live party or settlement inventory.
            using var pricingSession = TradePricingSession.CreateSimulated(party, settlement);
            if (pricingSession == null) return new TradeProposal(actions);
            var tempLogic = pricingSession.Logic;

            Func<TaleWorlds.Core.WeaponComponentData, TaleWorlds.Core.ItemObject.ItemUsageSetFlags> dummyFunc = w => (TaleWorlds.Core.ItemObject.ItemUsageSetFlags)0;
            var vm = new SPInventoryVM(tempLogic, false, dummyFunc);

            var excluded = new HashSet<string>(sold.Select(item =>
                TradingEngine.GetTradeIdentityKey(item.EquipmentElement)), StringComparer.Ordinal);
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

            var plan = TradingEngine.PlanOptimization(vm, true, !initial, planningContext, excluded,
                applyTransfers: true, automatic: true, initialSales: initial, rebuys: rebuys);
            if (settings.SimulationMode)
            {
                return new TradeProposal(actions);
            }

            var proposal = plan.ToTradeProposal();
            var swaps = plan.Actions.Where(a => a.Phase == TradePlanPhase.MarginSwap || a.Phase == TradePlanPhase.MerchantSwap).ToList();
            if (swaps.Count > 0)
            {
                proposal.OnConfirmed = (sales, purchases) =>
                {
                    // Direct and swap orders can share a stack. Only label the
                    // swap complete when its entire combined order was filled.
                    bool complete = swaps.All(a =>
                    {
                        var fills = a.Kind == PlannedTradeActionKind.Sell ? sales : purchases;
                        int requested = plan.Actions.Where(x => x.Kind == a.Kind && x.IdentityKey == a.IdentityKey).Sum(x => x.Quantity);
                        if (a.Kind == PlannedTradeActionKind.Buy)
                            requested += rebuys.Where(q => q.Element.Equals(a.EquipmentElement)).Sum(q => q.Quantity);
                        return fills.Where(x => x.Stack.EquipmentElement.Equals(a.EquipmentElement)).Sum(x => x.Stack.Amount) == requested;
                    });
                    if (!complete)
                    {
                        TradingEngine.WriteLog($"[Margin Swap] {settlement.Name}: planned swaps could not all be confirmed.");
                        return;
                    }
                    string Describe(PlannedTradeActionKind kind) => string.Join(", ", swaps.Where(a => a.Kind == kind)
                        .Select(a => $"{a.Quantity}x {a.ItemName}"));
                    string message = swaps.All(a => a.Phase == TradePlanPhase.MerchantSwap)
                        ? $"[Merchant Swap] {settlement.Name}: bought {Describe(PlannedTradeActionKind.Buy)} and sold {Describe(PlannedTradeActionKind.Sell)}."
                        : $"[Margin Swap] {settlement.Name}: sold {Describe(PlannedTradeActionKind.Sell)} to buy {Describe(PlannedTradeActionKind.Buy)}.";
                    TradingEngine.WriteLog(message);
                    if (AutomationRegistry.ReportsEnabled)
                        InformationManager.DisplayMessage(new InformationMessage(message));
                };
            }
            return proposal;
        }

    }
}
