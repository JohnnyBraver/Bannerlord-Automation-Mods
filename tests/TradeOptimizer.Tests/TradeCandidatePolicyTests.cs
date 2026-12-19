using System;
using System.Linq;
using System.Reflection;
using TaleWorlds.Core;
using TradeOptimizer;
using Xunit;

namespace TradeOptimizer.Tests
{
    public class TradeCandidatePolicyTests
    {
        [Theory]
        [InlineData(30, 15, 200, 32)]
        [InlineData(30, 15, 150, 24)]
        [InlineData(30, 15, 100, 16)]
        [InlineData(30, 15, 50, 8)]
        [InlineData(30, 15, 0, 0)]
        [InlineData(30, 30, 100, 0)]
        [InlineData(30, 31, 100, 0)]
        [InlineData(0, 0, 100, 0)]
        public void MarketResistanceUsesRelativeBidDrop(int bid, int end, int percent, int expected)
        {
            Assert.Equal((float)expected, MarketSaturation.Penalty(32, bid, end, percent));
        }

        [Theory]
        [InlineData(38)]
        [InlineData(131)]
        [InlineData(224)]
        [InlineData(309)]
        public void SaneopaGrainStopsAtSameQuantityOnFirstPassAndReentry(int initial)
        {
            // Relative to first arrival. The old frozen preview hit 5d at
            // 131 owned (123 sellable). Buying removes one unit from town.
            const float reference = 8.1081f;
            int owned = initial;
            while (owned < 400)
            {
                int delta = 38 - owned;
                float market = MarketSaturation.DraftCost(owned, 8, reference, 100,
                    extra => delta + extra >= 123 ? 5 : 6);
                float cargo = TradeCandidatePolicy.SaturationCost(10, owned, 10, 27820);
                if (TradeCandidatePolicy.BuyPrice(7, reference, TradingStance.Aggressive,
                    false, .8f, 2, null, cargo + market) != TradeBlockReason.None) break;
                owned++;
            }
            Assert.Equal(309, owned);
        }

        [Fact]
        public void DumpFollowsDraftHoldingsAboveFixedReserve()
        {
            Assert.Equal(348, MarketSaturation.Surplus(356, 8));
            Assert.Equal(0, MarketSaturation.Surplus(7, 8));
            Assert.Equal(1, MarketSaturation.Surplus(9, 8));
        }

        [Fact]
        public void StaticConflictsRespectVanillaProfitAndCustomCargoPressure()
        {
            Assert.True(TradeCandidatePolicy.PreferStaticSale(TradingStance.Balanced, true, false, true, 10, 15));
            Assert.False(TradeCandidatePolicy.PreferStaticSale(TradingStance.Balanced, false, false, true, 10, 21));
            Assert.True(TradeCandidatePolicy.PreferStaticSale(TradingStance.Balanced, false, true, true, 10, 15));
            Assert.False(TradeCandidatePolicy.PreferStaticSale(TradingStance.Selective, true, true, true, 10, 15));
            Assert.False(TradeCandidatePolicy.PreferStaticSale(TradingStance.Aggressive, false, true, true, 10, 9));
        }

        private static TradePlanner.SwapCandidate Offer(string id, int quote, float expected, int count = 1, int available = 1)
        {
            var item = new ItemObject(id);
            SetPrivateField(item, "<Weight>k__BackingField", 10f);
            var stack = new TradeMarketStack(null!, default, default, item, id, 20, expected, expected);
            return new TradePlanner.SwapCandidate(stack, (expected - quote) / 10, quote, expected, expected,
                0, available, count, null);
        }

