using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using SettlementAutomationCore;
using SettlementAutomationCore.Helpers;
using SettlementAutomationCore.Transactions;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.Core;
using Xunit;

namespace SettlementAutomationCore.Tests
{
    public class RequestPolicyTests
    {
        [Fact]
        public void PenCannocStagedExchangeRequiresOnlyTheNetSpend()
        {
            var actions = new List<TradeAction>();
            void Add(string id, int quantity, int total, TradeActionType type) =>
                actions.Add(new TradeAction(new EquipmentElement(new ItemObject(id), null, null!, false),
                    quantity, type) { ExpectedGold = total });
            Add("grain", 146, 1190, TradeActionType.Sell);
            // Aggregate purchases to isolate the purse check.
            Add("basket", 79, 7766, TradeActionType.Buy);
            var proposal = new TradeProposal(actions) { RequireExactExchange = true };
            Assert.True(SubModule.CanStageExchange(proposal, 6576, 0));
            Assert.False(SubModule.CanStageExchange(proposal, 6575, 0));
            actions.Add(actions[0]);
            Assert.False(SubModule.CanStageExchange(proposal, 6576, 0));
            actions.RemoveAt(2);
            actions[0].ExpectedGold = null;
            Assert.False(SubModule.CanStageExchange(proposal, 6576, 0));
        }

        [Fact]
        public void PenCannocExactExchangeCanReplaceCargoButCannotIncreaseTheDeficit()
        {
            const float opening = -688.2f;
            int MaxBuy(float freed) => SubModule.LimitCargoPurchase(100, opening + freed, 10,
                SubModule.StagedRestoration(opening, opening + freed, 10, 100));
            Assert.Equal(0, MaxBuy(0));
            Assert.Equal(0, MaxBuy(9));
            Assert.Equal(1, MaxBuy(10));
            Assert.Equal(3, MaxBuy(30));
            Assert.Equal(70, MaxBuy(700));
            Assert.Equal(0, SubModule.LimitCargoPurchase(1, opening + 10, 10, 0));
        }

        [Theory]
        [InlineData(-0.19f)]
        [InlineData(0.24f)]
        [InlineData(0.26f)]
        [InlineData(0.30f)]
        public void RoutineDoesNotReadHiddenNeutralDeviations(float deviation)
        {
            foreach (int quote in new[] { 51, 59, 89, 100, 191 })
            {
                var reference = PlayerMarketPricing.FromTooltip(quote, deviation)!;
                Assert.True(reference.GetVerifiedCap(1.25f) < quote);
                Assert.Equal((double)quote, reference.GetVerifiedCap(Settings.DefaultRoutinePriceLimitMultiplier));
                Assert.Equal((double)quote, reference.GetVerifiedCap(1.30000007f));
            }
        }

        [Fact]
        public void OverweightStagedPurchaseCanRestoreOnlyReleasedCargo()
        {
            const int released = 526 - 6;
            const float initial = -1250f;
            float balance = initial + released * 10;
            int restore = SubModule.StagedRestoration(initial, balance, 10, released);
            Assert.Equal(520, SubModule.LimitCargoPurchase(520, balance, 10, restore));
            Assert.Equal(520, SubModule.LimitCargoPurchase(521, balance, 10, restore));
            Assert.Equal(395, SubModule.LimitCargoPurchase(520, balance, 10, 0));
            Assert.Equal(0, SubModule.LimitCargoPurchase(1, balance - 520 * 10, 10, 0));
        }

        [Theory]
        [InlineData(-120, -100, 2, 2)]
        [InlineData(-120, -110, 2, 1)]
        [InlineData(-120, -120, 2, 0)]
        [InlineData(-120, 200, 0, 0)]
        [InlineData(-120, 200, 2, 2)]
        [InlineData(0, 200, 2, 0)]
        public void RestorationUsesUnmatchedUnitsAndOpeningDeficit(float opening, float current, int sold, int expected)
        {
            Assert.Equal(expected, SubModule.StagedRestoration(opening, current, 10, sold));
        }

        [Theory]
        [InlineData(1, 0, false, true)] // A staged rebuy has already restored the roster.
        [InlineData(0, 1, false, true)]
        [InlineData(1, 1, false, true)]
        [InlineData(0, 0, false, false)]
        [InlineData(0, 0, true, true)]
        public void TradeCommitChecksBatchHistoryEvenWhenRostersMatch(int sales, int buys, bool changed, bool expected)
        {
            Assert.Equal(expected, SubModule.NeedsTradeCommit(sales, buys, changed));
        }

