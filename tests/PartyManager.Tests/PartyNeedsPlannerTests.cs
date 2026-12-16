using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using PartyManager.Helpers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using PartyManager;
using SettlementAutomationCore;
using Xunit;

namespace PartyManager.Tests
{
    public class PartyNeedsPlannerTests
    {
        [Fact]
        public void BuildRequests_LayersCriticalVarietyAndRoutineFood()
        {
            var options = DefaultOptions();
            var snapshot = new PartyNeedsSnapshot(40, 10, 10, new[] { "dates", "grain", "olives", "fish" });

            var requests = PartyNeedsPlanner.BuildRequests(snapshot, options).ToList();

            Assert.Equal(6, requests.Count);
            Assert.Equal(RequestType.ItemCategory, requests[0].Type);
            Assert.Equal("Food", requests[0].TargetId);
            Assert.Equal(RequestProfile.Critical, requests[0].Profile);
            Assert.Equal(9, requests[0].Priority);
            Assert.Equal(4, requests[0].Quantity);

            var variety = requests.Skip(1).Take(4).ToList();
            Assert.All(variety, request => Assert.Equal(RequestType.SpecificItem, request.Type));
            Assert.Equal(new[] { "dates", "fish", "grain", "olives" }, variety.Select(r => r.TargetId).ToArray());
            Assert.All(variety, request => Assert.Equal(5, request.Quantity));
            Assert.All(variety, request => Assert.Equal(RequestProfile.Essential, request.Profile));

            var routine = requests.Last();
            Assert.Equal(RequestType.ItemCategory, routine.Type);
            Assert.Equal("Food", routine.TargetId);
            Assert.Equal(20, routine.Quantity);
            Assert.Equal(RequestProfile.Routine, routine.Profile);
        }

        [Fact]
        public void BuildRequests_StillAddsRoutineFoodWhenVarietyItemsAreMissing()
        {
            var snapshot = new PartyNeedsSnapshot(40, 10, 10, Enumerable.Empty<string>());

            var requests = PartyNeedsPlanner.BuildRequests(snapshot, DefaultOptions()).ToList();

            Assert.Equal(2, requests.Count);
            Assert.Equal(RequestProfile.Critical, requests[0].Profile);
            Assert.Equal(RequestProfile.Routine, requests[1].Profile);
            Assert.Equal("Food", requests[1].TargetId);
        }

        [Theory]
        [InlineData(10, 0, 9)]
        [InlineData(10, 5, 5)]
        [InlineData(10, 9, 2)]
        [InlineData(10, 10, 1)]
        public void CalculateMountPriority_ScalesWithMissingRidingMounts(int infantry, int riding, int expected)
        {
            Assert.Equal(expected, PartyNeedsPlanner.CalculateMountPriority(infantry, riding));
        }

        [Fact]
        public void BuildRequests_AddsMountRequestOnlyWhenInfantryNeedRidingMounts()
        {
            var snapshot = new PartyNeedsSnapshot(30, 12, 6, Enumerable.Empty<string>());
            var options = DefaultOptions();
            options.AutoBuyFood = false;

            var request = PartyNeedsPlanner.BuildRequests(snapshot, options).Single();

            Assert.Equal(RequestType.ItemCategory, request.Type);
            Assert.Equal("Horse", request.TargetId);
            Assert.Equal(12, request.Quantity);
            Assert.Equal(RequestProfile.Routine, request.Profile);
            Assert.Equal(5, request.Priority);
            Assert.Equal(new[] { "horse" }, request.ItemCategoryIds.ToArray());
            Assert.Equal(RequestPriceReference.CategoryAverageValue, request.PriceReference);
        }

        [Fact]
        public void BuildRequests_DoesNotBuyUpgradeMountsByDefault()
        {
            var snapshot = new PartyNeedsSnapshot(30, 10, 5, Enumerable.Empty<string>(),
                upgradeMountNeeds: new[] { new UpgradeMountNeed("war_horse", 8, 0) });
            var options = DefaultOptions();
            options.AutoBuyFood = false;

            var requests = PartyNeedsPlanner.BuildRequests(snapshot, options).ToList();

            Assert.Single(requests);
            Assert.Equal(new[] { "horse" }, requests[0].ItemCategoryIds.ToArray());
        }

