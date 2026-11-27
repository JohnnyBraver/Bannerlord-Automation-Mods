using SettlementAutomationCore;
using Xunit;

namespace SettlementAutomationCore.Tests
{
    public class GarrisonDonationCapacityPlannerTests
    {
        [Fact]
        public void GetAcceptedAmount_CapsDonationAtInGameGarrisonSpace()
        {
            int accepted = GarrisonDonationCapacityPlanner.GetAcceptedAmount(
                requestedAmount: 20,
                availablePartyTroops: 20,
                availableGarrisonSpace: 5);

            Assert.Equal(5, accepted);
        }

        [Fact]
        public void GetAcceptedAmount_ReturnsZeroWhenGarrisonIsAtOrAboveLimit()
        {
            Assert.Equal(0, GarrisonDonationCapacityPlanner.GetAcceptedAmount(10, 10, 0));
            Assert.Equal(0, GarrisonDonationCapacityPlanner.GetAcceptedAmount(10, 10, -5));
        }

        [Fact]
        public void GetAcceptedAmount_AlsoRespectsOrderAndPartyAvailability()
        {
            Assert.Equal(3, GarrisonDonationCapacityPlanner.GetAcceptedAmount(3, 8, 8));
            Assert.Equal(4, GarrisonDonationCapacityPlanner.GetAcceptedAmount(8, 4, 9));
        }
    }
}
