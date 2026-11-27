using System.Collections.Generic;
using System.Linq;
using SettlementAutomationCore;

namespace PartyManager.Helpers
{
    internal sealed class PrisonerDispositionCandidate
    {
        public string PrisonerId { get; }
        public int Amount { get; }
        public int Tier { get; }
        public bool IsHero { get; }
        public bool ShouldKeep { get; }

        public PrisonerDispositionCandidate(string prisonerId, int amount, int tier, bool isHero, bool shouldKeep)
        {
            PrisonerId = prisonerId;
            Amount = amount;
            Tier = tier;
            IsHero = isHero;
            ShouldKeep = shouldKeep;
        }
    }

    internal sealed class PlannedPrisonerDispositionOrder
    {
        public string PrisonerId { get; }
        public int Amount { get; }
        public PrisonerDispositionAction Action { get; }

        public PlannedPrisonerDispositionOrder(string prisonerId, int amount, PrisonerDispositionAction action)
        {
            PrisonerId = prisonerId;
            Amount = amount;
            Action = action;
        }
    }

    internal static class PrisonerDispositionPlanner
    {
        public static IReadOnlyList<PlannedPrisonerDispositionOrder> BuildOrders(
            IReadOnlyList<PrisonerDispositionCandidate> prisoners,
            ISet<string> lockedPrisonerIds,
            bool canDonateToDungeon,
            bool autoDonatePrisoners,
            int minDonateTier,
            bool prioritizeHighTierDonation,
            bool canRansom,
            bool autoRansomPrisoners,
            bool keepHeroPrisoners)
        {
            var orders = new List<PlannedPrisonerDispositionOrder>();
            if (prisoners == null)
                return orders;

            if (canDonateToDungeon && autoDonatePrisoners)
            {
                var donationCandidates = prisoners
                    .Where(prisoner => prisoner.Amount > 0 &&
                                       !prisoner.IsHero &&
                                       !prisoner.ShouldKeep &&
                                       !lockedPrisonerIds.Contains(prisoner.PrisonerId) &&
                                       prisoner.Tier >= minDonateTier);

                donationCandidates = prioritizeHighTierDonation
                    ? donationCandidates.OrderByDescending(prisoner => prisoner.Tier)
                    : donationCandidates.OrderBy(prisoner => prisoner.Tier);

                foreach (var prisoner in donationCandidates)
                {
                    orders.Add(new PlannedPrisonerDispositionOrder(
                        prisoner.PrisonerId,
                        prisoner.Amount,
                        PrisonerDispositionAction.DonateToDungeon));
                }
            }

            if (canRansom && autoRansomPrisoners)
            {
                foreach (var prisoner in prisoners)
                {
                    if (prisoner.Amount <= 0 ||
                        lockedPrisonerIds.Contains(prisoner.PrisonerId) ||
                        (prisoner.IsHero && keepHeroPrisoners) ||
                        prisoner.ShouldKeep)
                    {
                        continue;
                    }

                    // Submit the full stack as a fallback. Core consumes only the amount
                    // that remains after accepted dungeon donations.
                    orders.Add(new PlannedPrisonerDispositionOrder(
                        prisoner.PrisonerId,
                        prisoner.Amount,
                        PrisonerDispositionAction.Ransom));
                }
            }

            return orders;
        }
    }
}