        [Theory]
        [InlineData(1000, 500, 0, 500, true)]
        [InlineData(1000, 499, 0, 500, false)]
        [InlineData(1000, 1000, 0, 0, true)]
        [InlineData(500, 600, 100, 0, true)]
        [InlineData(500, 601, 100, 0, false)]
        [InlineData(500, 0, 0, 500, false)]
        public void ExactExchangeChecksBothPursesAfterNetting(int sales, int buys, int player, int merchant, bool expected)
        {
            Assert.Equal(expected, SubModule.CanSettle(sales, buys, player, merchant));
        }

        [Fact]
        public void SortRequests_OrdersByProfileThenPriorityDescending()
        {
            var requests = new[]
            {
                Request("routine-low", RequestProfile.Routine, 1),
                Request("critical-low", RequestProfile.Critical, 1),
                Request("critical-high", RequestProfile.Critical, 9),
                Request("luxury-high", RequestProfile.Luxury, 9),
                Request("essential", RequestProfile.Essential, 5),
                Request("opportunistic", RequestProfile.Opportunistic, 5)
            };

            var sorted = RequestPolicy.SortRequests(requests).Select(r => r.RequestorId).ToList();

            Assert.Equal(
                new[] { "critical-high", "critical-low", "essential", "routine-low", "opportunistic", "luxury-high" },
                sorted);
        }

        [Theory]
        [InlineData(RequestProfile.Critical, 250, true)]
        [InlineData(RequestProfile.Essential, 150, true)]
        [InlineData(RequestProfile.Essential, 151, false)]
        [InlineData(RequestProfile.Routine, 150, true)]
        [InlineData(RequestProfile.Routine, 151, false)]
        [InlineData(RequestProfile.Opportunistic, 110, true)]
        [InlineData(RequestProfile.Opportunistic, 111, false)]
        [InlineData(RequestProfile.Luxury, 500, true)]
        public void IsPriceAllowedForProfile_AppliesCapsToEssentialRoutineAndOpportunistic(RequestProfile profile, int price, bool expected)
        {
            float? multiplier = RequestPolicy.GetPriceLimitMultiplier(profile, 1.5f, 1.5f, 1.1f);
            var reference = new MarketPriceReference(100, 120, "test reference");
            Assert.Equal(expected, !multiplier.HasValue || price <= reference.GetVerifiedCap(multiplier.Value));
        }

        [Fact]
        public void MarketReference_NearAverageUsesTheVisibleBand()
        {
            var below = PlayerMarketPricing.FromTooltip(130, -0.19f);
            var above = PlayerMarketPricing.FromTooltip(130, 0.29f);

            Assert.NotNull(below);
            Assert.NotNull(above);
            Assert.Equal(100, below!.Minimum, 6);
            Assert.Equal(below.Minimum, above!.Minimum);
            Assert.Equal(162.5, above.Maximum, 6);
        }

        [Theory]
        [InlineData(75, -0.248f, -0.251f, 0.755)]
        [InlineData(140, 0.398f, 0.401f, 1.405)]
        public void MarketReference_UsesTheRoundedTooltipAndConservativeBound(
            int quote, float firstDeviation, float secondDeviation, double maximumPriceFactor)
        {
            var first = PlayerMarketPricing.FromTooltip(quote, firstDeviation);
            var second = PlayerMarketPricing.FromTooltip(quote, secondDeviation);

            Assert.NotNull(first);
            Assert.NotNull(second);
            Assert.Equal(quote / maximumPriceFactor, first!.Minimum, 6);
            Assert.Equal(first.Minimum, second!.Minimum);
        }

        [Fact]
        public void MarketReference_VillageQuoteWithBoundTownDiscountCanMeetCap()
        {
            var reference = PlayerMarketPricing.FromTooltip(75, -0.28f, "village quote 75d, test town");

            Assert.NotNull(reference);
            Assert.Contains("bound-town tooltip", reference!.Source);
            Assert.Equal(74 / 0.725, reference.Minimum, 6);
            Assert.True(75 <= reference.GetVerifiedCap(0.75f));
        }