        [Fact]
        public void SellerTraceSeparatesTrialAndActualStopsAndReportsUntrackedGrain()
        {
            var state = new TradeSimulationState(100, 100, 21078, 21083);
            var lines = new System.Collections.Generic.List<string>();
            var log = new TradePlanner.SwapSellerLog(state, lines.Add);
            var grain = new TradeMarketStack(null!, default, default, new ItemObject("grain"), "grain",
                224, 9, 9, purchased: 0);
            log.Skip(grain, "WouldRebuy", 70, 146);
            state.Cargo["grain"] = new CargoPosition(224, 0);
            for (int i = 0; i < 146; i++) state.Sell("grain", 8);
            log.Skip(grain, "WouldRebuy", 70, details: "nextBuy=10d");
            log.Skip(grain, "WouldRebuy", 70);
            Assert.Equal(2, lines.Count);
            Assert.Contains("trialSales=146", lines[0]);
            Assert.Contains("owned=78, openingLedger=0", lines[1]);
            Assert.Contains("soldInDraft=146, trialSales=0, available=70", lines[1]);
            Assert.Contains("nextBuy=10d", lines[1]);
        }

        [Fact]
        public void SellerTraceDistinguishesSharedBudgetFromMerchantFunds()
        {
            var reasons = new System.Collections.Generic.List<string>();
            var basket = TradePlanner.BuildSwapBasket(new() { Offer("grain", 7, 10), Offer("clay", 12, 16),
                Offer("silk", 18, 23) }, 10, 30, 0, 20, 12, 10, 50, (_, _) => null,
                (_, reason, _) => reasons.Add(reason));
            Assert.Single(basket!.Sales);
            Assert.Equal(new[] { "OpportunityCost", "BasketMerchantGold" }, reasons);
        }

        [Fact]
        public void LinenSwapPrefersSeveralCheapUnitsAndStopsAtCombinedCostLimit()
        {
            // Synthetic sales against the actual Pen Cannoc linen gain.
            var grain = Offer("grain", 7, 10, available: 3);
            var clay = Offer("clay", 11, 15);
            var silk = Offer("silk", 30, 43);
            var basket = TradePlanner.BuildSwapBasket(new() { silk, grain, clay }, 10, 700,
                0, 100, 34.413f, 10, 50, (sale, released) =>
                    Offer("grain", sale.SellPrice - 1, 10, sale.Count + 1, sale.Available - 1));
            Assert.NotNull(basket);
            Assert.Equal(4, basket!.Sales.Count);
            Assert.Equal(40f, basket.Weight);
            Assert.Equal(29, basket.Revenue);
            Assert.Equal(16f, basket.Cost);
            Assert.DoesNotContain(silk, basket.Sales);
        }

        [Fact]
        public void SwapNeedsEnoughWeightAndFundsAndCannotSpendTheGainTwice()
        {
            TradePlanner.SwapBasket? Try(int merchant, int shortfall, int percent) =>
                TradePlanner.BuildSwapBasket(new() { Offer("grain", 7, 10), Offer("clay", 12, 15) },
                    20, 20, shortfall, merchant, 12, 20, percent, (_, _) => null);
            Assert.NotNull(Try(19, 19, 50));
            Assert.Null(Try(18, 19, 50));
            Assert.Null(Try(19, 20, 50));
            Assert.Null(Try(19, 19, 49));
            Assert.Null(Try(19, 19, 0));
        }

        // Columns run from very cheap (+2) to very expensive (-2).
        // H = hold, C = sell under cargo pressure, S = sell.
        [Theory]
        [InlineData(TradingStance.Selective, 2, "HHCSS")]
        [InlineData(TradingStance.Balanced, 2, "HCSSS")]
        [InlineData(TradingStance.Aggressive, 2, "CSSSS")]
        [InlineData(TradingStance.Selective, 1, "HHHCS")]
        [InlineData(TradingStance.Balanced, 1, "HHCSS")]
        [InlineData(TradingStance.Aggressive, 1, "HCSSS")]
        public void TownSaleMatrix(TradingStance stance, int profit, string expected)
        {
            for (int market = 2; market >= -2; market--)
            {
                char rule = expected[2 - market];
                Assert.Equal(rule == 'S', VanillaSignals.AuthorizeSale(stance, profit, market, false));
                Assert.Equal(rule != 'H', VanillaSignals.AuthorizeSale(stance, profit, market, true));
                Assert.False(VanillaSignals.AuthorizeSale(stance, 0, market, true));
                Assert.False(VanillaSignals.AuthorizeSale(stance, -1, market, true));
            }
        }

