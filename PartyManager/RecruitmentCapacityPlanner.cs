using System;

namespace PartyManager
{
    internal static class RecruitmentCapacityPlanner
    {
        public static int GetMaxRecruitablePartySize(
            int partySizeLimit,
            int recruitUpToPartySizePercent,
            int availableGarrisonDonationSpace)
        {
            int normalLimit = (int)Math.Ceiling(partySizeLimit * Math.Max(1, Math.Min(100, recruitUpToPartySizePercent)) / 100.0);
            normalLimit = Math.Min(partySizeLimit, normalLimit);
            if (normalLimit < partySizeLimit)
            {
                return normalLimit;
            }

            return partySizeLimit + Math.Max(0, availableGarrisonDonationSpace);
        }

        public static int GetAvailableGarrisonDonationSpace(
            bool enableGarrisonDonation,
            int currentGarrisonSize,
            int garrisonPartySizeLimit)
        {
            if (!enableGarrisonDonation)
            {
                return 0;
            }

            return Math.Max(0, garrisonPartySizeLimit - currentGarrisonSize);
        }
    }
}

