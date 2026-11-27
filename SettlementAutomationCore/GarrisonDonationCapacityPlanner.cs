using System;

namespace SettlementAutomationCore
{
    internal static class GarrisonDonationCapacityPlanner
    {
        public static int GetAcceptedAmount(int requestedAmount, int availablePartyTroops, int availableGarrisonSpace)
        {
            return Math.Max(0, Math.Min(Math.Min(requestedAmount, availablePartyTroops), availableGarrisonSpace));
        }
    }
}