        [Fact]
        public void SelectiveRetainsTheSecondStanceSlot()
        {
            var settings = new Settings();
            settings.TradingStanceDropdown.SelectedIndex = 1;
            Assert.Equal(TradingStance.Selective, settings.Stance);
            Assert.Equal("Selective", settings.TradingStanceDropdown.SelectedValue.ToString());
        }

        [Fact]
        public void MarketRedIsIndependentOfOwnedRed()
        {
            int market = VanillaSignals.MarketBand(0, 0, 30);
            Assert.Equal(-2, market);
            Assert.False(VanillaSignals.AcceptBuy(market, TradingStance.Aggressive, false));
            Assert.True(VanillaSignals.AuthorizeSale(TradingStance.Selective,
                VanillaSignals.ProfitBand(100, 110), market, false));
            Assert.False(VanillaSignals.AuthorizeSale(TradingStance.Aggressive,
                VanillaSignals.ProfitBand(120, 110), market, true));
            Assert.Equal(2, VanillaSignals.MarketBand(1, 20, 0));
            Assert.Equal(0, VanillaSignals.MarketBand(0, 0, 0));
            Assert.Equal(-1, VanillaSignals.MarketBand(-1, 0, 0));
        }

        [Fact]
        public void AmitatysRoundingAndVisibleReferences()
        {
            Assert.Equal(1, VanillaSignals.ProfitBand(8.63f, 11));
            Assert.Equal(2, VanillaSignals.ProfitBand(21.69f, 28));
            Assert.Equal(100f, VanillaSignals.VisibleReference(75, 85, 0, 25, 0));
            Assert.Equal(100f, VanillaSignals.VisibleReference(130, 145, -1, 0, 30));
            Assert.Equal(100f, VanillaSignals.VisibleReference(89, 95, 1, 0, 0));
            Assert.Equal(75f, VanillaSignals.VisibleReference(75, 85, 0, 0, 0));
        }

        [Fact]
        public void HiddenDeviationCannotCreateAReversePurchase()
        {
            int? discount = TradeCandidatePolicy.DisplayedPercent(81, 919, 10, false);
            int band = VanillaSignals.MarketBand(0, discount, 0);
            Assert.Equal(TradeBlockReason.PriceThreshold, TradeCandidatePolicy.BuyPrice(85, 100,
                TradingStance.Aggressive, false, 1, band, null));
            Assert.Equal(TradeBlockReason.None, TradeCandidatePolicy.BuyPrice(85, 100,
                TradingStance.Aggressive, false, 1, 1, null));
        }

        [Fact]
        public void AmitatysClayRebuyBoundaryIncludesSaturationAfterSale()
        {
            TradeBlockReason Rebuy(int owned, int quote) =>
                TradeCandidatePolicy.BuyPrice(quote, 16.8918f, TradingStance.Aggressive,
                    false, .8f, 2, null, TradeCandidatePolicy.SaturationCost(10, owned, 10, 28404));
            Assert.Equal(TradeBlockReason.InventorySaturation, Rebuy(541, 15));
            Assert.Equal(TradeBlockReason.None, Rebuy(540, 14));
        }