        [Fact]
        public void MarketReference_VillageGoldTooltipDoesNotBypassRoutineCap()
        {
            var reference = PlayerMarketPricing.FromTooltip(130, 0.1f, "village quote 130d, test town");

            Assert.NotNull(reference);
            Assert.Equal(129 / 1.30, reference!.Minimum, 6);
            Assert.True(130 > reference.GetVerifiedCap(1.25f));
        }

        [Fact]
        public void MarketReference_RequiresPlayerPriceEvidence()
        {
            Assert.Null(PlayerMarketPricing.FromTooltip(0, -0.25f));
            Assert.Null(PlayerMarketPricing.Average(Array.Empty<MarketPriceReference>()));
        }

        [Fact]
        public void MarketReference_VillageSellUsesTheUpperRoundedQuoteBound()
        {
            var reference = PlayerMarketPricing.FromTooltip(100, 0.40f, "village sell", isSelling: true);

            Assert.NotNull(reference);
            Assert.Equal(101 / 1.395, reference!.Maximum, 6);
        }

        [Theory]
        [InlineData(50, 200, false, true)]
        [InlineData(50, 200, true, false)]
        [InlineData(100, 200, true, true)]
        [InlineData(100, 105, true, false)]
        public void MarketReference_RumorUsesTheSideVanillaDisplays(int buy, int sell, bool isSelling, bool expected)
        {
            Assert.Equal(expected, PlayerMarketPricing.IsVisibleRumorQuote(buy, sell, 100, 100, isSelling));
        }

        [Fact]
        public void GetGoldReserveForRequest_UsesExplicitReserveForLuxuryArmorStyleRequests()
        {
            var request = AutomationRequest.ForMarketItems(
                "EquipmentManager",
                new[] { MarketItem("armor_a") },
                1,
                RequestProfile.Luxury,
                5,
                25000);

            int reserve = RequestPolicy.GetGoldReserveForRequest(request, 1000, 10, 400);

            Assert.Equal(25000, reserve);
        }

        [Fact]
        public void CreatesImplicitSellReservation_IgnoresPurchaseCountMarketRequests()
        {
            var market = AutomationRequest.ForMarketItems("EquipmentManager", new[] { MarketItem("armor_a") }, 1);
            var food = AutomationRequest.ForInventoryTarget("PartyManager", RequestType.ItemCategory, "Food", 10, RequestProfile.Critical);

            Assert.False(RequestPolicy.CreatesImplicitSellReservation(market));
            Assert.True(RequestPolicy.CreatesImplicitSellReservation(food));
        }

        [Fact]
        public void InventoryItemView_MatchesExactItemAndModifierIdentity()
        {
            var item = Item("armor_a");
            var fine = Modifier("fine");
            var cracked = Modifier("cracked");
            var view = new InventoryItemView(
                InventoryLogic.InventorySide.OtherInventory,
                new EquipmentElement(item, fine, null!, false),
                1,
                100,
                InventoryItemCategory.Armor);

            Assert.True(view.MatchesEquipmentElement(new EquipmentElement(item, fine, null!, false)));
            Assert.False(view.MatchesEquipmentElement(new EquipmentElement(item, cracked, null!, false)));
            Assert.False(view.MatchesEquipmentElement(new EquipmentElement(Item("armor_b"), fine, null!, false)));
        }

        [Fact]
        public void MarketItemRequest_MatchesExactItemAndModifierIdentity()
        {
            var item = Item("armor_a");
            var fine = Modifier("fine");
            var cracked = Modifier("cracked");
            var request = AutomationRequest.ForMarketItems(
                "EquipmentManager",
                new[]
                {
                    new InventoryItemView(
                        InventoryLogic.InventorySide.OtherInventory,
                        new EquipmentElement(item, fine, null!, false),
                        1,
                        100,
                        InventoryItemCategory.Armor)
                },
                1);

            Assert.True(request.MatchesEquipmentElement(new EquipmentElement(item, fine, null!, false)));
            Assert.False(request.MatchesEquipmentElement(new EquipmentElement(item, cracked, null!, false)));
            Assert.False(request.MatchesEquipmentElement(new EquipmentElement(Item("armor_b"), fine, null!, false)));
        }

