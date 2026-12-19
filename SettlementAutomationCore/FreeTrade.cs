using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace SettlementAutomationCore
{
    public partial class SubModule
    {
        // A later staged purchase can restore the shared roster before the first
        // sale commits. Only this batch's history knows about its gold and XP.
        internal static bool NeedsTradeCommit(int sales, int buys, bool rosterChanged) =>
            sales > 0 || buys > 0 || rosterChanged;

        private sealed class TradeBatch
        {
            public readonly InventoryLogic Logic;
            public readonly List<Action> Reports = new();
            public readonly List<TradeProposal> Receipts = new();

            public TradeBatch(InventoryLogic logic) => Logic = logic;

            public bool Commit(AutomationMarketReport report)
            {
                var sales = Logic.GetSoldItems();
                var buys = Logic.GetBoughtItems();
                if (!NeedsTradeCommit(sales.Count, buys.Count, Logic.IsThereAnyChanges())) return true;
                int before = Hero.MainHero.Gold;
                if (!Logic.DoneLogic()) return false;
                int delta = Hero.MainHero.Gold - before;
                report.AddGoldDelta(delta);
                Helpers.Logger.WriteLog("SettlementAutomationCore", $"Free trade transaction confirmed (gold change {delta}d, sold {sales.Sum(f => f.Item1.Amount)} units, bought {buys.Sum(f => f.Item1.Amount)} units)");
                foreach (var record in Reports) record();
                foreach (var proposal in Receipts)
                {
                    try { proposal.OnConfirmed?.Invoke(sales, buys); }
                    catch (Exception ex) { Helpers.Logger.WriteLog("SettlementAutomationCore", $"Trade receipt failed: {ex.Message}"); }
                }
                return true;
            }
        }

        private static void ExecuteFreeTrade(Settlement settlement, IReadOnlyList<AutomationRequest> requests,
            AutomationMarketReport report)
        {
            var party = MobileParty.MainParty;
            var analyzers = AutomationRegistry.ActiveFreeTradeAnalyzers;
            var plans = new Dictionary<IFreeTradeAnalyzer, TradeSequence>();
            var first = Helpers.InventoryHelper.CreateAndInitInventoryLogic(party, settlement);
            if (first == null) return;
            var initial = TradeContextFactory.Create(party, settlement, first, BuildSellableItems(requests));
            foreach (var reg in analyzers)
            {
                if (!(reg.Provider is ITradeSequenceProvider provider)) continue;
                try
                {
                    var sequence = provider.PlanSequence(initial);
                    if (sequence != null && sequence.Batches.Count > 0) plans.Add(provider, sequence);
                }
                catch (Exception ex) { Helpers.Logger.WriteLog(reg.ProviderName, $"Trade sequence skipped: {ex.Message}"); }
            }

            // All staged batches share live rosters, but have separate transfer
            // histories. Restore the original snapshot before any retry.
            var batches = new List<TradeBatch>();
            var retried = new HashSet<IFreeTradeAnalyzer>();
            while (true)
            {
                batches.Clear();
                IFreeTradeAnalyzer? rejected;
                try { rejected = StageBatches(initial, plans, batches, report, requests); }
                catch
                {
                    first.Reset(true);
                    throw;
                }
                if (rejected == null) break;
                first.Reset(true);
                var fallback = plans[rejected].Fallback;
                if (fallback != null && fallback.Batches.Count > 0 && retried.Add(rejected))
                    plans[rejected] = fallback;
                else plans.Remove(rejected);
                Helpers.Logger.WriteLog(rejected.ProviderName, "Trade sequence could not fill as requested. Replanning before confirmation.");
            }

            for (int i = 0; i < batches.Count - 1; i++)
            {
                if (!batches[i].Commit(report))
                {
                    batches[i].Logic.Reset(true);
                    if (i > 0) NotifyInterrupted(plans);
                    return;
                }
                batches[i + 1].Logic.SetInventoryListener(new Helpers.AutomationInventoryListener(settlement));
            }

            var final = batches.Last();
            var sellable = BuildSellableItems(requests);
            // Opposite transfers within one history cancel each other in vanilla.
            var pendingBuys = final.Logic.GetBoughtItems();
            sellable.RemoveAll(s => pendingBuys.Any(f => s.Matches(f.Item1.EquipmentElement)));
            var context = TradeContextFactory.Create(party, settlement, final.Logic, sellable);
            foreach (var reg in analyzers)
            {
                try
                {
                    var proposal = plans.TryGetValue(reg.Provider, out var sequence)
                        ? sequence.Continue(context) : reg.Provider.AnalyzeMarket(context);
                    if (proposal == null || proposal.Actions.Count == 0) continue;
                    var pendingSales = final.Logic.GetSoldItems();
                    if (proposal.Actions.Any(a => a.ActionType == TradeActionType.Buy &&
                        pendingSales.Any(f => f.Item1.EquipmentElement.Equals(a.EquipmentElement)))) continue;
                    if (proposal.RequireExactExchange)
                    {
                        var next = TryExactExchange(proposal, context, final, report, reg.ProviderName);
                        if (next == null)
                        {
                            Helpers.Logger.WriteLog(reg.ProviderName, "Exchange rejected: quantities, prices or limits changed.");
                            continue;
                        }
                        context = next;
                    }
                    else context = ExecuteTradeProposal(proposal, context, final.Logic, report, reg.ProviderName,
                            AutomationTransactionStage.FreeTrade, final.Reports);
                    final.Receipts.Add(proposal);
                }
                catch (ExchangeRollbackException)
                {
                    final.Logic.Reset(true);
                    NotifyInterrupted(plans);
                    return;
                }
                catch (Exception ex) { Helpers.Logger.WriteLog(reg.ProviderName, $"Free trade failed: {ex.Message}"); }
            }
            if (!final.Commit(report))
            {
                final.Logic.Reset(true);
                if (batches.Count > 1) NotifyInterrupted(plans);
            }
        }

        // Staged batches pass unmatched sales of this element. An atomic
        // exchange may replace different cargo up to its original load.
        internal static int StagedRestoration(float openingBalance, float balance, float weight, int outstanding)
        {
            if (openingBalance >= 0 || weight <= 0 || outstanding <= 0) return 0;
            // Roster summation can differ slightly between the staged snapshots.
            float released = Math.Max(0f, balance - openingBalance);
            return (int)Math.Min(outstanding, Math.Floor((released + Math.Min(0.01f, weight * 0.001f)) / weight));
        }

        internal static int LimitCargoPurchase(int requested, float balance, float weight, int restoreQuantity)
        {
            if (weight <= 0) return requested;
            // Restoration overlaps ordinary headroom. Never add the two.
            int headroom = (int)(Math.Max(0f, balance) / weight);
            return Math.Min(requested, Math.Max(headroom, restoreQuantity));
        }

        private sealed class ExchangeRollbackException : Exception { }

        internal static bool CanSettle(long sales, long buys, int playerGold, int merchantGold) =>
            sales > 0 && buys > 0 && sales - buys <= merchantGold && buys - sales <= playerGold &&
            playerGold + sales <= int.MaxValue && merchantGold + buys <= int.MaxValue;

        internal static bool CanStageExchange(TradeProposal proposal, int playerGold, int merchantGold)
        {
            var actions = proposal.Actions;
            if (actions.Any(a => a.Quantity <= 0 || !(a.ExpectedGold > 0) ||
                    (a.ActionType != TradeActionType.Buy && a.ActionType != TradeActionType.Sell)) ||
                actions.Select(a => a.EquipmentElement).Distinct().Count() != actions.Count) return false;
            long sales = actions.Where(a => a.ActionType == TradeActionType.Sell).Sum(a => (long)a.ExpectedGold!.Value);
            long buys = actions.Where(a => a.ActionType == TradeActionType.Buy).Sum(a => (long)a.ExpectedGold!.Value);
            return CanSettle(sales, buys, playerGold, merchantGold);
        }

        private static TradeContext? TryExactExchange(TradeProposal proposal, TradeContext context,
            TradeBatch batch, AutomationMarketReport report, string provider)
        {
            var logic = batch.Logic;
            if (!CanStageExchange(proposal, context.AvailableGold, context.AvailableMerchantGold)) return null;
            var actions = proposal.Actions;

            // Preserve previous providers' drafts, including mandatory repurchases.
            // Vanilla reverses the latest units of a stack at their original prices.
            var before = logic.GetBoughtItems().Concat(logic.GetSoldItems())
                .ToDictionary(f => f.Item1.EquipmentElement, f => f.Item1.Amount);
            var pending = new List<Action>();
            int debt = logic.TransactionDebt;
            float openingBalance = context.CargoCapacityBalance;
            var undo = new Stack<TransferCommand>();
            bool accepted = false;
            try
            {
                foreach (var action in actions.OrderBy(a => a.ActionType == TradeActionType.Buy))
                {
                    bool buy = action.ActionType == TradeActionType.Buy;
                    var element = action.EquipmentElement;
                    var source = buy ? InventoryLogic.InventorySide.OtherInventory : InventoryLogic.InventorySide.PlayerInventory;
                    var target = buy ? InventoryLogic.InventorySide.PlayerInventory : InventoryLogic.InventorySide.OtherInventory;
                    if (!logic.CheckItemRosterHasElement(source, new ItemRosterElement(element, action.Quantity), action.Quantity))
                        return null;
                    int previous = logic.TransactionDebt;
                    var single = new TradeProposal(new List<TradeAction> { action });
                    int added;
                    try
                    {
                        // All sales are already staged. Recompute the remaining
                        // allowance after every fill. A short fill rolls back both sides.
                        int replacement = buy ? StagedRestoration(openingBalance, context.CargoCapacityBalance,
                            element.Item.Weight, action.Quantity) : 0;
                        context = ExecuteTradeProposal(single, context, logic, report, provider,
                            AutomationTransactionStage.FreeTrade, pending, exactQuantity: true, restoreQuantity: replacement);
                    }
                    finally
                    {
                        before.TryGetValue(element, out int prior);
                        var fills = buy ? logic.GetBoughtItems() : logic.GetSoldItems();
                        added = fills.Where(f => f.Item1.EquipmentElement.Equals(element)).Sum(f => f.Item1.Amount) - prior;
                        if (added > 0)
                            undo.Push(TransferCommand.Transfer(added, target, source, new ItemRosterElement(element, added),
                                EquipmentIndex.None, EquipmentIndex.None, Hero.MainHero.CharacterObject));
                    }
                    if (added != action.Quantity ||
                        (logic.TransactionDebt - previous) * (buy ? 1 : -1) != action.ExpectedGold) return null;
                }
                if (context.AvailableMerchantGold < 0 || context.AvailableGold < 0) return null;
                batch.Reports.AddRange(pending);
                accepted = true;
                return context;
            }
            finally
            {
                if (!accepted)
                {
                    try { while (undo.Count > 0) logic.AddTransferCommand(undo.Pop()); }
                    catch { throw new ExchangeRollbackException(); }
                    if (logic.TransactionDebt != debt) throw new ExchangeRollbackException();
                }
            }
        }

        private static void NotifyInterrupted(Dictionary<IFreeTradeAnalyzer, TradeSequence> plans)
        {
            foreach (var plan in plans)
            {
                try { plan.Value.OnConfirmationFailed?.Invoke(); }
                catch (Exception ex) { Helpers.Logger.WriteLog(plan.Key.ProviderName, ex.Message); }
            }
        }

        // Align final batches so every provider can append ordinary orders in
        // the same exchange. Earlier batches must fill exactly or be discarded.
        private static IFreeTradeAnalyzer? StageBatches(TradeContext initial,
            Dictionary<IFreeTradeAnalyzer, TradeSequence> plans, List<TradeBatch> batches,
            AutomationMarketReport report, IReadOnlyList<AutomationRequest> requests)
        {
            int depth = plans.Values.Select(p => p.Batches.Count).DefaultIfEmpty(1).Max();
            var context = initial;
            for (int index = 0; index < depth; index++)
            {
                var logic = index == 0 ? initial.Logic :
                    Helpers.InventoryHelper.CreateAndInitInventoryLogic(initial.Party, initial.Settlement);
                if (logic == null) return plans.First(p => p.Value.Batches.Count == depth).Key;
                if (index > 0)
                {
                    // Staged rosters already reflect preceding transfers. Carry
                    // projected cash forward because gold settles on confirmation.
                    var inventory = TradeContextFactory.Create(initial.Party, initial.Settlement, logic, BuildSellableItems(requests));
                    context = new TradeContext(initial.Settlement, initial.Party, logic,
                        context.AvailableGold, context.AvailableMerchantGold, inventory.SellPricesAreStatic,
                        inventory.CargoCapacityBalance, inventory.EnforceCargoLimit, inventory.FreeAnimalSlots,
                        inventory.MaxPackAnimalPurchases, inventory.SellableItems);
                }
                var batch = new TradeBatch(logic);
                batches.Add(batch);
                foreach (var entry in plans)
                {
                    int offset = index + entry.Value.Batches.Count - depth;
                    if (offset < 0) continue;
                    var proposal = entry.Value.Batches[offset];
                    // A linked exchange settles at the end of this history. All
                    // legs are checked before any batch can commit.
                    bool linked = proposal.RequireExactExchange;
                    float opening = context.CargoCapacityBalance;
                    if (linked && !CanStageExchange(proposal, context.AvailableGold, context.AvailableMerchantGold))
                    {
                        Helpers.Logger.WriteLog(entry.Key.ProviderName, "Staged exchange rejected, invalid orders or insufficient net funds.");
                        return entry.Key;
                    }
                    foreach (var action in proposal.Actions.OrderBy(a => linked && a.ActionType == TradeActionType.Buy))
                    {
                        bool buy = action.ActionType == TradeActionType.Buy;
                        if ((!buy && action.ActionType != TradeActionType.Sell) || action.Quantity <= 0 ||
                            action.EquipmentElement.Item == null) return entry.Key;
                        var side = buy ? InventoryLogic.InventorySide.OtherInventory : InventoryLogic.InventorySide.PlayerInventory;
                        if (!logic.CheckItemRosterHasElement(side, new ItemRosterElement(action.EquipmentElement, action.Quantity), action.Quantity))
                        {
                            Helpers.Logger.WriteLog(entry.Key.ProviderName, $"Staged {action.ActionType} rejected, insufficient stock for {action.Quantity}x {action.EquipmentElement.Item.Name}.");
                            return entry.Key;
                        }
                        if (logic.GetSoldItems().Concat(logic.GetBoughtItems()).Any(f =>
                            f.Item1.EquipmentElement.Equals(action.EquipmentElement)))
                        {
                            Helpers.Logger.WriteLog(entry.Key.ProviderName, $"Staged {action.ActionType} rejected, {action.EquipmentElement.Item.Name} already traded in this batch.");
                            return entry.Key;
                        }

                        var single = new TradeProposal(new List<TradeAction> { action });
                        int limit = buy ? context.AvailableGold : context.AvailableMerchantGold;
                        int debt = logic.TransactionDebt;
                        int restore = 0;
                        if (buy && offset > 0 && initial.NeedsToSellCargo && context.EnforceCargoLimit)
                        {
                            // All earlier batches filled exactly. Count only this provider's
                            // unmatched sales. A retry starts with a fresh sequence.
                            var outstanding = entry.Value.Batches.Take(offset).SelectMany(b => b.Actions)
                                .Where(a => a.EquipmentElement.Equals(action.EquipmentElement))
                                .Sum(a => a.ActionType == TradeActionType.Sell ? a.Quantity : -a.Quantity);
                            restore = StagedRestoration(initial.CargoCapacityBalance, context.CargoCapacityBalance,
                                action.EquipmentElement.Item.Weight, outstanding);
                        }
                        if (linked && buy && context.EnforceCargoLimit)
                            restore = Math.Max(restore, StagedRestoration(opening, context.CargoCapacityBalance,
                                action.EquipmentElement.Item.Weight, action.Quantity));
                        context = ExecuteTradeProposal(single, context, logic, report, entry.Key.ProviderName,
                            AutomationTransactionStage.FreeTrade, batch.Reports, exactQuantity: true, restoreQuantity: restore);
                        int total = (logic.TransactionDebt - debt) * (buy ? 1 : -1);
                        var fills = buy ? logic.GetBoughtItems() : logic.GetSoldItems();
                        if (total <= 0 || (action.ExpectedGold.HasValue && total != action.ExpectedGold.Value)
                            || (!linked && total > limit)
                            || !fills.Any(f => f.Item1.EquipmentElement.Equals(action.EquipmentElement) &&
                                f.Item1.Amount == action.Quantity))
                        {
                            Helpers.Logger.WriteLog(entry.Key.ProviderName,
                                $"Staged {action.ActionType} rejected for {action.Quantity}x {action.EquipmentElement.Item.Name}, " +
                                $"total={total}d, expected={action.ExpectedGold}d, funds={limit}d, restoration allowance={restore}.");
                            return entry.Key;
                        }
                    }
                    if (linked && (context.AvailableMerchantGold < 0 || context.AvailableGold < 0)) return entry.Key;
                    batch.Receipts.Add(proposal);
                }
            }
            return null;
        }
    }
}