        [Fact]
        public void AmitatysRebuyWouldReopenTrackedSales()
        {
            var settings = new Settings();
            settings.TradingStanceDropdown.SelectedIndex = 2;
            // Of 507 clay, only 445 have purchase history.
            float clay = TradePlanner.ProjectedCost(445, 10.1758f, 33, 445, 14);
            Assert.Equal(10.412f, clay, 3);
            Assert.True(TradeCandidatePolicy.SellPrice(settings, true, 12, clay, null));
            Assert.True(TradeCandidatePolicy.SellPrice(settings, true, 95,
                TradePlanner.ProjectedCost(100, 78.78f, 8, 800, 107), null));
            Assert.False(TradeCandidatePolicy.SellPrice(settings, true, 95,
                TradePlanner.ProjectedCost(0, 0, 0, 0, 107), null));
        }

        [Fact]
        public void SwapPremiumAndAlternativeSaleTargets()
        {
            Assert.Equal(10, new Settings().ExpectedFutureSalePremiumPercent);
            Assert.Equal(100f, TradeCandidatePolicy.ExpectedSale(100, 0));
            Assert.Equal(110f, TradeCandidatePolicy.ExpectedSale(100, 10));
            Assert.Equal(257.411f, TradeCandidatePolicy.ExpectedSale(234.01f, 10), 3);
            Assert.Equal(191, VanillaSignals.MinimumSale(TradingStance.Aggressive, 180.84f));
            Assert.Equal(126, VanillaSignals.MinimumSale(TradingStance.Balanced, 100));
        }

        [Fact]
        public void VanillaIsDefaultAndCustomValuesSurviveStanceChanges()
        {
            var settings = new Settings();
            Assert.True(settings.VanillaIndicators);
            settings.SellPriceThresholdFactor = 1.15f;
            settings.TradingStanceDropdown.SelectedIndex = 2;
            settings.PricingPolicyDropdown.SelectedIndex = 1;
            Assert.False(settings.VanillaIndicators);
            Assert.Equal(1.15f, settings.SellPriceThresholdFactor, 3);
        }

        [Fact]
        public void VanillaSalesUseRoundedCostAndStrictColorBoundaries()
        {
            Assert.False(VanillaSignals.AcceptSale(TradingStance.Balanced, 100, 125));
            Assert.True(VanillaSignals.AcceptSale(TradingStance.Balanced, 100, 126));
            Assert.True(VanillaSignals.AcceptSale(TradingStance.Selective, 10.18f, 13));
            Assert.True(VanillaSignals.AcceptSale(TradingStance.Balanced, 7.01f, 9));
            Assert.False(VanillaSignals.AcceptSale(TradingStance.Balanced, 7.01f, 8));
            Assert.True(VanillaSignals.AcceptSale(TradingStance.Aggressive, 7.01f, 8));
            Assert.False(VanillaSignals.AcceptSale(TradingStance.Aggressive, 95, 100));
            Assert.False(VanillaSignals.AcceptSale(TradingStance.Aggressive, 0, 100));
        }

        [Theory]
        [InlineData(TradingStance.Balanced, false, true)]
        [InlineData(TradingStance.Balanced, true, false)]
        [InlineData(TradingStance.Aggressive, true, true)]
        [InlineData(TradingStance.Selective, false, false)]
        public void VanillaBuysRequireGreenOrStrongGreen(TradingStance stance, bool nearLimit, bool green)
        {
            Assert.False(VanillaSignals.AcceptBuy(0, stance, nearLimit));
            Assert.Equal(green, VanillaSignals.AcceptBuy(1, stance, nearLimit));
            Assert.True(VanillaSignals.AcceptBuy(2, stance, nearLimit));
        }

        [Fact]
        public void TownSale_RechecksVisiblePremiumAfterEachTransfer()
        {
            var first = TradeCandidatePolicy.DisplayedPercent(131, 70, 2, selling: true);
            var next = TradeCandidatePolicy.DisplayedPercent(130, 70, 2, selling: true);
            Assert.Equal(30, first);
            Assert.Equal(0, next);
            Assert.True(TradeCandidatePolicy.PassesSellPriceThreshold(110, 100, 1.30f, first));
            Assert.False(TradeCandidatePolicy.PassesSellPriceThreshold(140, 100, 1.35f, first));
            Assert.False(TradeCandidatePolicy.PassesSellPriceThreshold(140, 100, 1.30f, next));
            Assert.True(TradeCandidatePolicy.PassesSellPriceThreshold(126, 100, 1.25f, next));
        }