        [Fact]
        public void MarketActivitySummary_AggregatesAndLimitsInGameSummary()
        {
            var summary = new MarketActivitySummary();
            summary.AddBought("Grain", 3, 60);
            summary.AddBought("Grain", 2, 40);
            summary.AddSold("Sword", 1, 250);
            summary.AddSlaughtered("Hog", 4);
            summary.AddGoldDelta(-125);

            var inGame = summary.BuildInGameLines("Sargot", "123 / 456 capacity (27%)");
            string log = summary.BuildLogSummary("Sargot");

            Assert.Contains(inGame, line => line.Contains("Purchases: -100d"));
            Assert.Contains(inGame, line => line.Contains("Sales: +250d"));
            Assert.Contains(inGame, line => line.Contains("Bought: 5x Grain (-100d)"));
            Assert.Contains(inGame, line => line.Contains("Sold: 1x Sword (+250d)"));
            Assert.Contains(inGame, line => line.Contains("Slaughtered: 4x Hog"));
            Assert.Contains(inGame, line => line.Contains("Cargo: 123 / 456 capacity (27%)"));
            Assert.Contains("Gold change: -125d", log);
            Assert.Contains("Bought: 5x Grain (-100d)", log);
            Assert.Contains("Sold: 1x Sword (+250d)", log);
        }

        [Fact]
        public void MarketActivitySummary_ExportsAggregatedReportItems()
        {
            var summary = new MarketActivitySummary();
            summary.AddBought("Armor", InventoryItemCategory.Armor, 1, 2000);
            summary.AddBought("Grain", InventoryItemCategory.Food, 3, 60);
            summary.AddBought("Grain", InventoryItemCategory.Food, 2, 40);
            summary.AddSold("Sword", InventoryItemCategory.Weapon, 1, 250);

            Assert.Equal(new[] { "Grain", "Armor" }, summary.BoughtItems.Select(item => item.ItemName).ToArray());
            Assert.Equal(5, summary.BoughtItems[0].Quantity);
            Assert.Equal(100, summary.BoughtItems[0].Gold);
            Assert.Equal(InventoryItemCategory.Food, summary.BoughtItems[0].Category);
            Assert.Equal("Food", summary.BoughtItems[0].CategoryName);
            Assert.Equal("Sword", summary.SoldItems.Single().ItemName);
            Assert.Equal(InventoryItemCategory.Weapon, summary.SoldItems.Single().Category);
        }

        [Fact]
        public void GenericProviderActivitySummary_GroupsItemsByCategory()
        {
            var report = new AutomationProviderReport(
                "TradeOptimizer",
                AutomationTransactionStage.FreeTrade,
                new[]
                {
                    new AutomationReportItem("Grain", InventoryItemCategory.Food, 5, 100),
                    new AutomationReportItem("Fish", InventoryItemCategory.Food, 4, 80),
                    new AutomationReportItem("Butter", InventoryItemCategory.Food, 3, 120),
                    new AutomationReportItem("Cheese", InventoryItemCategory.Food, 2, 90),
                    new AutomationReportItem("Date Fruit", InventoryItemCategory.Food, 1, 70),
                    new AutomationReportItem("Body Armor", InventoryItemCategory.Armor, 1, 2000)
                },
                new List<AutomationReportItem>(),
                new List<AutomationReportItem>());

            string summary = SubModule.BuildGenericProviderActivitySummary(report);

            Assert.Contains("bought Armor 1x (-2000d)", summary);
            Assert.Contains("Food 15x (-460d)", summary);
            Assert.DoesNotContain("Date Fruit", summary);
        }

        [Fact]
        public void BuildGenericProviderReportLine_UsesShortCoreSummary()
        {
            var equipmentReport = new AutomationProviderReport(
                "EquipmentManager",
                AutomationTransactionStage.PriorityRequest,
                new[]
                {
                    new AutomationReportItem("Blackened Armor", InventoryItemCategory.Armor, 1, 2096)
                },
                new List<AutomationReportItem>(),
                new List<AutomationReportItem>());
            var tradeReport = new AutomationProviderReport(
                "TradeOptimizer",
                AutomationTransactionStage.FreeTrade,
                new[]
                {
                    new AutomationReportItem("Clay", InventoryItemCategory.TradeGood, 44, 352)
                },
                new List<AutomationReportItem>(),
                new List<AutomationReportItem>());

            string equipmentLine = SubModule.BuildGenericProviderReportLine(equipmentReport);
            string tradeLine = SubModule.BuildGenericProviderReportLine(tradeReport);

            Assert.Equal("[Core] Equipment requests: bought Armor 1x (-2096d)", equipmentLine);
            Assert.Equal("[Core] Free trade: bought Trade goods 44x (-352d)", tradeLine);
        }