        [Fact]
        public void BuildRequests_AddsHighTierMountRequestWhenUpgradePolicyAllowsIt()
        {
            var snapshot = new PartyNeedsSnapshot(30, 0, 0, Enumerable.Empty<string>(),
                upgradeMountNeeds: new[] { new UpgradeMountNeed("war_horse", 8, 2) });
            var options = DefaultOptions();
            options.AutoBuyFood = false;
            options.UpgradeMountPurchaseMode = UpgradeMountPurchaseMode.CurrentMountedTroops;

            var request = PartyNeedsPlanner.BuildRequests(snapshot, options).Single();

            Assert.Equal("Horse", request.TargetId);
            Assert.Equal(8, request.Quantity);
            Assert.Equal(RequestProfile.Opportunistic, request.Profile);
            Assert.Equal(new[] { "war_horse" }, request.ItemCategoryIds.ToArray());
            Assert.Equal(RequestPriceReference.CategoryAverageValue, request.PriceReference);
        }

        [Fact]
        public void BuildRequests_UsesVanillaUpgradeCategoriesAndExistingPriceSelection()
        {
            var snapshot = new PartyNeedsSnapshot(30, 10, 10, Enumerable.Empty<string>(),
                upgradeMountNeeds: new[]
                {
                    new UpgradeMountNeed("horse", 8, 2),
                    new UpgradeMountNeed("war_horse", 3, 3)
                });
            var options = DefaultOptions();
            options.AutoBuyFood = false;
            options.AutoBuyMounts = false;
            options.UpgradeMountPurchaseMode = UpgradeMountPurchaseMode.AnyTroopWithMountedUpgrade;
            options.MountPriceReferenceMode = MountPriceReferenceMode.ExactHorseValue;

            var request = PartyNeedsPlanner.BuildRequests(snapshot, options).Single();

            Assert.Equal("horse", request.ItemCategoryIds.Single());
            Assert.Equal(RequestPriceReference.ExactItemValue, request.PriceReference);
            Assert.Equal(8, request.Quantity);
        }

        [Fact]
        public void UpgradeBuying_UsesNearestVanillaMountRequirement()
        {
            var ordinary = (ItemCategory)FormatterServices.GetUninitializedObject(typeof(ItemCategory));
            var warHorse = (ItemCategory)FormatterServices.GetUninitializedObject(typeof(ItemCategory));
            var laterUpgrade = Troop(warHorse);
            var longerBranch = Troop(null, laterUpgrade);
            var ordinaryUpgrade = Troop(ordinary);
            var recruit = Troop(null, longerBranch, ordinaryUpgrade);
            var mountCategories = new HashSet<ItemCategory> { ordinary, warHorse };

            Assert.Same(ordinary, TradeHelper.GetNextUpgradeMountCategory(recruit,
                UpgradeMountPurchaseMode.AnyTroopWithMountedUpgrade, mountCategories));
            Assert.Null(TradeHelper.GetNextUpgradeMountCategory(recruit, UpgradeMountPurchaseMode.Never, mountCategories));
        }

        private static CharacterObject Troop(ItemCategory? requirement, params CharacterObject[] targets)
        {
            var troop = (CharacterObject)FormatterServices.GetUninitializedObject(typeof(CharacterObject));
            typeof(CharacterObject).GetProperty(nameof(CharacterObject.UpgradeRequiresItemFromCategory))!
                .SetValue(troop, requirement, null);
            typeof(CharacterObject).GetProperty(nameof(CharacterObject.UpgradeTargets))!
                .SetValue(troop, targets, null);
            return troop;
        }

        private static PartyNeedsOptions DefaultOptions()
        {
            return new PartyNeedsOptions
            {
                AutoBuyFood = true,
                CriticalFoodDays = 2,
                PartyFoodDaysToKeep = 10,
                MinPartySizeForVariety = 20,
                AutoBuyMounts = true,
                CriticalFoodProfile = RequestProfile.Critical,
                FoodVarietyProfile = RequestProfile.Essential,
                FoodBufferProfile = RequestProfile.Routine,
                RidingMountProfile = RequestProfile.Routine,
                UpgradeMountProfile = RequestProfile.Opportunistic,
                UpgradeMountPurchaseMode = UpgradeMountPurchaseMode.Never,
                MountPriceReferenceMode = MountPriceReferenceMode.MountCategoryAverage
            };
        }
    }
}

