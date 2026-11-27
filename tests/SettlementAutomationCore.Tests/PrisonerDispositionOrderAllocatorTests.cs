using System.Collections.Generic;
using System.Linq;
using SettlementAutomationCore;
using Xunit;

namespace SettlementAutomationCore.Tests
{
    public class PrisonerDispositionOrderAllocatorTests
    {
        [Fact]
        public void Allocate_LimitsDungeonDonationAndRansomsTheUnacceptedRemainder()
        {
            var allocations = AllocateCycle(availableDungeonCapacity: 3);

            Assert.Collection(
                allocations,
                order => AssertAllocation(order, "low", 2, PrisonerDispositionAction.DonateToDungeon),
                order => AssertAllocation(order, "high", 1, PrisonerDispositionAction.DonateToDungeon),
                order => AssertAllocation(order, "high", 3, PrisonerDispositionAction.Ransom));
        }

        [Fact]
        public void Allocate_FullDungeonRansomsAllEligiblePrisoners()
        {
            var allocations = AllocateCycle(availableDungeonCapacity: 0);

            Assert.Collection(
                allocations,
                order => AssertAllocation(order, "low", 2, PrisonerDispositionAction.Ransom),
                order => AssertAllocation(order, "high", 4, PrisonerDispositionAction.Ransom));
        }

        [Fact]
        public void Allocate_SufficientDungeonCapacityDoesNotRansomDonatedPrisoners()
        {
            var allocations = AllocateCycle(availableDungeonCapacity: 20);

            Assert.Collection(
                allocations,
                order => AssertAllocation(order, "low", 2, PrisonerDispositionAction.DonateToDungeon),
                order => AssertAllocation(order, "high", 4, PrisonerDispositionAction.DonateToDungeon));
        }

        [Fact]
        public void Allocate_AutoRansomOffLeavesUnacceptedDonationOverflowWithParty()
        {
            var requests = CycleRequests();
            var allocations = PrisonerDispositionOrderAllocator.Allocate(
                requests,
                AvailablePrisoners(),
                availableDungeonCapacity: 3,
                canRansom: false,
                canDonateToDungeon: true);

            Assert.Collection(
                allocations,
                order => AssertAllocation(order, "low", 2, PrisonerDispositionAction.DonateToDungeon),
                order => AssertAllocation(order, "high", 1, PrisonerDispositionAction.DonateToDungeon));
        }

        [Fact]
        public void Allocate_ClampsOrdersToAvailableStackAndDungeonCapacity()
        {
            var requests = new[]
            {
                Request("troop", 99, PrisonerDispositionAction.DonateToDungeon),
                Request("troop", 99, PrisonerDispositionAction.Ransom)
            };
            var available = new Dictionary<string, int> { ["troop"] = 5 };

            var allocations = PrisonerDispositionOrderAllocator.Allocate(
                requests,
                available,
                availableDungeonCapacity: 3,
                canRansom: true,
                canDonateToDungeon: true);

            Assert.Collection(
                allocations,
                order => AssertAllocation(order, "troop", 3, PrisonerDispositionAction.DonateToDungeon),
                order => AssertAllocation(order, "troop", 2, PrisonerDispositionAction.Ransom));
        }

        private static IReadOnlyList<AcceptedPrisonerDisposition<string>> AllocateCycle(int availableDungeonCapacity)
        {
            return PrisonerDispositionOrderAllocator.Allocate(
                CycleRequests(),
                AvailablePrisoners(),
                availableDungeonCapacity,
                canRansom: true,
                canDonateToDungeon: true);
        }

        private static IEnumerable<PrisonerDispositionRequest<string>> CycleRequests()
        {
            return new[]
            {
                Request("low", 2, PrisonerDispositionAction.DonateToDungeon),
                Request("high", 4, PrisonerDispositionAction.DonateToDungeon),
                Request("low", 2, PrisonerDispositionAction.Ransom),
                Request("high", 4, PrisonerDispositionAction.Ransom)
            };
        }

        private static IDictionary<string, int> AvailablePrisoners()
        {
            return new Dictionary<string, int> { ["low"] = 2, ["high"] = 4 };
        }

        private static PrisonerDispositionRequest<string> Request(
            string prisoner,
            int amount,
            PrisonerDispositionAction action)
        {
            return new PrisonerDispositionRequest<string>(prisoner, amount, action);
        }

        private static void AssertAllocation(
            AcceptedPrisonerDisposition<string> order,
            string prisoner,
            int amount,
            PrisonerDispositionAction action)
        {
            Assert.Equal(prisoner, order.Prisoner);
            Assert.Equal(amount, order.Amount);
            Assert.Equal(action, order.Action);
        }
    }
}
