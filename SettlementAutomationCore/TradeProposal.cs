using System;
using System.Collections.Generic;
using TaleWorlds.Core;

namespace SettlementAutomationCore
{
    public enum TradeActionType { Buy, Sell, Slaughter }

    public class TradeAction
    {
        public EquipmentElement EquipmentElement { get; }
        public int Quantity { get; }
        // Optional exact total for a staged transfer. A changed quote rejects the sequence.
        public int? ExpectedGold { get; set; }
        public TradeActionType ActionType { get; }  // Buy, Sell, Slaughter

        public TradeAction(EquipmentElement equipmentElement, int quantity, TradeActionType actionType)
        {
            EquipmentElement = equipmentElement;
            Quantity = quantity;
            ActionType = actionType;
        }
    }

    public interface ITradeSequenceProvider : IFreeTradeAnalyzer
    {
        TradeSequence? PlanSequence(TradeContext context);
    }

    // Each batch has its own exchange history. The final batch stays open
    // for the provider's ordinary analysis after earlier batches commit.
    public sealed class TradeSequence
    {
        public IReadOnlyList<TradeProposal> Batches { get; }
        public Func<TradeContext, TradeProposal> Continue { get; }
        public TradeSequence? Fallback { get; set; }
        public Action? OnConfirmationFailed { get; set; }

        public TradeSequence(IReadOnlyList<TradeProposal> batches, Func<TradeContext, TradeProposal> continuation)
        {
            Batches = batches;
            Continue = continuation;
        }
    }

    public class TradeProposal
    {
        public List<TradeAction> Actions { get; }

        // For ordinary free trade, settle both directions together. Requires
        // distinct stacks and an exact gold total for every buy and sale.
        public bool RequireExactExchange { get; set; }

        public System.Action<IReadOnlyList<(ItemRosterElement Stack, int Gold)>, IReadOnlyList<(ItemRosterElement Stack, int Gold)>>? OnConfirmed { get; set; }

        public TradeProposal(List<TradeAction> actions)
        {
            Actions = actions ?? new List<TradeAction>();
        }
    }
}
