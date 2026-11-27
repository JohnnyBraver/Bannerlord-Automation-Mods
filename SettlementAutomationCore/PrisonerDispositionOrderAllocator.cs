using System;
using System.Collections.Generic;
using System.Linq;

namespace SettlementAutomationCore
{
    internal sealed class PrisonerDispositionRequest<TPrisoner> where TPrisoner : notnull
    {
        public TPrisoner Prisoner { get; }
        public int Amount { get; }
        public PrisonerDispositionAction Action { get; }

        public PrisonerDispositionRequest(TPrisoner prisoner, int amount, PrisonerDispositionAction action)
        {
            Prisoner = prisoner;
            Amount = amount;
            Action = action;
        }
    }

    internal sealed class AcceptedPrisonerDisposition<TPrisoner> where TPrisoner : notnull
    {
        public TPrisoner Prisoner { get; }
        public int Amount { get; }
        public PrisonerDispositionAction Action { get; }

        public AcceptedPrisonerDisposition(TPrisoner prisoner, int amount, PrisonerDispositionAction action)
        {
            Prisoner = prisoner;
            Amount = amount;
            Action = action;
        }
    }

    internal static class PrisonerDispositionOrderAllocator
    {
        public static IReadOnlyList<AcceptedPrisonerDisposition<TPrisoner>> Allocate<TPrisoner>(
            IEnumerable<PrisonerDispositionRequest<TPrisoner>> requests,
            IDictionary<TPrisoner, int> availablePrisoners,
            int availableDungeonCapacity,
            bool canRansom,
            bool canDonateToDungeon)
            where TPrisoner : notnull
        {
            var remaining = new Dictionary<TPrisoner, int>(availablePrisoners);
            var accepted = new List<AcceptedPrisonerDisposition<TPrisoner>>();
            int remainingDungeonCapacity = Math.Max(0, availableDungeonCapacity);

            foreach (var request in requests ?? Enumerable.Empty<PrisonerDispositionRequest<TPrisoner>>())
            {
                if (request == null || request.Amount <= 0 ||
                    (request.Action == PrisonerDispositionAction.Ransom && !canRansom) ||
                    (request.Action == PrisonerDispositionAction.DonateToDungeon && !canDonateToDungeon) ||
                    (request.Action != PrisonerDispositionAction.Ransom && request.Action != PrisonerDispositionAction.DonateToDungeon))
                {
                    continue;
                }

                if (!remaining.TryGetValue(request.Prisoner, out int available) || available <= 0)
                    continue;

                int amount = Math.Min(request.Amount, available);
                if (request.Action == PrisonerDispositionAction.DonateToDungeon)
                {
                    amount = Math.Min(amount, remainingDungeonCapacity);
                    remainingDungeonCapacity -= amount;
                }

                if (amount <= 0)
                    continue;

                remaining[request.Prisoner] = available - amount;
                accepted.Add(new AcceptedPrisonerDisposition<TPrisoner>(request.Prisoner, amount, request.Action));
            }

            return accepted;
        }
    }
}
