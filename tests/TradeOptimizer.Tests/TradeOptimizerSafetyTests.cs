using System;
using System.IO;
using Xunit;

namespace TradeOptimizer.Tests
{
    public class TradeOptimizerSafetyTests
    {
        [Fact]
        public void TradingImplementationIsInternalToThePlugin()
        {
            foreach (var type in new[] { typeof(TradeOptimizerProvider), typeof(TradingEngine),
                typeof(PricingService), typeof(TradingPatches), typeof(TradeTransactionReport),
                typeof(TradedItemInfo), typeof(InventoryVMExtensions) })
                Assert.False(type.IsVisible, type.FullName);
        }

        [Fact]
        public void ValueSliderSnapsAndClamps()
        {
            Assert.Equal(0, TradeSettingSteps.ValueLimit(0));
            Assert.Equal(1000, TradeSettingSteps.ValueLimit(750));
            Assert.Equal(50000, TradeSettingSteps.ValueLimit(int.MaxValue));
        }

        [Fact]
        public void AnalyzeMarket_DoesNotRunSecondSellSimulationForSplitTransactions()
        {
            string source = ReadSource("TradeOptimizer", "TradeOptimizerProvider.cs");
            string analyzeMarket = SliceMethod(source, "private static TradePlan? Analyze(");

            Assert.DoesNotContain("SimulateAndCollectOrders", analyzeMarket);
        }

        [Fact]
        public void TradingEngine_BoundsBuyLoopAndDiagnosticSpam()
        {
            string source = ReadSource("TradeOptimizer", "TradePlanner.cs");

            Assert.Contains("MaxBuyLoopIterations", source);
            Assert.Contains("MaxBuySkipDiagnostics", source);
            Assert.Contains("[Buy Loop Guard]", source);
            Assert.Contains("Additional buy-skip diagnostics suppressed", source);
        }


        [Fact]
        public void TradingEngine_AllStancesRespectSwapControl()
        {
            string source = ReadSource("TradeOptimizer", "TradePlanner.cs");
            string evaluator = ReadSource("TradeOptimizer", "TradeBuyCandidateEvaluator.cs");

            Assert.Contains("bool marginSwappingEnabled = settings.EnableMarginSwapping;", source);
            var settings = new Settings();
            for (int i = 0; i < 3; i++)
            {
                settings.TradingStanceDropdown.SelectedIndex = i;
                settings.SwapOpportunityCostPercent = 50;
                Assert.True(settings.EnableMarginSwapping);
                settings.SwapOpportunityCostPercent = 0;
                Assert.False(settings.EnableMarginSwapping);
            }
            Assert.Contains("SwapCandidateSet.Empty", source);
            Assert.Contains("FindWorstOwnedSwapCandidates", source);
            Assert.Contains("TradeBlockReason.Overburdened", evaluator);
        }


        [Fact]
        public void TradingEngine_DoesNotUseDisplayNameForSameStopExclusion()
        {
            string source = ReadSource("TradeOptimizer", "TradePlanner.cs");

            Assert.DoesNotContain("localExcludedItems.Add(itemObj.Name.ToString())", source);
            Assert.DoesNotContain("localExcludedItems.Contains(itemObj.Name.ToString())", source);
            Assert.Contains("localExcludedItems.Add(stack.IdentityKey)", source);
            Assert.Contains("SoldInSameStop = localExcludedItems.Contains(stack.IdentityKey)", source);
        }

        [Fact]
        public void Provider_UsesCoreClonedPricingSessionInsteadOfLiveRosterRestore()
        {
            string source = ReadSource("TradeOptimizer", "TradeOptimizerProvider.cs");

            Assert.Contains("TradePricingSession.CreateSimulated", source);
            Assert.DoesNotContain("party.ItemRoster.Clear()", source);
            Assert.DoesNotContain("settlement.ItemRoster.Clear()", source);
            Assert.DoesNotContain("CreateAndInitInventoryLogic(party, settlement, false)", source);
        }

        [Fact]
        public void Provider_UsesPlannerRecordedActionsInsteadOfInventoryDiff()
        {
            string source = ReadSource("TradeOptimizer", "TradeOptimizerProvider.cs");
            string analyzeMarket = SliceMethod(source, "private static TradePlan? Analyze(");

            Assert.Contains("TradingEngine.PlanOptimization", analyzeMarket);
            Assert.Contains("TradeOperation.Compile", source);
            Assert.DoesNotContain("finalPlayerCounts", analyzeMarket);
            Assert.DoesNotContain("eqElementMap", analyzeMarket);
        }

