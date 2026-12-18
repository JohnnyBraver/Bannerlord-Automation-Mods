using Xunit;

namespace TradeOptimizer.Tests
{
    public class TradeBuyCandidateEvaluatorTests
    {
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
        public void Evaluate_BuyCapPolicyNoneDisablesCountAndValueCaps()
        {
            var input = ViableInput();
            input.BuyCapPolicy = BuyCapPolicy.None;
            input.InitialMerchantCount = 2_000;
            input.BoughtSoFar = 999;
            input.CurrentlyOwned = 999;
            input.VisitSpentSoFar = 999_000;
            input.MaxStackSizeToBuy = 1;
            input.MaxStackValueToBuy = 1;

            var decision = TradeBuyCandidateEvaluator.Evaluate(input);

            Assert.True(decision.Accepted);
        }

        [Theory]
        [InlineData(BuyCapPolicy.Count, "StackCountCap")]
        [InlineData(BuyCapPolicy.Value, "StackValueCap")]
        [InlineData(BuyCapPolicy.Both, "StackCountCap")]
        public void Evaluate_BuyCapsOnlyBlockPurchases(BuyCapPolicy policy, string expected)
        {
            var input = ViableInput();
            input.BuyCapPolicy = policy;
            input.BoughtSoFar = 10;
            input.CurrentlyOwned = 10;
            input.VisitSpentSoFar = 500;
            input.MaxStackSizeToBuy = 10;
            input.MaxStackValueToBuy = 510;

            var decision = TradeBuyCandidateEvaluator.Evaluate(input);

            Assert.False(decision.Accepted);
            Assert.Equal(expected, decision.Reason.ToString());
            Assert.False(decision.RequiresSwap);
        }

        [Fact]
        public void Evaluate_ValueCapUsesProjectedNextPurchase()
        {
            var input = ViableInput();
            input.BuyCapPolicy = BuyCapPolicy.Value;
            input.BuyValueCapMode = BuyCapMode.PerVisit;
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
        [InlineData(TradingStance.MaxProfit, 3, 0, 11, false)]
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

        [Fact]
        public void AggressiveCanAddToARebuyUntilTheVisitCap()
        {
            var input = ViableInput();
            input.Stance = TradingStance.Aggressive;
            input.PriorRebuyCount = 2;
            input.BuyCapPolicy = BuyCapPolicy.Count;
            input.BuyCountCapMode = BuyCapMode.PerVisit;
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
            input.BuyCapPolicy = BuyCapPolicy.Count;
            input.MaxStackSizeToBuy = 0;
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
                Stance = TradingStance.MaxProfit,
                CargoFullness = 0.25f,
                CargoLimitThreshold = 0.90f,
                GoodBuyLimit = 70f,
                BuyCapPolicy = BuyCapPolicy.None,
                BuyCountCapMode = BuyCapMode.PerVisit,
                BuyValueCapMode = BuyCapMode.PerVisit,
                CurrentlyOwned = 0,
                VisitSpentSoFar = 0,
                CurrentBalance = 1000,
                CurrentPrice = 40,
                AveragePrice = 100f,
                BuyPriceThresholdFactor = 0.80f,
                MaxStackSizeToBuy = 100,
                MaxStackValueToBuy = 2000,
                SoldInSameStop = false
            };
        }
    }
}