        [Fact]
        public void PurchasedSale_UsesActualOfferUntilTrackedUnitsRunOut()
        {
            var stack = new TradeMarketStack(null!, default, default, null!, "grain", 50, 150, 100, 10, 100, 10);
            Assert.True(stack.UsesCostAt(9));
            Assert.False(stack.UsesCostAt(10));
            Assert.True(TradeCandidatePolicy.PassesSellPriceThreshold(130, 100, 1.30000007f));
            Assert.False(TradeCandidatePolicy.PassesSellPriceThreshold(130, 100.1f, 1.30f));
        }

        [Fact]
        public void CanTradeByMode_RejectsNonCommodities()
        {
            var item = new ItemObject("sword");

            Assert.False(TradeCandidatePolicy.IsCommodityCandidate(item));
            Assert.False(TradeCandidatePolicy.CanTradeByMode(
                item,
                TradingMode.BuyAndSell,
                TradingMode.BuyAndSell,
                TradingMode.BuyAndSell,
                TradingMode.BuyAndSell,
                isBuy: true));
        }

        [Theory]
        [InlineData(TradingMode.None, true, false)]
        [InlineData(TradingMode.None, false, false)]
        [InlineData(TradingMode.BuyOnly, true, true)]
        [InlineData(TradingMode.BuyOnly, false, false)]
        [InlineData(TradingMode.SellOnly, true, false)]
        [InlineData(TradingMode.SellOnly, false, true)]
        [InlineData(TradingMode.BuyAndSell, true, true)]
        [InlineData(TradingMode.BuyAndSell, false, true)]
        public void CanTradeByMode_RespectsPerCategoryTradingMode(TradingMode foodMode, bool isBuy, bool expected)
        {
            bool allowed = TradeCandidatePolicy.CanTradeByMode(
                isFood: true,
                isLivestock: false,
                isMount: false,
                isCraftingMaterial: false,
                foodMode,
                TradingMode.BuyAndSell,
                TradingMode.BuyAndSell,
                TradingMode.BuyAndSell,
                isBuy);

            Assert.Equal(expected, allowed);
        }

        [Theory]
        [InlineData(TradingMode.None, true, false)]
        [InlineData(TradingMode.None, false, false)]
        [InlineData(TradingMode.BuyOnly, true, true)]
        [InlineData(TradingMode.BuyOnly, false, false)]
        [InlineData(TradingMode.SellOnly, true, false)]
        [InlineData(TradingMode.SellOnly, false, true)]
        [InlineData(TradingMode.BuyAndSell, true, true)]
        [InlineData(TradingMode.BuyAndSell, false, true)]
        public void CanTradeByMode_RespectsCraftingMaterialTradingMode(TradingMode craftingMaterialMode, bool isBuy, bool expected)
        {
            bool allowed = TradeCandidatePolicy.CanTradeByMode(
                isFood: false,
                isLivestock: false,
                isMount: false,
                isCraftingMaterial: true,
                TradingMode.BuyAndSell,
                TradingMode.BuyAndSell,
                TradingMode.BuyAndSell,
                craftingMaterialMode,
                isBuy);

            Assert.Equal(expected, allowed);
        }

        [Fact]
        public void CanTradeByMode_CraftingMaterialPolicyOverridesFoodPolicy()
        {
            bool allowed = TradeCandidatePolicy.CanTradeByMode(
                isFood: true,
                isLivestock: false,
                isMount: false,
                isCraftingMaterial: true,
                TradingMode.BuyAndSell,
                TradingMode.BuyAndSell,
                TradingMode.BuyAndSell,
                TradingMode.None,
                isBuy: true);

            Assert.False(allowed);
        }

