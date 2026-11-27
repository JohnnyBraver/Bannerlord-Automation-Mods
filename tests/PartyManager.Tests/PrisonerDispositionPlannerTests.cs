using System.Collections.Generic;
using System.Linq;
using PartyManager.Helpers;
using SettlementAutomationCore;
using Xunit;

namespace PartyManager.Tests
{
    public class PrisonerDispositionPlannerTests
    {
        [Fact]
        public void BuildOrders_ExcludesManuallyLockedStacksFromDonationAndRansom()
        {
            var prisoners = new[]
            {
                Candidate("locked", amount: 3, tier: 5),
                Candidate("available", amount: 2, tier: 2)
            };

            var orders = BuildOrders(prisoners, new HashSet<string> { "locked" });

            Assert.DoesNotContain(orders, order => order.PrisonerId == "locked");
            Assert.Contains(orders, order => order.PrisonerId == "available" && order.Action == PrisonerDispositionAction.DonateToDungeon);
            Assert.Contains(orders, order => order.PrisonerId == "available" && order.Action == PrisonerDispositionAction.Ransom);
        }

        [Fact]
        public void BuildOrders_DonatesInConfiguredTierOrderThenAddsFullStackRansomFallbacks()
        {
            var prisoners = new[]
            {
                Candidate("high", amount: 4, tier: 5),
                Candidate("low", amount: 2, tier: 2),
                Candidate("kept", amount: 6, tier: 4, shouldKeep: true),
                Candidate("hero", amount: 1, tier: 6, isHero: true)
            };

            var orders = BuildOrders(prisoners, new HashSet<string>(), prioritizeHighTierDonation: false);
            var donations = orders.Where(order => order.Action == PrisonerDispositionAction.DonateToDungeon).ToArray();
            var ransoms = orders.Where(order => order.Action == PrisonerDispositionAction.Ransom).ToArray();

            Assert.Equal(new[] { "low", "high" }, donations.Select(order => order.PrisonerId));
            Assert.Equal(new[] { 2, 4 }, donations.Select(order => order.Amount));
            Assert.Equal(new[] { "high", "low" }, ransoms.Select(order => order.PrisonerId));
            Assert.Equal(new[] { 4, 2 }, ransoms.Select(order => order.Amount));
            Assert.DoesNotContain(orders, order => order.PrisonerId == "kept" || order.PrisonerId == "hero");
        }

        [Fact]
        public void BuildOrders_AutoRansomOffLeavesDonationOverflowWithoutFallback()
        {
            var orders = PrisonerDispositionPlanner.BuildOrders(
                new[] { Candidate("troop", amount: 5, tier: 3) },
                new HashSet<string>(),
                canDonateToDungeon: true,
                autoDonatePrisoners: true,
                minDonateTier: 1,
                prioritizeHighTierDonation: true,
                canRansom: true,
                autoRansomPrisoners: false,
                keepHeroPrisoners: true);

            Assert.Single(orders);
            Assert.Equal(PrisonerDispositionAction.DonateToDungeon, orders[0].Action);
            Assert.Equal(5, orders[0].Amount);
        }

        private static IReadOnlyList<PlannedPrisonerDispositionOrder> BuildOrders(
            IReadOnlyList<PrisonerDispositionCandidate> prisoners,
            ISet<string> lockedIds,
            bool prioritizeHighTierDonation = true)
        {
            return PrisonerDispositionPlanner.BuildOrders(
                prisoners,
                lockedIds,
                canDonateToDungeon: true,
                autoDonatePrisoners: true,
                minDonateTier: 1,
                prioritizeHighTierDonation: prioritizeHighTierDonation,
                canRansom: true,
                autoRansomPrisoners: true,
                keepHeroPrisoners: true);
        }

        private static PrisonerDispositionCandidate Candidate(
            string id,
            int amount,
            int tier,
            bool isHero = false,
            bool shouldKeep = false)
        {
            return new PrisonerDispositionCandidate(id, amount, tier, isHero, shouldKeep);
        }
    }
}