        [Fact]
        public void BuildGenericProviderReportLine_SummarizesMixedFreeTrade()
        {
            var report = new AutomationProviderReport(
                "TradeOptimizer",
                AutomationTransactionStage.FreeTrade,
                new[]
                {
                    new AutomationReportItem("Clay", InventoryItemCategory.TradeGood, 44, 352),
                    new AutomationReportItem("Grain", InventoryItemCategory.Food, 5, 75)
                },
                new[]
                {
                    new AutomationReportItem("Wine", InventoryItemCategory.TradeGood, 7, 490),
                    new AutomationReportItem("Hog", InventoryItemCategory.Livestock, 2, 120)
                },
                new List<AutomationReportItem>());

            string line = SubModule.BuildGenericProviderReportLine(report);

            Assert.Equal("[Core] Free trade: sold Livestock 2x (+120d), Trade goods 7x (+490d); bought Food 5x (-75d), Trade goods 44x (-352d)", line);
        }

        [Fact]
        public void SelectCoreSummaryReports_UsesSilentModsOrFullMode()
        {
            var reports = new List<AutomationProviderReport>
            {
                Report("EquipmentManager", AutomationTransactionStage.PriorityRequest),
                Report("TradeOptimizer", AutomationTransactionStage.FreeTrade)
            };
            var displayedProviderKeys = new HashSet<string> { "EquipmentManager:PriorityRequest" };

            var silent = SubModule.SelectCoreSummaryReports(reports, displayedProviderKeys, CoreReportingMode.SilentMods);
            var full = SubModule.SelectCoreSummaryReports(reports, displayedProviderKeys, CoreReportingMode.Full);
            var off = SubModule.SelectCoreSummaryReports(reports, displayedProviderKeys, CoreReportingMode.Off);

            Assert.Equal(new[] { "TradeOptimizer" }, silent.Select(report => report.ProviderName).ToArray());
            Assert.Equal(new[] { "EquipmentManager", "TradeOptimizer" }, full.Select(report => report.ProviderName).ToArray());
            Assert.Empty(off);
        }

        [Fact]
        public void GetProviderHeaderColor_DerivesStableColorsAndUsesProviderOverride()
        {
            var customProvider = new StyledReportProvider();

            uint tradeColor = SubModule.GetProviderHeaderColor("TradeOptimizer");

            Assert.Equal(tradeColor, SubModule.GetProviderHeaderColor("tradeoptimizer"));
            Assert.NotEqual(tradeColor, SubModule.GetProviderHeaderColor("EquipmentManager"));
            Assert.Equal(0xFFu, tradeColor & 0xFFu);
            Assert.Equal(0x11223344u, SubModule.GetProviderHeaderColor("AnyProvider", customProvider));
        }

        [Fact]
        public void BuildRejectedOrderLogLine_IncludesReasonCodeAndDetail()
        {
            string line = SubModule.BuildRejectedOrderLogLine(
                "Sargot",
                "PartyManager Routine/0 DesiredInventoryCount ItemCategory:Food qty=10 reserve=Core",
                RejectedOrderReason.CargoCapacityExceeded,
                "Grain would exceed cargo capacity");

            Assert.Contains("Request skipped at Sargot", line);
            Assert.Contains("PartyManager", line);
            Assert.Contains("[CargoCapacityExceeded]", line);
            Assert.Contains("Grain would exceed cargo capacity", line);
        }

        [Theory]
        [InlineData(1000f, 800f, 10, 100f)]
        [InlineData(1000f, 920f, 10, 0f)]
        [InlineData(1000f, 500f, 0, 500f)]
        [InlineData(1000f, 500f, 150, 0f)]
        public void CalculateFreeCargoCapacity_ReservesConfiguredCapacity(float capacity, float currentWeight, int reservePercent, float expected)
        {
            Assert.Equal(expected, TradeContextFactory.CalculateFreeCargoCapacity(capacity, currentWeight, reservePercent));
        }

