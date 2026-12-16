using System.Collections.Generic;
using System.Linq;

namespace SettlementAutomationCore
{
    internal static class RequestPolicy
    {
        public static int GetProfileOrder(RequestProfile profile)
        {
            return profile switch
            {
                RequestProfile.Critical => 0,
                RequestProfile.Essential => 1,
                RequestProfile.Routine => 2,
                RequestProfile.Opportunistic => 3,
                RequestProfile.Luxury => 4,
                _ => 99
            };
        }

        public static IReadOnlyList<AutomationRequest> SortRequests(IEnumerable<AutomationRequest> requests)
        {
            return (requests ?? Enumerable.Empty<AutomationRequest>())
                .OrderBy(r => GetProfileOrder(r.Profile))
                .ThenByDescending(r => r.Priority)
                .ToList();
        }

        public static bool CreatesImplicitSellReservation(AutomationRequest request)
        {
            return request.QuantityMode != RequestQuantityMode.PurchaseCount;
        }

        public static int GetGoldReserveForRequest(
            AutomationRequest request,
            int minimumGoldReserve,
            int minDaysExpensesToKeep,
            int dailyWage)
        {
            if (request.BudgetPolicy == BudgetPolicyKind.ExplicitReserve)
            {
                return request.ExplicitGoldReserve;
            }

            return System.Math.Max(minimumGoldReserve, dailyWage * minDaysExpensesToKeep);
        }

        public static float? GetPriceLimitMultiplier(RequestProfile profile, float essentialPriceLimitMultiplier,
            float routinePriceLimitMultiplier, float opportunisticPriceLimitMultiplier)
        {
            return profile switch
            {
                RequestProfile.Essential => essentialPriceLimitMultiplier,
                RequestProfile.Routine => routinePriceLimitMultiplier,
                RequestProfile.Opportunistic => opportunisticPriceLimitMultiplier,
                _ => null
            };
        }

        public static string DescribeRequest(AutomationRequest request)
        {
            string target = request.QuantityMode == RequestQuantityMode.PurchaseCount
                ? $"{request.MarketCandidates.Count} market candidates"
                : request.TargetId;
            string reserve = request.BudgetPolicy == BudgetPolicyKind.ExplicitReserve
                ? $"explicitReserve={request.ExplicitGoldReserve}"
                : "coreReserve";
            string itemCategories = request.ItemCategoryIds.Count > 0
                ? $" categories={string.Join(",", request.ItemCategoryIds)}"
                : "";
            string priceReference = request.PriceReference == RequestPriceReference.CategoryAverageValue
                ? " price=CategoryAverage"
                : "";
            return $"{request.RequestorId} {request.Profile}/{request.Priority} {request.QuantityMode} {request.Type}:{target} qty={request.Quantity} {reserve}{itemCategories}{priceReference}";
        }
    }
}