        [Theory]
        [InlineData(80, 100, 0.80f, true)]
        [InlineData(81, 100, 0.80f, false)]
        [InlineData(80, 0, 0.80f, false)]
        public void PassesBuyPriceThreshold_UsesAveragePriceAndThreshold(int price, float average, float threshold, bool expected)
        {
            Assert.Equal(expected, TradeCandidatePolicy.PassesBuyPriceThreshold(price, average, threshold));
        }

        [Fact]
        public void GetTradeIdentityKey_IncludesModifierIdentity()
        {
            var item = new ItemObject("flax");
            var fine = new ItemModifier { StringId = "fine" };
            var cracked = new ItemModifier { StringId = "cracked" };

            string fineKey = TradingEngine.GetTradeIdentityKey(new EquipmentElement(item, fine, null!, false));
            string crackedKey = TradingEngine.GetTradeIdentityKey(new EquipmentElement(item, cracked, null!, false));

            Assert.NotEqual(fineKey, crackedKey);
            Assert.Equal("flax::fine", fineKey);
        }

        [Fact]
        public void IsCommodityCandidate_AcceptsTradeGoodsAnimalsAndMounts()
        {
            var good = new ItemObject("wool");
            var animal = new ItemObject("hog");
            var mount = new ItemObject("horse");
            var weapon = new ItemObject("sword");

            SetPrivateField(good, "Type", ItemObject.ItemTypeEnum.Goods);

            var animalCategory = (ItemCategory)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(ItemCategory));
            SetPrivateField(animalCategory, "<IsAnimal>k__BackingField", true);
            SetPrivateField(animal, "<ItemCategory>k__BackingField", animalCategory);

            var animalHorseComponent = (HorseComponent)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(HorseComponent));
            SetPrivateField(animal, "<ItemComponent>k__BackingField", animalHorseComponent);

            var horseComponent = (HorseComponent)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(HorseComponent));
            var monster = (Monster)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(Monster));
            SetPrivateField(horseComponent, "<Monster>k__BackingField", monster);
            SetPrivateField(horseComponent, "<IsRideable>k__BackingField", true);
            SetPrivateField(mount, "<ItemComponent>k__BackingField", horseComponent);

            SetPrivateField(weapon, "Type", ItemObject.ItemTypeEnum.OneHandedWeapon);

            Assert.True(good.IsTradeGood, "good should be trade good");
            Assert.True(animal.IsAnimal, "animal should be animal");
            Assert.True(mount.IsMountable, "mount should be mountable");

            Assert.True(TradeCandidatePolicy.IsCommodityCandidate(good));
            Assert.True(TradeCandidatePolicy.IsCommodityCandidate(animal));
            Assert.True(TradeCandidatePolicy.IsCommodityCandidate(mount));
            Assert.False(TradeCandidatePolicy.IsCommodityCandidate(weapon));
        }

        [Fact]
        public void IsCommodityCandidate_RejectsNotMerchandiseItems()
        {
            var good = new ItemObject("wool");
            SetPrivateField(good, "Type", ItemObject.ItemTypeEnum.Goods);
            SetPrivateField(good, "_notMerchandise", true);
            SetPrivateField(good, "<NotMerchandise>k__BackingField", true);

            Assert.False(TradeCandidatePolicy.IsCommodityCandidate(good));
        }

        private static void SetPrivateField(object obj, string fieldName, object value)
        {
            var field = obj.GetType().GetField(fieldName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (field != null)
            {
                field.SetValue(obj, value);
                return;
            }
            var baseType = obj.GetType().BaseType;
            while (baseType != null)
            {
                field = baseType.GetField(fieldName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                if (field != null)
                {
                    field.SetValue(obj, value);
                    return;
                }
                baseType = baseType.BaseType;
            }
        }
    }
}