        [Theory]
        [InlineData(true, false, false, false, false, true)]
        [InlineData(false, true, false, false, false, true)]
        [InlineData(false, true, true, false, false, false)]
        [InlineData(false, true, false, true, false, false)]
        [InlineData(false, true, false, false, true, false)]
        [InlineData(false, false, false, false, false, false)]
        public void CanRunNotableRecruitment_GatesHostileAndRaidedSettlements(
            bool isTown,
            bool isVillage,
            bool isAtWar,
            bool isRaided,
            bool isUnderRaid,
            bool expected)
        {
            Assert.Equal(expected, SubModule.CanRunNotableRecruitment(isTown, isVillage, isAtWar, isRaided, isUnderRaid));
        }

        [Theory]
        [InlineData(true, true, true, false, false)]
        [InlineData(false, true, true, true, true)]
        [InlineData(false, true, false, true, false)]
        [InlineData(false, false, true, false, true)]
        public void AutomationPhasePolicy_VillageRequiresPeaceAndAvailableAction(
            bool hostile, bool tradeAvailable, bool recruitAvailable, bool expectTrade, bool expectRecruitment)
        {
            var policy = SubModule.AutomationPhasePolicy.ForFacts(
                isTown: false,
                isVillage: true,
                isCastle: false,
                isHostile: hostile,
                isSameFaction: false,
                isOwnedByPlayerClan: false,
                isRaidedOrUnderRaid: false,
                marketTradeAvailable: tradeAvailable,
                recruitmentAvailable: recruitAvailable);

            Assert.Equal(expectTrade, policy.FreeTrade);
            Assert.Equal(expectTrade, policy.PriorityNeeds);
            Assert.Equal(expectRecruitment, policy.Recruitment);
            Assert.False(policy.GarrisonDonation);
            Assert.False(policy.DungeonDonation);
        }

        [Fact]
        public void ApplyTradeGoldDelta_AppliesOnlyBalanceDifference()
        {
            var deltas = new List<int>();

            int updated = InventoryHelper.ApplyTradeGoldDelta(1000, 740, deltas.Add);

            Assert.Equal(740, updated);
            Assert.Equal(new[] { -260 }, deltas);

            updated = InventoryHelper.ApplyTradeGoldDelta(updated, 740, deltas.Add);

            Assert.Equal(740, updated);
            Assert.Equal(new[] { -260 }, deltas);
        }

        [Fact]
        public void AutomationPhasePolicy_GatesKeepDonationBySameFaction()
        {
            var neutralCastle = SubModule.AutomationPhasePolicy.ForFacts(
                isTown: false,
                isVillage: false,
                isCastle: true,
                isHostile: false,
                isSameFaction: false,
                isOwnedByPlayerClan: false,
                isRaidedOrUnderRaid: false);
            var sameFactionCastle = SubModule.AutomationPhasePolicy.ForFacts(
                isTown: false,
                isVillage: false,
                isCastle: true,
                isHostile: false,
                isSameFaction: true,
                isOwnedByPlayerClan: false,
                isRaidedOrUnderRaid: false);

            Assert.False(neutralCastle.GarrisonDonation);
            Assert.False(neutralCastle.DungeonDonation);
            Assert.True(sameFactionCastle.GarrisonDonation);
            Assert.True(sameFactionCastle.DungeonDonation);
        }

        [Fact]
        public void AutomationPhasePolicy_AllowsOwnedCastleFiefAutomationWithoutMarket()
        {
            var policy = SubModule.AutomationPhasePolicy.ForFacts(
                isTown: false,
                isVillage: false,
                isCastle: true,
                isHostile: false,
                isSameFaction: true,
                isOwnedByPlayerClan: true,
                isRaidedOrUnderRaid: false);

            Assert.True(policy.FiefMinimum);
            Assert.True(policy.FiefSurplus);
            Assert.True(policy.GarrisonDonation);
            Assert.True(policy.DungeonDonation);
            Assert.False(policy.FreeTrade);
            Assert.False(policy.PreSell);
            Assert.False(policy.Tavern);
        }

