using Xunit;

namespace TradeOptimizer.Tests
{
    public class TradeBuyCandidateEvaluatorTests
    {
        [Theory]
        [InlineData(1032, 8, 8.54f, false)]
        [InlineData(881, 7, 8.54f, false)]
        [InlineData(561, 16, 17.63f, false)]
        [InlineData(561, 10, 17.63f, true)]
        [InlineData(100, 80, 90f, true)]
        public void SaturationUsesMarginAfterGreenSignal(int owned, int price, float reference, bool accepted)
        {
            var input = ViableInput();
            input.BuyBand = 2;
            input.CurrentlyOwned = owned;
            input.CurrentPrice = price;
            input.AveragePrice = reference;
            input.SaturationCost = TradeCandidatePolicy.SaturationCost(10, owned, 10, 31560);
            var result = TradeBuyCandidateEvaluator.Evaluate(input);
            Assert.Equal(accepted, result.Accepted);
            if (!accepted) Assert.Equal(TradeBlockReason.InventorySaturation, result.Reason);
            input.SaturationCost = TradeCandidatePolicy.SaturationCost(0, owned, 10, 31560);
            Assert.True(TradeBuyCandidateEvaluator.Evaluate(input).Accepted);
        }

        [Fact]
        public void NextUnitMustExceedResistance()
        {
            Assert.Equal(10, new Settings().InventorySaturationResistance);
            Assert.Equal(0f, TradeCandidatePolicy.SaturationCost(10, 100, 0, 1000));
            Assert.Equal(0f, TradeCandidatePolicy.SaturationCost(10, 100, 10, 0));
            Assert.Equal(1f, TradeCandidatePolicy.SaturationCost(10, 40, 5, 1000));
            var input = ViableInput();
            input.BuyBand = 2;
            input.CurrentPrice = 8;
            input.AveragePrice = 9;
            input.SaturationCost = TradeCandidatePolicy.SaturationCost(10, 299, 10, 30000);
            Assert.True(TradeBuyCandidateEvaluator.Evaluate(input).Accepted);
            input.SaturationCost = TradeCandidatePolicy.SaturationCost(10, 300, 10, 30000);
            Assert.Equal(TradeBlockReason.InventorySaturation, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
        }

        [Fact]
        public void IndicatorPolicyIgnoresCustomSlidersButRetainsProfitGuard()
        {
            var input = ViableInput();
            input.Stance = TradingStance.Balanced;
            input.CargoFullness = 0.8f;
            input.CargoLimitThreshold = 0.75f;
            input.CurrentPrice = 53;
            input.AveragePrice = 100;
            input.BuyPriceThresholdFactor = 1.25f;
            input.GoodBuyLimit = 99;
            input.BuyBand = 0;
            Assert.False(TradeBuyCandidateEvaluator.Evaluate(input).Accepted);
            input.BuyBand = 1;
            Assert.False(TradeBuyCandidateEvaluator.Evaluate(input).Accepted);
            input.GoodBuyLimit = 10;
            input.BuyPriceThresholdFactor = 0.5f;
            input.BuyBand = 2;
            Assert.True(TradeBuyCandidateEvaluator.Evaluate(input).Accepted);
            input.AveragePrice = 53;
            Assert.Equal(TradeBlockReason.NoProfitExpected, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
        }

        [Theory]
        [InlineData(89, 100.72f, 23)] // Felt
        [InlineData(87, 100.29f, 24)] // Wine
        [InlineData(26, 29.07f, 24)]  // Grapes
        public void MarunathVisibleDiscountQualifiesDespiteSpread(int quote, float reference, int discount)
        {
            var input = ViableInput();
            input.Stance = TradingStance.Aggressive;
            input.CurrentPrice = quote;
            input.AveragePrice = reference;
            Assert.Equal(TradeBlockReason.PriceThreshold, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
            input.DisplayedDiscount = discount;
            Assert.True(TradeBuyCandidateEvaluator.Evaluate(input).Accepted);
            input.BuyPriceThresholdFactor = 0.75f;
            Assert.Equal(TradeBlockReason.PriceThreshold, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
        }

        [Fact]
        public void GreenDoesNotOverrideProfitCargoOrPolicy()
        {
            var input = ViableInput();
            input.DisplayedDiscount = 25;
            input.CurrentPrice = 53;
            input.CategoryAllowed = false;
            Assert.Equal(TradeBlockReason.CategoryPolicy, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
            input.CategoryAllowed = true;
            input.FreeCargo = 0;
            Assert.Equal(TradeBlockReason.Overburdened, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
            input.FreeCargo = 100;
            input.AveragePrice = 53;
            Assert.Equal(TradeBlockReason.NoProfitExpected, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
            input.AveragePrice = 60;
            input.Stance = TradingStance.Balanced;
            input.CargoFullness = 0.95f;
            input.GoodBuyLimit = 30;
            Assert.Equal(TradeBlockReason.CargoNearLimit, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
        }

        [Fact]
        public void PriceRisingToNeutralEndsTooltipBuyingEvenWhenTheOldReferenceWouldPass()
        {
            var input = ViableInput();
            // 79 / 99 is green, rounded to 20%. 80 / 99.5 is neutral.
            input.CurrentPrice = 85;
            input.AveragePrice = 110;
            input.DisplayedDiscount = TradeCandidatePolicy.DisplayedPercent(79, 119, 2, selling: false);
            Assert.Equal(20, input.DisplayedDiscount);
            Assert.True(TradeBuyCandidateEvaluator.Evaluate(input).Accepted);
            input.DisplayedDiscount = TradeCandidatePolicy.DisplayedPercent(80, 119, 2, selling: false);
            Assert.Equal(0, input.DisplayedDiscount);
            Assert.Equal(TradeBlockReason.PriceThreshold, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
            Assert.Equal(0, TradeCandidatePolicy.DisplayedPercent(80, 120, 2, selling: false));
            input.BuyPriceThresholdFactor = 0.85f;
            Assert.True(TradeBuyCandidateEvaluator.Evaluate(input).Accepted);
        }

        [Theory]
        [InlineData("category", "CategoryPolicy")]
        [InlineData("stock", "MerchantStockDepleted")]
        [InlineData("herding", "HerdingLimitExceeded")]
        [InlineData("cargo", "Overburdened")]
        [InlineData("budget", "BudgetProtection")]
        [InlineData("same-stop", "SameStopExclusion")]
        [InlineData("average", "AveragePriceUndetermined")]
        [InlineData("price", "PriceThreshold")]
        [InlineData("profit", "NoProfitExpected")]
        public void Evaluate_ReturnsTypedBlockReasonForEachGate(string scenario, string expected)
        {
            var input = ViableInput();
            switch (scenario)
            {
                case "category":
                    input.CategoryAllowed = false;
                    break;
                case "stock":
                    input.BoughtSoFar = input.InitialMerchantCount;
                    break;
                case "herding":
                    input.IsAnimalOrMount = true;
                    input.AnimalsBoughtSoFar = input.RemainingAnimalSlots;
                    break;
                case "cargo":
                    input.FreeCargo = 0.1f;
                    input.ItemWeight = 2f;
                    break;
                case "budget":
                    input.CurrentBalance = input.CurrentPrice - 1;
                    break;
                case "same-stop":
                    input.SoldInSameStop = true;
                    break;
                case "average":
                    input.AveragePrice = 0f;
                    break;
                case "price":
                    input.CurrentPrice = 90;
                    break;
                case "profit":
                    input.CurrentPrice = 100;
                    input.BuyPriceThresholdFactor = 1.10f;
                    break;
            }

            var decision = TradeBuyCandidateEvaluator.Evaluate(input);

            Assert.False(decision.Accepted);
            Assert.Equal(expected, decision.Reason.ToString());
        }

        [Fact]
        public void InventoryLimitsUseExistingStockAndIgnoreVisitSpend()
        {
            var input = ViableInput();
            input.PurchaseLimitScope = BuyCapMode.Inventory;
            input.MaxStackValueToBuy = 500;
            input.VisitSpentSoFar = 900;
            input.CurrentlyOwned = 9;
            input.CurrentPrice = 50;
            Assert.True(TradeBuyCandidateEvaluator.Evaluate(input).Accepted);
            input.CurrentlyOwned++;
            Assert.Equal(TradeBlockReason.StackValueCap, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
            input.MaxStackValueToBuy = 0;
            input.MaxStackSizeToBuy = 10;
            Assert.Equal(TradeBlockReason.StackCountCap, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
        }

        [Fact]
        public void ZeroLimitsDisableCountAndValueCaps()
        {
            var input = ViableInput();
            input.InitialMerchantCount = 2_000;
            input.BoughtSoFar = 999;
            input.CurrentlyOwned = 999;
            input.VisitSpentSoFar = 999_000;
            input.MaxStackSizeToBuy = 0;
            input.MaxStackValueToBuy = 0;

            var decision = TradeBuyCandidateEvaluator.Evaluate(input);

            Assert.True(decision.Accepted);
        }

        [Theory]
        [InlineData(10, 0, "StackCountCap")]
        [InlineData(0, 510, "StackValueCap")]
        [InlineData(10, 510, "StackCountCap")]
        public void Evaluate_BuyCapsOnlyBlockPurchases(int units, int value, string expected)
        {
            var input = ViableInput();
            input.BoughtSoFar = 10;
            input.CurrentlyOwned = 10;
            input.VisitSpentSoFar = 500;
            input.MaxStackSizeToBuy = units;
            input.MaxStackValueToBuy = value;

            var decision = TradeBuyCandidateEvaluator.Evaluate(input);

            Assert.False(decision.Accepted);
            Assert.Equal(expected, decision.Reason.ToString());
            Assert.False(decision.RequiresSwap);
        }

        [Fact]
        public void Evaluate_ValueCapUsesProjectedNextPurchase()
        {
            var input = ViableInput();
            input.PurchaseLimitScope = BuyCapMode.PerVisit;
            input.VisitSpentSoFar = 480;
            input.CurrentPrice = 40;
            input.MaxStackValueToBuy = 500;

            var decision = TradeBuyCandidateEvaluator.Evaluate(input);

            Assert.False(decision.Accepted);
            Assert.Equal(TradeBlockReason.StackValueCap, decision.Reason);
            Assert.Contains("visit=520", decision.Details);
        }

        [Theory]
        [InlineData(TradingStance.Aggressive, 3, 2, 11, true)]
        [InlineData(TradingStance.Aggressive, 3, 3, 11, false)]
        [InlineData(TradingStance.Aggressive, null, 0, 11, false)]
        [InlineData(TradingStance.Aggressive, 3, 0, 10, false)]
        [InlineData(TradingStance.Balanced, 3, 0, 11, false)]
        [InlineData(TradingStance.Selective, 3, 0, 11, false)]
        public void SalePriorityRequiresRemainingProfitablePurchases(TradingStance stance, int? bought, int sold, int quote, bool expected)
        {
            Assert.Equal(expected, TradeCandidatePolicy.PrioritizeProfitableSale(stance, bought, sold, 10, quote));
        }

        [Fact]
        public void AggressiveKeepsNormalBuyLimitAndProtectionsNearCapacity()
        {
            var input = ViableInput();
            input.CargoFullness = 0.95f;
            input.CurrentPrice = 75;
            input.Stance = TradingStance.Balanced;
            Assert.Equal(TradeBlockReason.CargoNearLimit, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
            input.Stance = TradingStance.Aggressive;
            Assert.True(TradeBuyCandidateEvaluator.Evaluate(input).Accepted);
            input.CurrentPrice = 81;
            Assert.Equal(TradeBlockReason.PriceThreshold, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
            input.CurrentPrice = 75;
            input.CurrentBalance = 74;
            Assert.Equal(TradeBlockReason.BudgetProtection, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
            input.CurrentBalance = 75;
            input.SoldInSameStop = true;
            Assert.Equal(TradeBlockReason.SameStopExclusion, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
        }

        [Theory]
        [InlineData(TradingStance.Balanced)]
        [InlineData(TradingStance.Aggressive)]
        public void Evaluate_MarginSwapRequiresExplicitBetterSwapCandidate(TradingStance stance)
        {
            var input = ViableInput();
            input.Stance = stance;
            input.SwapFreedCargo = 2f;
            input.MarginSwappingEnabled = true;
            input.FreeCargo = 0.1f;
            input.ItemWeight = 2f;
            input.ProfitDensity = 20f;
            input.SwapCandidateAvailable = true;
            input.SwapProfitDensity = 5f;

            var decision = TradeBuyCandidateEvaluator.Evaluate(input);

            Assert.True(decision.Accepted);
            Assert.True(decision.RequiresSwap);
        }

        [Theory]
        [InlineData(9, false)]
        [InlineData(10, true)]
        [InlineData(30, true)]
        public void PenCannocSwapMayMaintainOrReduceOverload(float released, bool accepted)
        {
            var input = ViableInput();
            input.Stance = TradingStance.Aggressive;
            input.MarginSwappingEnabled = input.SwapCandidateAvailable = true;
            input.FreeCargo = -688.2f;
            input.ItemWeight = 10;
            input.SwapFreedCargo = released;
            input.ProfitDensity = 3.44f;
            input.SwapProfitDensity = 0.2f;
            var decision = TradeBuyCandidateEvaluator.Evaluate(input);
            Assert.Equal(accepted, decision.Accepted);
            Assert.Equal(accepted, decision.RequiresSwap);
        }

        [Fact]
        public void AggressiveCanAddToARebuyUntilTheVisitCap()
        {
            var input = ViableInput();
            input.Stance = TradingStance.Aggressive;
            input.PriorRebuyCount = 2;
            input.PurchaseLimitScope = BuyCapMode.PerVisit;
            input.MaxStackSizeToBuy = 3;
            Assert.True(TradeBuyCandidateEvaluator.Evaluate(input).Accepted);
            input.BoughtSoFar = 1;
            Assert.Equal(TradeBlockReason.StackCountCap, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
        }

        [Fact]
        public void ExchangePurchasesCanExceedPriceThresholdButKeepHardLimits()
        {
            var input = ViableInput();
            input.FundingSale = true;
            input.CurrentPrice = 105;
            Assert.True(TradeBuyCandidateEvaluator.Evaluate(input).Accepted);
            input.FreeCargo = 0;
            Assert.Equal(TradeBlockReason.Overburdened, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
            input.FreeCargo = 100;
            input.CurrentBalance = 100;
            Assert.Equal(TradeBlockReason.BudgetProtection, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
            input.CurrentBalance = 105;
            input.MaxStackSizeToBuy = 1;
            input.BoughtSoFar = 1;
            Assert.Equal(TradeBlockReason.StackCountCap, TradeBuyCandidateEvaluator.Evaluate(input).Reason);
        }

        private static TradeBuyCandidateInput ViableInput()
        {
            return new TradeBuyCandidateInput
            {
                CategoryAllowed = true,
                InitialMerchantCount = 20,
                BoughtSoFar = 0,
                IsAnimalOrMount = false,
                AnimalsBoughtSoFar = 0,
                RemainingAnimalSlots = 50,
                EnforceCargoLimit = true,
                FreeCargo = 100f,
                ItemWeight = 1f,
                MarginSwappingEnabled = false,
                SwapCandidateAvailable = false,
                SwapProfitDensity = 0f,
                ProfitDensity = 60f,
                Stance = TradingStance.Selective,
                CargoFullness = 0.25f,
                CargoLimitThreshold = 0.90f,
                GoodBuyLimit = 70f,
                PurchaseLimitScope = BuyCapMode.PerVisit,
                CurrentlyOwned = 0,
                VisitSpentSoFar = 0,
                CurrentBalance = 1000,
                CurrentPrice = 40,
                AveragePrice = 100f,
                BuyPriceThresholdFactor = 0.80f,
                MaxStackSizeToBuy = 0,
                MaxStackValueToBuy = 0,
                SoldInSameStop = false
            };
        }
    }
}
