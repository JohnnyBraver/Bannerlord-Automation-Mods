using PartyManager;
using Xunit;

namespace PartyManager.Tests
{
    public class RecruitmentCapacityPlannerTests
    {
        [Fact]
        public void GetMaxRecruitablePartySize_RespectsPercentBelowFullPartyLimit()
        {
            int limit = RecruitmentCapacityPlanner.GetMaxRecruitablePartySize(
                partySizeLimit: 120,
                recruitUpToPartySizePercent: 75,
                availableGarrisonDonationSpace: 90);

            Assert.Equal(90, limit);
        }

        [Fact]
        public void GetMaxRecruitablePartySize_AllowsGarrisonOverRecruitingOnlyAtFullPercent()
        {
            int limit = RecruitmentCapacityPlanner.GetMaxRecruitablePartySize(
                partySizeLimit: 120,
                recruitUpToPartySizePercent: 100,
                availableGarrisonDonationSpace: 20);

            Assert.Equal(140, limit);
        }

        [Fact]
        public void GetAvailableGarrisonDonationSpace_ReturnsZeroWhenDisabled()
        {
            Assert.Equal(0, RecruitmentCapacityPlanner.GetAvailableGarrisonDonationSpace(false, 10, 100));
        }

        [Fact]
        public void GetAvailableGarrisonDonationSpace_UsesTheGarrisonPartyLimit()
        {
            Assert.Equal(15, RecruitmentCapacityPlanner.GetAvailableGarrisonDonationSpace(true, 85, 100));
        }

        [Theory]
        [InlineData(100, 100, 0)]
        [InlineData(120, 100, 0)]
        public void GetAvailableGarrisonDonationSpace_ReturnsZeroWhenAtOrAboveInGameLimit(
            int currentGarrisonSize,
            int garrisonPartySizeLimit,
            int expected)
        {
            Assert.Equal(
                expected,
                RecruitmentCapacityPlanner.GetAvailableGarrisonDonationSpace(true, currentGarrisonSize, garrisonPartySizeLimit));
        }
    }
}