        [Fact]
        public void AutomationPhasePolicy_RaidedSettlementsSkipMarketRecruitmentAndDonation()
        {
            var policy = SubModule.AutomationPhasePolicy.ForFacts(
                isTown: true,
                isVillage: false,
                isCastle: false,
                isHostile: false,
                isSameFaction: true,
                isOwnedByPlayerClan: true,
                isRaidedOrUnderRaid: true);

            Assert.False(policy.FreeTrade);
            Assert.False(policy.Recruitment);
            Assert.False(policy.GarrisonDonation);
            Assert.False(policy.DungeonDonation);
            Assert.True(policy.FiefMinimum);
            Assert.True(policy.FiefSurplus);
        }

        [Fact]
        public void ConsumeSellableItems_ReducesOnlyMatchingIdentity()
        {
            var item = Item("grain");
            var fine = Modifier("fine");
            var cracked = Modifier("cracked");
            var fineElement = new EquipmentElement(item, fine, null!, false);
            var crackedElement = new EquipmentElement(item, cracked, null!, false);
            var sellableItems = new[]
            {
                new SellableItem(fineElement, 5),
                new SellableItem(crackedElement, 7)
            };

            var updated = SubModule.ConsumeSellableItems(sellableItems, fineElement, 3).ToList();

            Assert.Equal(2, updated[0].AvailableQuantity);
            Assert.Equal(7, updated[1].AvailableQuantity);
        }

        [Theory]
        [InlineData(204, 204, 1000, 11, 90)]
        [InlineData(5, 4, 1000, 10, 4)]
        [InlineData(5, 5, 10, 11, 0)]
        [InlineData(5, 5, 1000, 0, 0)]
        [InlineData(5, 5, 0, 10, 0)]
        public void ClampSellQuantityToMerchantGold_NeverSellsMoreThanSettlementCanPay(
            int requestedQuantity,
            int availableQuantity,
            int availableMerchantGold,
            int unitSellPrice,
            int expected)
        {
            int actual = SubModule.ClampSellQuantityToMerchantGold(
                requestedQuantity,
                availableQuantity,
                availableMerchantGold,
                unitSellPrice);

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void TradeContextFactory_ExposesStaticSellPriceRule()
        {
            string context = ReadSource("SettlementAutomationCore", "TradeContext.cs");
            string factory = ReadSource("SettlementAutomationCore", "TradeContextFactory.cs");

            Assert.Contains("public bool SellPricesAreStatic { get; }", context);
            Assert.Contains("settlement.IsVillage", factory);
        }

        private static AutomationRequest Request(string id, RequestProfile profile, int priority)
        {
            return AutomationRequest.ForInventoryTarget(id, RequestType.ItemCategory, "Food", 1, profile, priority);
        }

        private static AutomationProviderReport Report(string providerName, AutomationTransactionStage stage)
        {
            return new AutomationProviderReport(
                providerName,
                stage,
                new List<AutomationReportItem>
                {
                    new AutomationReportItem("Grain", InventoryItemCategory.Food, 1, 10)
                },
                new List<AutomationReportItem>(),
                new List<AutomationReportItem>());
        }

        private sealed class StyledReportProvider : IAutomationReportProvider, IAutomationReportStyleProvider
        {
            public string ProviderName => "AnyProvider";
            public uint? ReportHeaderColor => 0x11223344u;

            public IReadOnlyList<string> BuildAutomationReportLines(AutomationReportContext context)
            {
                return new List<string>();
            }
        }

        private static InventoryItemView MarketItem(string id)
        {
            return new InventoryItemView(
                InventoryLogic.InventorySide.OtherInventory,
                new EquipmentElement(Item(id), null, null!, false),
                1,
                100,
                InventoryItemCategory.Armor);
        }

        private static ItemObject Item(string id)
        {
            return new ItemObject(id);
        }

        private static ItemModifier Modifier(string id)
        {
            return new ItemModifier
            {
                StringId = id
            };
        }

        private static string ReadSource(params string[] parts)
        {
            string root = FindRepoRoot();
            return File.ReadAllText(Path.Combine(root, Path.Combine(parts)));
        }

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "SettlementAutomationCore")) &&
                    Directory.Exists(Path.Combine(dir.FullName, "TradeOptimizer")))
                {
                    return dir.FullName;
                }

                dir = dir.Parent;
            }

            throw new DirectoryNotFoundException("Could not find Bannerlord-Mods repository root.");
        }
    }
}