        [Fact]
        public void Provider_HonorsSimulationModeBeforeReturningExecutableTrades()
        {
            string source = ReadSource("TradeOptimizer", "TradeOptimizerProvider.cs");
            foreach (var signature in new[] { "public TradeSequence? PlanSequence(", "public TradeProposal AnalyzeMarket(" })
            {
                var body = SliceMethod(source, signature);
                Assert.Contains("SimulationMode", body);
                Assert.Contains("Empty()", body);
            }
        }

        [Fact]
        public void TradePlanner_AppliesLootHandlingModes()
        {
            string source = ReadSource("TradeOptimizer", "TradePlanner.cs");

            Assert.Contains("isLoot && settings.LootHandling == LootHandlingMode.Liquidate", source);
            Assert.Contains("settings.PreserveXp && stack.Mixed", source);
            Assert.Contains("Math.Min(maxSellable, stack.Purchased.GetValueOrDefault())", source);
        }

        [Fact]
        public void TradePlanner_AppliesCategoryPolicyToSplitSales()
        {
            string source = ReadSource("TradeOptimizer", "TradePlanner.cs");
            string sales = SliceMethod(source, "private static void PlanSellPhase");

            Assert.Contains("TradeCandidatePolicy.CanTradeByMode", sales);
            Assert.Contains("isBuy: false", sales);
        }

        [Fact]
        public void TradePlanner_UsesTradeContextForAnimalHeadroom()
        {
            string source = ReadSource("TradeOptimizer", "TradePlanner.cs");

            Assert.Contains("RemainingAnimalSlots = request.TradeContext.FreeAnimalSlots", source);
            Assert.Contains("AnimalsBoughtSoFar = state.TotalAnimalsBoughtInSim", source);
            Assert.DoesNotContain("HerdingCalculator.GetRemainingAnimalSlots", source);
        }

        [Fact]
        public void TradePlanner_StopsSellPlanningWhenMerchantGoldIsDepleted()
        {
            string planner = ReadSource("TradeOptimizer", "TradePlanner.cs");
            string models = ReadSource("TradeOptimizer", "TradePlanningModels.cs");
            string provider = ReadSource("TradeOptimizer", "TradeOptimizerProvider.cs");

            Assert.Contains("request.TradeContext.AvailableMerchantGold", planner);
            Assert.Contains("state.CurrentMerchantGold < currentPrice", planner);
            Assert.Contains("TradeBlockReason.MerchantGoldDepleted", planner);
            Assert.Contains("state.CurrentMerchantGold -= price", planner);
            Assert.Contains("context.AvailableMerchantGold", provider);
            Assert.Contains("MerchantGoldDepleted", models);
        }

        [Fact]
        public void TradePlanner_UsesStableSellPriceForVillages()
        {
            string planner = ReadSource("TradeOptimizer", "TradePlanner.cs");
            string sellPhase = SliceMethod(planner, "private static void PlanSellPhase");

            Assert.Contains("bool useStableSellPrice = request.TradeContext.SellPricesAreStatic;", sellPhase);
            Assert.Contains("currentPrice = useStableSellPrice ? startPrice : GetSellPrice(logic, stack);", sellPhase);
            Assert.DoesNotContain("Settlement.IsVillage", sellPhase);
        }

        private static string ReadSource(params string[] parts)
        {
            string root = FindRepoRoot();
            return File.ReadAllText(Path.Combine(root, Path.Combine(parts)));
        }

        private static string SliceMethod(string source, string marker)
        {
            int start = source.IndexOf(marker, StringComparison.Ordinal);
            Assert.True(start >= 0, $"Could not find marker: {marker}");

            int depth = 0;
            bool started = false;
            for (int i = start; i < source.Length; i++)
            {
                if (source[i] == '{')
                {
                    depth++;
                    started = true;
                }
                else if (source[i] == '}')
                {
                    depth--;
                    if (started && depth == 0)
                    {
                        return source.Substring(start, i - start + 1);
                    }
                }
            }

            throw new InvalidOperationException($"Could not slice method for marker: {marker}");
        }

        [Fact]
        public void CustomThresholdsUseTheSameLimitsAtAnyFullness()
        {
            Assert.Equal(TradeBlockReason.None, TradeCandidatePolicy.BuyPrice(70, 100, TradingStance.Balanced,
                false, .8f, null, null));
            Assert.Equal(TradeBlockReason.None, TradeCandidatePolicy.BuyPrice(70, 100, TradingStance.Balanced,
                true, .8f, null, null));
            var settings = new Settings();
            Assert.True(TradeCandidatePolicy.SellPrice(settings, true, 126, 100, null));
            Assert.False(TradeCandidatePolicy.SellPrice(settings, false, 126, 100, 0));
            settings.PricingPolicyDropdown.SelectedIndex = 1;
            Assert.False(TradeCandidatePolicy.SellPrice(settings, true, 126, 100, null));
            Assert.True(TradeCandidatePolicy.SellPrice(settings, true, 130, 100, null));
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
