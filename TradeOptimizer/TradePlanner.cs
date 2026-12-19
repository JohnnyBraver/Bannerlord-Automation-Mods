using System;
using System.Collections.Generic;
using System.Linq;
using SettlementAutomationCore;
using SettlementAutomationCore.Transactions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.ViewModelCollection.Inventory;
using TaleWorlds.Core;

namespace TradeOptimizer
{
    internal sealed class TradePlanner
    {
        private const int MaxPlanningPasses = 8;
        private const int MaxBuyLoopIterations = 1000;
        private const int MaxBuySkipDiagnostics = 25;

        public TradePlan CreatePlan(TradePlanningRequest request)
        {

            var vm = request.InventoryVm;
            var settings = request.Settings;
            var logic = vm.GetInventoryLogic();
            string otherPartyName = logic?.OtherParty?.Name?.ToString() ?? "Unknown";
            TradingEngine.WriteLog($"=== Optimization Run started for: {otherPartyName} (Version: {SubModule.Version}, Simulation Mode: {settings.SimulationMode}) ===");
            if (request.TownPrices != null)
            {
                var settlement = request.TradeContext.Settlement;
                TradingEngine.WriteLog($"[Market] town={settlement.StringId} prosperity={settlement.Town.Prosperity:F0}");
            }

            float startWeight = MobileParty.MainParty != null
                ? SettlementAutomationCore.Helpers.InventoryHelper.GetRosterWeight(MobileParty.MainParty.ItemRoster)
                : 0f;
            float usableCapacity = startWeight + request.TradeContext.CargoCapacityBalance;
            var state = new TradeSimulationState(request.TradeContext.AvailableGold, request.TradeContext.AvailableMerchantGold, startWeight, usableCapacity);

            TradingEngine.WriteLog($"Initial Balance: {state.CurrentBalance} (Hero Gold: {Hero.MainHero?.Gold ?? 0}, Merchant Gold: {state.CurrentMerchantGold}, Logic TotalAmount: {logic?.TotalAmount ?? 0})");
            TradingEngine.WriteLog($"Trade Signal Access: mode={settings.InformationAccessDropdown.SelectedValue}, stance={settings.Stance}, policy={settings.PricingPolicyDropdown.SelectedValue}, hasTier1={PricingService.HasTier1Perks()}, hasTier2={PricingService.HasTier2Perks()}");

            var localExcludedItems = new HashSet<string>(request.ExcludedItemKeys, StringComparer.Ordinal);
            // A manually drafted sale has not consumed its ledger entry yet.
            // Leave existing drafts alone, including when Auto is pressed twice.
            if (!request.Automatic && logic != null)
                foreach (var fill in logic.GetBoughtItems().Concat(logic.GetSoldItems()))
                    localExcludedItems.Add(TradingEngine.GetTradeIdentityKey(fill.Item1.EquipmentElement));
            var snapshot = TradeMarketSnapshot.Capture(vm, logic, request.TownSignals);
            var plan = new TradePlan(state);
            if (settings.MarketSaturationPercent > 0 && request.TownPrices != null)
                state.MarketPressure = new MarketSaturation(request.TradeContext, snapshot, settings.MarketSaturationPercent);
            TradingEngine.WriteLog($"[Saturation] cargo={settings.InventorySaturationResistance}d, market={(state.MarketPressure == null ? 0 : settings.MarketSaturationPercent)}%");
            foreach (var stack in snapshot.PlayerStacks)
                plan.Cargo[stack.IdentityKey] = new CargoPosition(stack.InitialCount,
                    stack.Purchased.HasValue ? stack.LedgerCount : (int?)null);
            var estimates = request.RunBuyPhase ? RumorPricing.Capture(logic, snapshot.MerchantStacks) : null;

            // Spending can replenish a trader who could not pay an earlier
            // offer. Retry just those stacks, sharing the original buy guard.
            HashSet<string>? retry = null;
            for (int pass = 0; pass < MaxPlanningPasses; pass++)
            {
                var blocked = new HashSet<string>(StringComparer.Ordinal);
                int purchases = state.Purchases;
                int sales = state.Sales;
                if (request.RunSellPhase)
                    PlanSellPhase(request, snapshot, state, plan, localExcludedItems, logic, retry, blocked);
                if (pass > 0 && state.Sales == sales) break;
                if (request.RunBuyPhase)
                    PlanBuyPhase(request, snapshot, state, plan, localExcludedItems, logic, estimates!);
                if (!request.Staged || blocked.Count == 0 || purchases == state.Purchases ||
                    state.BuyIterations >= MaxBuyLoopIterations) break;
                retry = blocked;
            }

            WriteOptimizationSummary(plan);
            return plan;
        }

        private static void PlanSellPhase(
            TradePlanningRequest request,
            TradeMarketSnapshot snapshot,
            TradeSimulationState state,
            TradePlan plan,
            ISet<string> localExcludedItems,
            InventoryLogic? logic, ISet<string>? retry, ISet<string> blocked)
        {
            var settings = request.Settings;
            foreach (var stack in snapshot.PlayerStacks)
            {
                if (retry != null && !retry.Contains(stack.IdentityKey)) continue;
                int priorSold = state.GetSoldCount(stack.IdentityKey);
                if (!TradeCandidatePolicy.CanTradeByMode(
                        stack.Item,
                        settings.FoodTradingMode,
                        settings.LivestockTradingMode,
                        settings.MountsTradingMode,
                        settings.CraftingMaterialsTradingMode,
                        isBuy: false))
                {
                    continue;
                }

                if ((!request.Automatic && localExcludedItems.Contains(stack.IdentityKey))
                    || state.GetBoughtCount(stack.IdentityKey) > 0) continue;
                var sellableEntry = request.TradeContext.SellableItems.FirstOrDefault(s => s.Matches(stack.EquipmentElement));
                int maxSellable = (sellableEntry?.AvailableQuantity ?? 0) - state.GetSoldCount(stack.IdentityKey);
                if (maxSellable <= 0)
                {
                    TradingEngine.WriteLog($"[Reserve] {stack.Name}: owned={stack.InitialCount}, available=0 (locked or reserved)");
                    continue;
                }

                // RecordSales credits tracked units at the whole transaction's mean
                // sale price. Commit them separately before cheaper units dilute XP.
                bool split = settings.PreserveXp && stack.Mixed;
                if (split && !request.Staged) maxSellable = Math.Min(maxSellable, stack.Purchased.GetValueOrDefault());
                bool profitOnly = request.TradeContext.SellPricesAreStatic && stack.BuyReferencePrice <= 0;
                if (profitOnly)
                {
                    // No market signal for the tail. Liquidate and surplus rules
                    // must not inherit the profitable color of the purchased units.
                    maxSellable = Math.Min(maxSellable, stack.Purchased.GetValueOrDefault() - priorSold);
                    if (maxSellable <= 0) continue;
                }

                bool surplusFood = settings.SellSurplusFood
                    && settings.Stance != TradingStance.Selective && stack.Item.IsFood
                    && (stack.Purchased == 0 || split) && stack.InitialCount > settings.FoodStockLimit;
                // Capture the market benchmark before the first fill, even if
                // the purchased portion uses its recorded cost instead.
                float marketReference = stack.BuyReferencePrice;
                if (surplusFood && request.TownSignals == null)
                    marketReference = PricingService.GetReferencePrice(logic, stack.EquipmentElement, null, 0, true);
                float baseReferencePrice = stack.SellReferencePrice;
                float avgPriceForBuy = snapshot.GetBuyReferencePrice(stack.IdentityKey);
                int startPrice = GetSellPrice(logic, stack);
                int currentPrice = startPrice;
                int sold = 0;
                int totalGoldGained = 0;
                int funded = 0, fundedGold = 0;
                bool useStableSellPrice = request.TradeContext.SellPricesAreStatic;
                bool isLoot = stack.Purchased == 0;
                TradeBlockReason stopReason = TradeBlockReason.None;
                string stopDetails = string.Empty;

                while (sold < maxSellable)
                {
                    currentPrice = useStableSellPrice ? startPrice : GetSellPrice(logic, stack);
                    if (profitOnly && !TradeCandidatePolicy.VisibleProfit(stack.PurchasePrice, currentPrice)) break;
                    bool shouldSell = false;

                    isLoot = stack.Purchased <= priorSold + sold;
                    bool forceLootSale = isLoot && settings.LootHandling == LootHandlingMode.Liquidate;
                    // RecordSales consumes tracked units first, even in an unsplit draft.
                    bool useCost = stack.UsesCostAt(priorSold + sold);
                    baseReferencePrice = useCost ? stack.SellReferencePrice : stack.BuyReferencePrice;
                    int? premium = useCost || forceLootSale ? null : request.TownPrices?.GetPremium(stack);
                    bool bandSale = useCost && request.TownSignals != null;
                    int marketBand = bandSale ? request.Signals!.Market(stack.EquipmentElement) : 0;
                    int profitBand = bandSale ? VanillaSignals.ProfitBand(baseReferencePrice, currentPrice) : 0;
                    bool pressure = state.CargoFullness >= settings.CargoLimitThreshold;
                    if (premium.HasValue && (sold == 0 || sold == stack.CostBasisUnits))
                        TradingEngine.WriteLog($"[Tooltip Sell] {stack.Name}: premium={premium}%, quote={currentPrice}d, already sold={sold}");
                    if (forceLootSale)
                    {
                        shouldSell = currentPrice > 0;
                        if (!shouldSell)
                        {
                            stopReason = TradeBlockReason.PriceThreshold;
                            stopDetails = "loot sell price was not positive";
                        }
                    }
                    else
                    {
                        if (baseReferencePrice <= 0f)
                        {
                            stopReason = TradeBlockReason.UnknownReferencePrice;
                            stopDetails = "valuation reference could not be determined";
                            plan.RecordBlock(new TradeDecisionTrace(
                                TradePlanPhase.Sell,
                                stack.IdentityKey,
                                stack.Name,
                                stopReason,
                                stopDetails,
                                currentPrice,
                                baseReferencePrice));
                            break;
                        }

                        bool surplusSale = surplusFood && stack.InitialCount - priorSold - sold > settings.FoodStockLimit
                            && TradeCandidatePolicy.PassesSellPriceThreshold(currentPrice, marketReference, settings.FoodSurplusThreshold);
                        shouldSell = surplusSale || (bandSale
                            ? VanillaSignals.AuthorizeSale(settings.Stance, profitBand, marketBand, pressure)
                            : TradeCandidatePolicy.SellPrice(settings, useCost, currentPrice, baseReferencePrice, premium));
                        if (bandSale && (sold == 0 || !shouldSell))
                            TradingEngine.WriteLog($"[Sale signals] {stack.Name}: quote={currentPrice}d, profit={profitBand}, market={marketBand}, cargoPressure={pressure}, surplus={surplusSale}, eligible={shouldSell}");
                        if (split && useCost && currentPrice < stack.PurchasePrice) shouldSell = false;
                    }

                    if (!shouldSell)
                    {
                        if (stopReason == TradeBlockReason.None)
                        {
                            stopReason = TradeBlockReason.PriceThreshold;
                            stopDetails = $"price={currentPrice}, reference={baseReferencePrice:F1}, rule={settings.SellRule(useCost)}";
                            if (premium.HasValue) stopDetails += $", tooltip premium={premium}%";
                        }

                        TradingEngine.WriteLog($"[Trace-Sell] {stack.Name}: SKIPPED | {TradeBlockReasonFormatter.Format(stopReason, stopDetails)}");
                        plan.RecordBlock(new TradeDecisionTrace(
                            TradePlanPhase.Sell,
                            stack.IdentityKey,
                            stack.Name,
                            stopReason,
                            stopDetails,
                            currentPrice,
                            baseReferencePrice));
                        break;
                    }

                    if (request.TownPrices != null && !forceLootSale &&
                        WouldRebuy(request, snapshot, state, stack, out int reverseBuy, out _))
                    {
                        stopReason = TradeBlockReason.SellBuyConflict;
                        stopDetails = $"selling at {currentPrice}d would trigger a fresh buy at {reverseBuy}d";
                        TradingEngine.WriteLog($"[Hold] {stack.Name}: {stopDetails}");
                        plan.RecordBlock(new TradeDecisionTrace(TradePlanPhase.Sell, stack.IdentityKey,
                            stack.Name, stopReason, stopDetails, currentPrice, baseReferencePrice));
                        break;
                    }
                    if (request.TownPrices == null && !forceLootSale)
                    {
                        int buyPrice = GetBuyPrice(logic, stack);
                        float fullness = state.CargoFullness;
                        bool isBuyCandidate = TradeCandidatePolicy.BuyPrice(buyPrice, avgPriceForBuy, settings.Stance,
                            fullness >= settings.CargoLimitThreshold, settings.BuyPriceThresholdFactor,
                            avgPriceForBuy * settings.GoodBuyThreshold, request.Signals?.Market(stack.EquipmentElement),
                            request.Signals == null ? request.TownPrices?.GetDiscount(stack) : null,
                            saturation: Saturation(settings, state, stack, state.GetOwnedCount(stack.IdentityKey))) == TradeBlockReason.None;
                        // Aggressive only breaks a tie after ordinary sale checks pass.
                        // Recheck each unit because the price and tracked remainder change.
                        if (isBuyCandidate && !TradeCandidatePolicy.PrioritizeProfitableSale(
                            settings.Stance, stack.Purchased, priorSold + sold, stack.PurchasePrice, currentPrice))
                        {
                            if (settings.Stance == TradingStance.Selective ||
                                (settings.Stance == TradingStance.Aggressive && stack.Purchased > priorSold + sold &&
                                 currentPrice <= stack.PurchasePrice))
                            {
                                stopReason = TradeBlockReason.SellBuyConflict;
                                stopDetails = $"price below buy threshold (Stance: {settings.Stance})";
                                TradingEngine.WriteLog($"[Trace-Sell] {stack.Name}: SKIPPED (Conflict) | {stopDetails}");
                                plan.RecordBlock(new TradeDecisionTrace(
                                    TradePlanPhase.Sell,
                                    stack.IdentityKey,
                                    stack.Name,
                                    stopReason,
                                    stopDetails,
                                    currentPrice,
                                    baseReferencePrice));
                                break;
                            }

                            if (!TradeCandidatePolicy.SellPrice(settings, useCost, currentPrice, baseReferencePrice, premium, strong: true))
                            {
                                float limit = settings.CargoLimitThreshold;
                                if (fullness < limit)
                                {
                                    stopReason = TradeBlockReason.SellBuyConflict;
                                    stopDetails = $"price below buy threshold (Stance: {settings.Stance}, Fullness {fullness:P0} < {limit:P0})";
                                    TradingEngine.WriteLog($"[Trace-Sell] {stack.Name}: SKIPPED (Conflict) | {stopDetails}");
                                    plan.RecordBlock(new TradeDecisionTrace(
                                        TradePlanPhase.Sell,
                                        stack.IdentityKey,
                                        stack.Name,
                                        stopReason,
                                        stopDetails,
                                        currentPrice,
                                        baseReferencePrice));
                                    break;
                                }
                            }
                        }
                    }

                    bool needsFunding = state.CurrentMerchantGold < currentPrice;
                    if (needsFunding &&
                        !TryFundSale(request, snapshot, state, plan, logic, localExcludedItems, stack, currentPrice))
                    {
                        blocked.Add(stack.IdentityKey);
                        stopReason = TradeBlockReason.MerchantGoldDepleted;
                        stopDetails = $"merchantGold={state.CurrentMerchantGold}, price={currentPrice}";
                        plan.RecordBlock(new TradeDecisionTrace(TradePlanPhase.Sell, stack.IdentityKey,
                            stack.Name, stopReason, stopDetails, currentPrice, baseReferencePrice));
                        break;
                    }
                    int price = currentPrice;
                    if (needsFunding)
                    {
                        funded++;
                        fundedGold += price;
                        plan.RecordAction(new PlannedTradeAction(PlannedTradeActionKind.Sell, TradePlanPhase.MerchantSwap,
                            stack.EquipmentElement, stack.IdentityKey, stack.Name, 1, price, price, price,
                            avgPriceForBuy, 0, isLoot, isMarginSwap: true));
                    }
                    ApplyTransfer(request, logic, stack.ItemVm, stack.EquipmentElement, quantity: 1, isBuy: false);
                    sold++;
                    totalGoldGained += price;
                    state.CurrentBalance += price;
                    state.CurrentMerchantGold -= price;
                    if (IsAnimalOrMount(stack.Item)) state.TotalAnimalsBoughtInSim--;
                    else state.NetWeightAdded -= stack.Weight;
                    state.Sell(stack.IdentityKey, price);

                    localExcludedItems.Add(stack.IdentityKey);
                }

                WriteSellResult(settings, stack, isLoot, sold, startPrice, currentPrice, baseReferencePrice, totalGoldGained, stopReason, stopDetails);

                if (sold > funded)
                {
                    plan.RecordAction(new PlannedTradeAction(
                        PlannedTradeActionKind.Sell,
                        TradePlanPhase.Sell,
                        stack.EquipmentElement,
                        stack.IdentityKey,
                        stack.Name,
                        sold - funded,
                        totalGoldGained - fundedGold,
                        startPrice,
                        currentPrice,
                        snapshot.GetBuyReferencePrice(stack.IdentityKey),
                        0f,
                        isLoot));
                }
            }
        }

        // A sale unlocks only its premium over holding the item. A past low
        // purchase price by itself cannot justify an expensive funding purchase.
        internal static bool CanFundSale(float premium, float loss, int percent) =>
            percent > 0 && premium > 0 && loss >= 0 && loss < premium && loss <= premium * percent / 100f;

        private static bool TryFundSale(TradePlanningRequest request, TradeMarketSnapshot snapshot,
            TradeSimulationState state, TradePlan plan, InventoryLogic? logic, ISet<string> excluded,
            TradeMarketStack sale, int price)
        {
            var settings = request.Settings;
            if (!settings.EnableMarginSwapping || !request.RunBuyPhase || !request.ApplyTransfers ||
                logic == null || sale.BuyReferencePrice <= 0 ||
                (sale.UsesCostAt(state.GetSoldCount(sale.IdentityKey)) && price <= sale.PurchasePrice)) return false;
            float premium = price - (request.TownSignals?.Reference(sale.EquipmentElement) ?? sale.BuyReferencePrice);
            if (premium <= 0) return false;
            int shortfall = price - state.CurrentMerchantGold;
            float free = request.TradeContext.CargoCapacityBalance - state.NetWeightAdded
                + (IsAnimalOrMount(sale.Item) ? 0 : sale.Weight);
            var pending = new List<(TradeMarketStack Stack, int Price)>();
            int spent = 0;
            float loss = 0;
            bool complete = false;
            try
            {
                // Draft the cheapest opportunity cost per denar first. Requote
                // each unit on the current inventory, including demand changes.
                while (spent < shortfall && pending.Count < MaxBuyLoopIterations)
                {
                    TradeMarketStack? best = null;
                    float bestScore = float.NegativeInfinity;
                    int bestPrice = 0;
                    float bestCost = 0;
                    foreach (var buy in snapshot.MerchantStacks)
                    {
                        if (buy.Item.ItemCategory == sale.Item.ItemCategory || IsAnimalOrMount(buy.Item)
                            || buy.BuyReferencePrice <= 0 || excluded.Contains(buy.IdentityKey)
                            || !TradeCandidatePolicy.CanTradeByMode(buy.Item, settings.FoodTradingMode,
                                settings.LivestockTradingMode, settings.MountsTradingMode, settings.CraftingMaterialsTradingMode, true))
                            continue;
                        int quote = GetBuyPrice(logic, buy);
                        int count = pending.Count(p => p.Stack == buy);
                        int owned = state.GetOwnedCount(buy.IdentityKey) + count;
                        float fundingReference = request.TownSignals?.Reference(buy.EquipmentElement) ?? buy.BuyReferencePrice;
                        float margin = fundingReference - quote - Saturation(settings, state, buy, owned);
                        float overpay = Math.Max(0, -margin);
                        if (quote <= 0 || !CanFundSale(premium, loss + overpay, settings.SwapOpportunityCostPercent)) continue;
                        var input = new TradeBuyCandidateInput
                        {
                            FundingSale = true, InitialMerchantCount = buy.InitialCount,
                            BoughtSoFar = state.GetBoughtCount(buy.IdentityKey) + count,
                            EnforceCargoLimit = request.TradeContext.EnforceCargoLimit,
                            FreeCargo = free, ItemWeight = buy.Weight,
                            PurchaseLimitScope = settings.PurchaseLimitScope,
                            CurrentlyOwned = owned,
                            VisitSpentSoFar = state.GetBuyGold(buy.IdentityKey)
                                + pending.Where(p => p.Stack == buy).Sum(p => p.Price),
                            CurrentBalance = state.CurrentBalance + price - spent,
                            CurrentPrice = quote, AveragePrice = fundingReference,
                            MaxStackSizeToBuy = settings.MaximumUnitsPerItem,
                            MaxStackValueToBuy = settings.MaximumValuePerItem
                        };
                        if (!TradeBuyCandidateEvaluator.Evaluate(input).Accepted ||
                            WouldResell(request, snapshot, state, buy, quote, out _, count,
                                pending.Where(p => p.Stack == buy).Sum(p => p.Price),
                                pending.Where(p => p.Stack != buy).Sum(p => p.Stack.Weight)
                                    - (IsAnimalOrMount(sale.Item) ? 0 : sale.Weight))) continue;
                        float score = margin / Math.Min(quote, shortfall - spent);
                        if (score <= bestScore) continue;
                        best = buy;
                        bestScore = score;
                        bestPrice = quote;
                        bestCost = overpay;
                    }
                    if (best == null) return false;
                    int debt = logic.TransactionDebt;
                    ApplyTransfer(request, logic, best.ItemVm, best.EquipmentElement, 1, true);
                    if (logic.TransactionDebt == debt) return false;
                    pending.Add((best, bestPrice));
                    if (logic.TransactionDebt - debt != bestPrice) return false;
                    spent += bestPrice;
                    free -= best.Weight;
                    loss += bestCost;
                }
                if (spent < shortfall || GetSellPrice(logic, sale) != price) return false;
                complete = true;
            }
            finally
            {
                if (!complete)
                    for (int i = pending.Count - 1; i >= 0; i--)
                        ApplyTransfer(request, logic, pending[i].Stack.ItemVm, pending[i].Stack.EquipmentElement, 1, false);
            }
            foreach (var (stack, quote) in pending)
                RecordBuy(snapshot, state, plan, stack, quote, 0, TradePlanPhase.MerchantSwap);
            TradingEngine.WriteLog($"[Merchant Swap] Plan {spent}d in purchases to sell {sale.Name} at {price}d. Premium={premium:F1}d, cost including saturation={loss:F1}d.");
            return true;
        }

        private static void WriteSellResult(
            Settings settings,
            TradeMarketStack stack,
            bool isLoot,
            int sold,
            int startPrice,
            int currentPrice,
            float baseReferencePrice,
            int totalGoldGained,
            TradeBlockReason stopReason,
            string stopDetails)
        {
            if (isLoot && settings.LootHandling == LootHandlingMode.Liquidate)
            {
                TradingEngine.WriteLog($"[Liquidate] Planned {sold}x {stack.Name} for {totalGoldGained}d");
                return;
            }

            if (baseReferencePrice <= 0f)
            {
                TradingEngine.WriteLog($"[Sell Result] {stack.Name}: SKIPPED (Valuation reference undetermined)");
                return;
            }

            float startRatio = stack.SellReferencePrice > 0 ? startPrice / stack.SellReferencePrice : 1f;
            float endRatio = baseReferencePrice > 0 ? currentPrice / baseReferencePrice : 1f;
            if (sold > 0)
            {
                TradingEngine.WriteLog($"[Sell Result] {stack.Name}: PLAN SELL {sold} units | StartPrice={startPrice} (Ratio={startRatio:P1}), EndPrice={currentPrice} (Ratio={endRatio:P1}) | BaseRef={baseReferencePrice:F1}, Rule={settings.SellRule(stack.UsesCostAt(sold > 0 ? sold - 1 : 0))} | Gold={totalGoldGained}d");
            }
            else
            {
                string reasonString = stopReason != TradeBlockReason.None
                    ? $" ({TradeBlockReasonFormatter.Format(stopReason, stopDetails)})"
                    : "";
                TradingEngine.WriteLog($"[Sell Result] {stack.Name}: KEEP | Price={currentPrice} (Ratio={endRatio:P1}), BaseRef={baseReferencePrice:F1}, Rule={settings.SellRule(stack.UsesCostAt(sold > 0 ? sold - 1 : 0))}{reasonString}");
            }
        }

        private static void PlanBuyPhase(
            TradePlanningRequest request,
            TradeMarketSnapshot snapshot,
            TradeSimulationState state,
            TradePlan plan,
            ISet<string> localExcludedItems,
            InventoryLogic? logic, Dictionary<ItemObject, float> estimates)
        {
            var settings = request.Settings;
            var loggedSkipDiagnostics = new HashSet<string>(StringComparer.Ordinal);
            var sellerLog = new SwapSellerLog(state, TradingEngine.WriteLog);
            var loggedSwapBlocks = new HashSet<string>(StringComparer.Ordinal);
            int buySkipDiagnosticsWritten = 0;
            bool buySkipDiagnosticsSuppressed = false;
            bool marginSwappingEnabled = settings.EnableMarginSwapping;
            float largestCargoItem = marginSwappingEnabled && request.TradeContext.EnforceCargoLimit
                ? snapshot.MerchantStacks.Where(s => !IsAnimalOrMount(s.Item)).Select(s => s.Weight).DefaultIfEmpty().Max()
                : 0f;

            while (true)
            {
                state.BuyIterations++;
                if (state.BuyIterations > MaxBuyLoopIterations)
                {
                    TradingEngine.WriteLog($"[Buy Loop Guard] Stopped buy optimization after {MaxBuyLoopIterations} iterations to keep town-entry automation responsive.");
                    break;
                }

                SwapCandidateSet swapCandidates = largestCargoItem > 0 && largestCargoItem > request.TradeContext.CargoCapacityBalance - state.NetWeightAdded
                    ? FindWorstOwnedSwapCandidates(request, snapshot, state, logic, localExcludedItems, sellerLog)
                    : SwapCandidateSet.Empty;

                TradeMarketStack? bestItem = null;
                TradeBuyCandidateDecision? bestDecision = null;
                float bestProfitDensity = -1f;
                float bestRank = float.NegativeInfinity;
                SwapBasket? bestSwapCandidate = null;
                var iterationSkipReasons = new Dictionary<TradeBlockReason, int>();

                foreach (var stack in snapshot.MerchantStacks)
                {
                    bool categoryAllowed = TradeCandidatePolicy.CanTradeByMode(
                        stack.Item,
                        settings.FoodTradingMode,
                        settings.LivestockTradingMode,
                        settings.MountsTradingMode,
                        settings.CraftingMaterialsTradingMode,
                        isBuy: true);

                    int boughtSoFar = state.GetBoughtCount(stack.IdentityKey);
                    int currentPrice = GetBuyPrice(logic, stack);
                    float avgPrice = categoryAllowed && request.TownSignals != null
                        ? request.TownSignals.Reference(stack.EquipmentElement)
                        : snapshot.GetBuyReferencePrice(stack.IdentityKey);
                    int currentlyOwned = state.GetOwnedCount(stack.IdentityKey);
                    float saturation = Saturation(settings, state, stack, currentlyOwned);
                    float unitProfit = avgPrice - currentPrice - saturation;
                    float itemWeightDivisor = stack.Weight > 0.01f ? stack.Weight : 0.01f;
                    float profitDensity = unitProfit / itemWeightDivisor;
                    bool isAnimalOrMount = IsAnimalOrMount(stack.Item);
                    float fullness = state.CargoFullness;
                    float freeCargo = request.TradeContext.CargoCapacityBalance - state.NetWeightAdded;

                    var input = new TradeBuyCandidateInput
                    {
                        CategoryAllowed = categoryAllowed,
                        InitialMerchantCount = stack.InitialCount,
                        BoughtSoFar = boughtSoFar,
                        IsAnimalOrMount = isAnimalOrMount,
                        AnimalsBoughtSoFar = state.TotalAnimalsBoughtInSim,
                        RemainingAnimalSlots = request.TradeContext.FreeAnimalSlots,
                        EnforceCargoLimit = request.TradeContext.EnforceCargoLimit,
                        FreeCargo = freeCargo,
                        ItemWeight = stack.Weight,
                        MarginSwappingEnabled = marginSwappingEnabled,
                        ProfitDensity = profitDensity,
                        SaturationCost = saturation,
                        Stance = settings.Stance,
                        CargoFullness = fullness,
                        CargoLimitThreshold = settings.CargoLimitThreshold,
                        GoodBuyLimit = avgPrice * settings.GoodBuyThreshold,
                        PurchaseLimitScope = settings.PurchaseLimitScope,
                        CurrentlyOwned = currentlyOwned,
                        VisitSpentSoFar = state.GetBuyGold(stack.IdentityKey),
                        CurrentBalance = state.CurrentBalance,
                        CurrentPrice = currentPrice,
                        AveragePrice = avgPrice,
                        BuyPriceThresholdFactor = settings.BuyPriceThresholdFactor,
                        BuyBand = categoryAllowed ? request.Signals?.Market(stack.EquipmentElement, stack.ItemVm.ProfitType) : null,
                        DisplayedDiscount = categoryAllowed && request.Signals == null ? request.TownPrices?.GetDiscount(stack) : null,
                        MaxStackSizeToBuy = settings.MaximumUnitsPerItem,
                        MaxStackValueToBuy = settings.MaximumValuePerItem,
                        SoldInSameStop = localExcludedItems.Contains(stack.IdentityKey)
                    };

                    // Avoid pricing whole stacks for sold-out or ineligible purchases.
                    SwapBasket? selectedSwap = null;
                    var decision = TradeBuyCandidateEvaluator.Evaluate(input);
                    if (decision.Reason == TradeBlockReason.MarginSwapNotBetter ||
                        (decision.Reason == TradeBlockReason.BudgetProtection && !input.SoldInSameStop))
                    {
                        selectedSwap = SelectSwapCandidateFor(request, snapshot, state, stack, swapCandidates,
                            freeCargo, currentPrice - state.CurrentBalance, unitProfit, sellerLog);
                        if (selectedSwap != null)
                        {
                            input.SwapCandidateAvailable = true;
                            input.SwapSellPrice = selectedSwap.Revenue;
                            input.SwapFreedCargo = selectedSwap.Weight;
                            input.SwapProfitDensity = selectedSwap.ProfitDensity;
                            decision = TradeBuyCandidateEvaluator.Evaluate(input);
                        }
                    }
                    if (decision.Accepted && WouldResell(request, snapshot, state, stack, currentPrice, out int reverseSell,
                        weightAdjustment: decision.RequiresSwap ? -selectedSwap!.Weight : 0))
                    {
                        decision = TradeBuyCandidateDecision.Block(TradeBlockReason.SellBuyConflict,
                            $"buying at {currentPrice}d would trigger a fresh sale at {reverseSell}d");
                        if (loggedSwapBlocks.Add(stack.IdentityKey + ":hold"))
                            TradingEngine.WriteLog($"[Hold] {stack.Name}: buying at {currentPrice}d would trigger a fresh sale at {reverseSell}d");
                    }
                    if (!decision.Accepted)
                    {
                        if ((decision.Reason == TradeBlockReason.MarginSwapNotBetter ||
                             decision.Reason == TradeBlockReason.InventorySaturation) &&
                            loggedSwapBlocks.Add(stack.IdentityKey + ":" + decision.Reason))
                        {
                            LogSwap(request, snapshot, state, stack, currentPrice, selectedSwap, decision.Reason.ToString());
                        }
                        IncrementReason(iterationSkipReasons, decision.Reason);
                        plan.RecordBlock(new TradeDecisionTrace(
                            TradePlanPhase.DirectBuy,
                            stack.IdentityKey,
                            stack.Name,
                            decision.Reason,
                            decision.Details,
                            currentPrice,
                            avgPrice));

                        WriteBuySkipDiagnostic(
                            loggedSkipDiagnostics,
                            ref buySkipDiagnosticsWritten,
                            ref buySkipDiagnosticsSuppressed,
                            stack,
                            decision,
                            currentPrice,
                            avgPrice);
                        continue;
                    }

                    float rank = stack.EquipmentElement.ItemModifier == null && estimates.TryGetValue(stack.Item, out float resale)
                        ? (resale - currentPrice - saturation) / itemWeightDivisor : profitDensity;
                    if (rank > bestRank)
                    {
                        bestRank = rank;
                        bestProfitDensity = profitDensity;
                        bestItem = stack;
                        bestDecision = decision;
                        bestSwapCandidate = selectedSwap;
                    }
                }

                if (bestItem == null || bestDecision == null)
                {
                    WriteBuyLoopCompletionLog(iterationSkipReasons);
                    break;
                }

                int buyPrice = GetBuyPrice(logic, bestItem);
                if (state.GetBoughtCount(bestItem.IdentityKey) == 0 && request.Signals != null)
                    TradingEngine.WriteLog($"[Indicator Buy] {bestItem.Name}: signal={request.Signals.Market(bestItem.EquipmentElement, bestItem.ItemVm.ProfitType)}, quote={buyPrice}d, stance={settings.Stance}");
                else if (state.GetBoughtCount(bestItem.IdentityKey) == 0 &&
                    request.TownPrices?.GetDiscount(bestItem) is int discount && discount > 0)
                    TradingEngine.WriteLog($"[Tooltip Buy] {bestItem.Name}: {discount}% cheaper, quote={buyPrice}d, threshold={settings.BuyPriceThresholdFactor:P0}");
                if (bestDecision.RequiresSwap && bestSwapCandidate != null)
                {
                    LogSwap(request, snapshot, state, bestItem, buyPrice, bestSwapCandidate, "Planned");
                    foreach (var sale in bestSwapCandidate.Sales)
                        ExecuteSwapSell(request, snapshot, state, plan, logic, localExcludedItems, sale);
                }

                ExecuteBuy(request, snapshot, state, plan, logic, bestItem, buyPrice, bestProfitDensity, bestDecision.RequiresSwap ? TradePlanPhase.MarginSwap : TradePlanPhase.DirectBuy);
            }

            WriteBuyActionLogs(plan);
        }

        // Values are recorded before either transfer. A plan is not a confirmation.
        private static void LogSwap(TradePlanningRequest request, TradeMarketSnapshot snapshot,
            TradeSimulationState state, TradeMarketStack buy, int quote, SwapBasket? basket, string result)
        {
            var settings = request.Settings;
            int owned = state.GetOwnedCount(buy.IdentityKey);
            var opening = snapshot.PlayerStacks.FirstOrDefault(s => s.IdentityKey == buy.IdentityKey);
            float pressure = Saturation(settings, state, buy, owned);
            float reference = request.TownSignals?.Reference(buy.EquipmentElement) ?? buy.BuyReferencePrice;
            float gain = reference - quote - pressure;
            float allowed = Math.Max(0, gain) * settings.SwapOpportunityCostPercent / 100f;
            string details = $"[Swap Evaluation] {result} | capacity={state.UsableCapacity:F1}, resistance={settings.InventorySaturationResistance}, premium={settings.ExpectedFutureSalePremiumPercent}%, limit={settings.SwapOpportunityCostPercent}% | " +
                $"buy={buy.Name}, owned={owned}, weight={buy.Weight:F2}, quote={quote}, market={reference:F4}, saturation={pressure:F4}, gain={gain:F4}, maxCost={allowed:F4}";
            if (opening != null)
                details += $", openingTracked={opening.Purchased?.ToString() ?? "unknown"}, openingAverage={opening.PurchasePrice:F4}";
            if (basket == null && result == TradeBlockReason.MarginSwapNotBetter.ToString())
                details += $", no eligible combination, freeCargo={request.TradeContext.CargoCapacityBalance - state.NetWeightAdded:F1}";
            if (basket != null)
            {
                details += $", released={basket.Weight:F1}, netFreed={basket.Weight - buy.Weight:F1}, totalForgone={basket.Cost:F2}d, netGain={gain - basket.Cost:F2}d";
                foreach (var group in basket.Sales.GroupBy(s => s.Stack))
                {
                    var candidate = group.First();
                    var sell = candidate.Stack;
                    int sold = state.GetSoldCount(sell.IdentityKey);
                    int? tracked = sell.Purchased.HasValue ? Math.Max(0, sell.Purchased.Value - sold) : (int?)null;
                    string targets = "costTarget=n/a, hybrid=n/a";
                    if (tracked > 0 && sell.PurchasePrice > 0)
                    {
                        if (settings.VanillaIndicators)
                            targets = $"profitBand={VanillaSignals.ProfitBand(sell.PurchasePrice, candidate.SellPrice)}";
                        else
                        {
                            float target = sell.PurchasePrice * settings.SellPriceThresholdFactor;
                            targets = $"costTarget={target:F4}, hybrid={Math.Min(candidate.Expected, target):F4}";
                        }
                    }
                    details += $" | sell={sell.Name}, qty={group.Count()}, proceeds={group.Sum(c => c.SellPrice)}d, owned={state.GetOwnedCount(sell.IdentityKey)}, weight={sell.Weight:F2}, tracked={tracked?.ToString() ?? "unknown"}, average={sell.PurchasePrice:F4}, offer={candidate.SellPrice}, market={candidate.Market:F4}, expected={candidate.Expected:F4}, {targets}, saturation={candidate.Pressure:F4}, forgone={group.Sum(c => c.OpportunityCost):F4}";
                }
            }
            TradingEngine.WriteLog(details);
        }

        private static void ExecuteSwapSell(
            TradePlanningRequest request,
            TradeMarketSnapshot snapshot,
            TradeSimulationState state,
            TradePlan plan,
            InventoryLogic? logic,
            ISet<string> localExcludedItems,
            SwapCandidate swapCandidate)
        {
            var swapStack = swapCandidate.Stack;
            int swapPrice = swapCandidate.SellPrice;
            ApplyTransfer(request, logic, swapStack.ItemVm, swapStack.EquipmentElement, quantity: 1, isBuy: false);

            state.CurrentBalance += swapPrice;
            state.CurrentMerchantGold -= swapPrice;
            state.NetWeightAdded -= swapStack.Weight;

            state.Sell(swapStack.IdentityKey, swapPrice);
            localExcludedItems.Add(swapStack.IdentityKey);
            plan.RecordAction(new PlannedTradeAction(
                PlannedTradeActionKind.Sell,
                TradePlanPhase.MarginSwap,
                swapStack.EquipmentElement,
                swapStack.IdentityKey,
                swapStack.Name,
                1,
                swapPrice,
                swapPrice,
                swapPrice,
                snapshot.GetBuyReferencePrice(swapStack.IdentityKey),
                swapCandidate.ProfitDensity,
                isLoot: false,
                isMarginSwap: true));
        }

        private static void ExecuteBuy(
            TradePlanningRequest request,
            TradeMarketSnapshot snapshot,
            TradeSimulationState state,
            TradePlan plan,
            InventoryLogic? logic,
            TradeMarketStack stack,
            int buyPrice,
            float profitDensity,
            TradePlanPhase phase)
        {
            ApplyTransfer(request, logic, stack.ItemVm, stack.EquipmentElement, quantity: 1, isBuy: true);
            RecordBuy(snapshot, state, plan, stack, buyPrice, profitDensity, phase);
        }

        private static void RecordBuy(TradeMarketSnapshot snapshot, TradeSimulationState state, TradePlan plan,
            TradeMarketStack stack, int buyPrice, float profitDensity, TradePlanPhase phase)
        {
            state.CurrentBalance -= buyPrice;
            state.CurrentMerchantGold += buyPrice;
            if (IsAnimalOrMount(stack.Item)) state.TotalAnimalsBoughtInSim++;
            else state.NetWeightAdded += stack.Weight;

            state.RecordBought(stack.IdentityKey, 1, buyPrice);
            plan.RecordAction(new PlannedTradeAction(
                PlannedTradeActionKind.Buy,
                phase,
                stack.EquipmentElement,
                stack.IdentityKey,
                stack.Name,
                1,
                buyPrice,
                buyPrice,
                buyPrice,
                snapshot.GetBuyReferencePrice(stack.IdentityKey),
                profitDensity));
        }

        private static void ApplyTransfer(
            TradePlanningRequest request,
            InventoryLogic? logic,
            SPItemVM itemVm,
            EquipmentElement equipmentElement,
            int quantity,
            bool isBuy)
        {
            if (!request.ApplyTransfers || quantity <= 0)
            {
                return;
            }

            if (logic != null && Hero.MainHero != null)
            {
                var command = TransferCommand.Transfer(
                    quantity,
                    isBuy ? InventoryLogic.InventorySide.OtherInventory : InventoryLogic.InventorySide.PlayerInventory,
                    isBuy ? InventoryLogic.InventorySide.PlayerInventory : InventoryLogic.InventorySide.OtherInventory,
                    new ItemRosterElement(equipmentElement, quantity),
                    EquipmentIndex.None,
                    EquipmentIndex.None,
                    Hero.MainHero.CharacterObject);
                logic.AddTransferCommand(command);
                return;
            }

            for (int i = 0; i < quantity; i++)
            {
                if (isBuy)
                {
                    itemVm.ExecuteBuySingle();
                }
                else
                {
                    itemVm.ExecuteSellSingle();
                }
            }
        }

        // A buy pass may revisit the same stack hundreds of times. Keep the
        // first example per reason, separating actual stock from trial sales.
        internal sealed class SwapSellerLog
        {
            private readonly TradeSimulationState _state;
            private readonly Action<string> _write;
            private readonly HashSet<(string, string, bool)> _seen = new();

            internal SwapSellerLog(TradeSimulationState state, Action<string> write)
            {
                _state = state;
                _write = write;
            }

            internal void Skip(TradeMarketStack stack, string reason, int available, int preview = 0,
                string details = "", string? buyer = null)
            {
                string key = stack.IdentityKey;
                if (!_seen.Add((key, reason, preview > 0))) return;
                int sold = _state.GetSoldCount(key);
                int owned = stack.InitialCount + _state.GetBoughtCount(key) - sold;
                string target = buyer == null ? "" : $", buy={buyer}";
                string ledger = stack.Purchased.HasValue ? stack.LedgerCount.ToString() : "unknown";
                _write($"[Swap seller skipped] {stack.Name}: {reason}, owned={owned}, openingLedger={ledger}, " +
                    $"soldInDraft={sold}, trialSales={preview}, available={available}{target}" +
                    (details.Length == 0 ? "" : $", {details}"));
            }
        }

        private static SwapCandidateSet FindWorstOwnedSwapCandidates(
            TradePlanningRequest request,
            TradeMarketSnapshot snapshot,
            TradeSimulationState state,
            InventoryLogic? logic, ISet<string> excluded, SwapSellerLog sellerLog)
        {
            var candidates = new List<SwapCandidate>();

            foreach (var ownStack in snapshot.PlayerStacks)
            {
                if (!TradeCandidatePolicy.IsCommodityCandidate(ownStack.Item)) continue;
                var sellableEntry = request.TradeContext.SellableItems.FirstOrDefault(s => s.Matches(ownStack.EquipmentElement));
                int maxSellable = (sellableEntry?.AvailableQuantity ?? 0)
                    - state.GetSoldCount(ownStack.IdentityKey);

                string? reason = null;
                if (!request.Automatic && excluded.Contains(ownStack.IdentityKey)) reason = "ExistingDraft";
                else if (!TradeCandidatePolicy.CanTradeByMode(ownStack.Item, request.Settings.FoodTradingMode,
                    request.Settings.LivestockTradingMode, request.Settings.MountsTradingMode,
                    request.Settings.CraftingMaterialsTradingMode, isBuy: false)) reason = "CategoryPolicy";
                else if (IsAnimalOrMount(ownStack.Item) || ownStack.Weight <= 0) reason = "NoCargoReleased";
                else if (state.GetBoughtCount(ownStack.IdentityKey) > 0) reason = "BoughtInDraft";
                else if (ownStack.Mixed && request.Settings.PreserveXp && !request.Staged) reason = "MixedStackPreserveXP";
                else if (maxSellable <= 0) reason = sellableEntry == null ? "NoSellableEntry" : "ReservedOrExhausted";
                else if (request.Settings.SellSurplusFood && ownStack.Item.IsFood)
                {
                    maxSellable = Math.Min(maxSellable, state.GetOwnedCount(ownStack.IdentityKey)
                        - request.Settings.FoodStockLimit);
                    if (maxSellable <= 0) reason = "FoodStockLimit";
                }
                if (reason != null)
                {
                    sellerLog.Skip(ownStack, reason, Math.Max(0, maxSellable));
                    continue;
                }
                var candidate = QuoteSwapSale(request, snapshot, state, logic, ownStack, maxSellable, 0, null, sellerLog);
                if (candidate != null) candidates.Add(candidate);
            }

            return new SwapCandidateSet(candidates
                .OrderBy(candidate => candidate.ProfitDensity)
                .ToList());
        }

        // Draft each additional sale against the preceding unit's supply.
        // Keep the opening resale estimate fixed so dumping stock cannot
        // artificially lower its opportunity cost.
        private static SwapCandidate? QuoteSwapSale(TradePlanningRequest request, TradeMarketSnapshot snapshot,
            TradeSimulationState state, InventoryLogic? logic, TradeMarketStack stack, int available,
            float released, SwapCandidate? previous, SwapSellerLog sellerLog, string? buyer = null)
        {
            if (available <= 0) return null;
            var context = request.TradeContext;
            var element = stack.EquipmentElement;
            int extra = previous?.Count ?? 0;
            SwapCandidate? Reject(string reason, string details = "")
            {
                sellerLog.Skip(stack, reason, available, extra, details, buyer);
                return null;
            }
            SimulatedTownMarketData? draft = null;
            if (previous != null && request.TownPrices != null)
            {
                draft = SimulatedTownMarketData.PreviewTransfer(previous.Draft ?? context.Logic.MarketData, element, 1);
                if (draft == null) return Reject("PreviewUnavailable");
            }
            int offer = draft?.GetPrice(element, context.Party, true, context.Logic.OtherParty) ?? GetSellPrice(logic, stack);
            if (offer <= 0) return Reject("InvalidOffer");
            if (offer > state.CurrentMerchantGold) return Reject("MerchantGold", $"offer={offer}d, funds={state.CurrentMerchantGold}d");
            int sold = state.GetSoldCount(stack.IdentityKey) + extra;
            if (request.Signals != null && stack.UsesCostAt(sold))
            {
                if (VanillaSignals.ProfitBand(stack.PurchasePrice, offer) <= 0)
                    return Reject("NoProfitSignal", $"offer={offer}d, average={stack.PurchasePrice:F2}d");
            }
            else if (stack.UsesCostAt(sold) && offer < stack.PurchasePrice)
                return Reject("BelowCost", $"offer={offer}d, average={stack.PurchasePrice:F2}d");
            if (WouldRebuy(request, snapshot, state, stack, out int reverse, out string preview, draft, extra, released))
                return Reject("WouldRebuy", $"offer={offer}d, nextBuy={reverse}d, {preview}");
            if (request.Settings.SellSurplusFood && stack.Item.IsFood && stack.Purchased <= sold &&
                offer < stack.BuyReferencePrice * request.Settings.FoodSurplusThreshold) return Reject("FoodPriceFloor", $"offer={offer}d");
            float market = previous?.Market ?? request.TownSignals?.Reference(element)
                ?? PricingService.GetReferencePrice(logic, element, null, 0, true);
            if (market <= 0) return Reject("UnknownReference");
            int remaining = state.GetOwnedCount(stack.IdentityKey) - extra - 1;
            float pressure = Saturation(request.Settings, state, stack, remaining);
            float expected = TradeCandidatePolicy.ExpectedSale(market, request.Settings.ExpectedFutureSalePremiumPercent);
            return new SwapCandidate(stack, (expected - offer - pressure) / stack.Weight, offer, market,
                expected, pressure, available, extra + 1, draft);
        }

        private static SwapBasket? SelectSwapCandidateFor(TradePlanningRequest request, TradeMarketSnapshot snapshot,
            TradeSimulationState state, TradeMarketStack buy, SwapCandidateSet candidates,
            float free, int shortfall, float gain, SwapSellerLog sellerLog)
        {
            if (candidates.Items.Count == 0 || gain <= 0 || free >= buy.Weight || IsAnimalOrMount(buy.Item)) return null;
            float required = buy.Weight - Math.Max(0, free);
            float target = Math.Max(required, buy.Weight + state.StartWeight + state.NetWeightAdded
                - state.UsableCapacity * request.Settings.CargoLimitThreshold);
            int percent = request.Settings.SwapOpportunityCostPercent;
            // Do not change the target's price or combine independent previews
            // of the same category. Each category has one active stack.
            var choices = new List<SwapCandidate>();
            var categories = new HashSet<ItemCategory>();
            foreach (var sale in candidates.Items)
            {
                var category = sale.Stack.Item.ItemCategory;
                if (category == buy.Item.ItemCategory)
                    sellerLog.Skip(sale.Stack, "SameCategory", sale.Available, buyer: buy.Name);
                else if (!categories.Add(category))
                    sellerLog.Skip(sale.Stack, "OtherStackPreferred", sale.Available, buyer: buy.Name);
                else choices.Add(sale);
            }
            return BuildSwapBasket(choices, required, target, shortfall, state.CurrentMerchantGold,
                gain, buy.Weight, percent, (sale, weight) => QuoteSwapSale(request, snapshot, state,
                    request.TradeContext.Logic, sale.Stack, sale.Available - 1, weight, sale, sellerLog, buy.Name),
                (sale, reason, details) => sellerLog.Skip(sale.Stack, reason, sale.Available,
                    sale.Count - 1, details, buy.Name));
        }

        // Buy one unit. Once its weight and cash needs are met, favor extra
        // cargo relief down to the configured pressure threshold. The entire
        // group shares one opportunity-cost budget and the merchant's purse.
        internal static SwapBasket? BuildSwapBasket(List<SwapCandidate> choices, float required, float target,
            int shortfall, int merchantGold, float gain, float buyWeight, int percent,
            Func<SwapCandidate, float, SwapCandidate?> requote,
            Action<SwapCandidate, string, string>? rejected = null)
        {
            var basket = new SwapBasket();
            SwapCandidate? fallback = null;
            while (choices.Count > 0)
            {
                var sale = choices.OrderBy(c => c.ProfitDensity).First();
                choices.Remove(sale);
                if (sale.ProfitDensity >= gain / buyWeight)
                {
                    rejected?.Invoke(sale, "ProfitDensity", $"held={sale.ProfitDensity:F3}, target={gain / buyWeight:F3}");
                    break;
                }
                if (fallback == null && sale.Count == 1 && sale.SellPrice <= merchantGold &&
                    sale.Stack.Weight >= required && sale.SellPrice >= shortfall &&
                    SwapBasket.Fits(gain, percent, sale.OpportunityCost)) fallback = sale;
                if (sale.SellPrice > merchantGold - basket.Revenue)
                {
                    rejected?.Invoke(sale, "BasketMerchantGold", $"offer={sale.SellPrice}d, remaining={merchantGold - basket.Revenue}d");
                    continue;
                }
                if (!SwapBasket.Fits(gain, percent, basket.Cost + sale.OpportunityCost))
                {
                    rejected?.Invoke(sale, "OpportunityCost", $"offer={sale.SellPrice}d, spent={basket.Cost:F2}d, next={sale.OpportunityCost:F2}d, limit={gain * percent / 100f:F2}d");
                    continue;
                }
                basket.Add(sale);
                if (basket.Weight >= target && basket.Revenue >= shortfall) break;
                var next = sale.Available > 1 ? requote(sale, basket.Weight) : null;
                if (next != null) choices.Add(next);
            }
            if (basket.Weight >= required && basket.Revenue >= shortfall) return basket;
            if (fallback == null)
            {
                if (basket.Sales.Count > 0)
                    rejected?.Invoke(basket.Sales.Last(), "IncompleteBasket",
                        $"weight={basket.Weight:F1}/{required:F1}, proceeds={basket.Revenue}d, shortfall={Math.Max(0, shortfall)}d");
                return null;
            }
            var single = new SwapBasket();
            single.Add(fallback);
            return single;
        }

        private static void WriteBuySkipDiagnostic(
            HashSet<string> loggedSkipDiagnostics,
            ref int buySkipDiagnosticsWritten,
            ref bool buySkipDiagnosticsSuppressed,
            TradeMarketStack stack,
            TradeBuyCandidateDecision decision,
            int currentPrice,
            float avgPrice)
        {
            if (currentPrice >= avgPrice && decision.Reason != TradeBlockReason.AveragePriceUndetermined)
            {
                return;
            }

            string diagnosticKey = $"{stack.IdentityKey}:{decision.Reason}:{decision.Details}";
            if (!loggedSkipDiagnostics.Add(diagnosticKey))
            {
                return;
            }

            if (buySkipDiagnosticsWritten < MaxBuySkipDiagnostics)
            {
                TradingEngine.WriteLog($"[Buy Skip Diagnostic] {stack.Name}: {TradeBlockReasonFormatter.Format(decision.Reason, decision.Details)}");
                buySkipDiagnosticsWritten++;
            }
            else if (!buySkipDiagnosticsSuppressed)
            {
                TradingEngine.WriteLog($"[Buy Skip Diagnostic] Additional buy-skip diagnostics suppressed after {MaxBuySkipDiagnostics} unique entries.");
                buySkipDiagnosticsSuppressed = true;
            }
        }

        private static void WriteBuyLoopCompletionLog(Dictionary<TradeBlockReason, int> reasons)
        {
            if (reasons.Count == 0)
            {
                TradingEngine.WriteLog("[Buy Loop Complete] No eligible merchant candidates remained.");
                return;
            }

            string summary = string.Join(", ", reasons
                .OrderByDescending(pair => pair.Value)
                .ThenBy(pair => TradeBlockReasonFormatter.ToSummaryKey(pair.Key))
                .Select(pair => $"{TradeBlockReasonFormatter.ToSummaryKey(pair.Key)}={pair.Value}"));
            TradingEngine.WriteLog($"[Buy Loop Complete] No buy candidate passed all checks. Remaining candidate blocks: {summary}");
        }

        private static void WriteBuyActionLogs(TradePlan plan)
        {
            foreach (var buy in plan.Actions.Where(action => action.Kind == PlannedTradeActionKind.Buy))
            {
                TradingEngine.WriteLog($"[Buy Plan] {buy.ItemName}: BUY {buy.Quantity} units | StartPrice={buy.StartPrice}, EndPrice={buy.EndPrice} | RefPrice={buy.ReferencePrice:F1} | Gold=-{buy.Gold}d | Phase={buy.Phase}");
            }
        }

        private static void WriteOptimizationSummary(TradePlan plan)
        {
            var report = plan.ToTransactionReport();
            TradingEngine.WriteLog("=== Planned Optimization Results (before Core execution) ===");
            if (report.SoldItems.Count > 0)
            {
                TradingEngine.WriteLog("Sold Items:");
                foreach (var item in report.SoldItems)
                {
                    TradingEngine.WriteLog($"  - {item.Count}x {item.Name}: Estimated Gold=+{item.Gold}d (Avg={item.Gold / (float)item.Count:F1}d), RefPrice={item.MarketPrice:F1}d");
                }
            }

            if (report.BoughtItems.Count > 0)
            {
                TradingEngine.WriteLog("Bought Items:");
                foreach (var item in report.BoughtItems)
                {
                    TradingEngine.WriteLog($"  - {item.Count}x {item.Name}: Estimated Gold=-{item.Gold}d (Avg={item.Gold / (float)item.Count:F1}d), RefPrice={item.MarketPrice:F1}d");
                }
            }

            if (report.ArbitrageSlaughters.Count > 0)
            {
                TradingEngine.WriteLog("Slaughtered Items:");
                foreach (var slaughter in report.ArbitrageSlaughters)
                {
                    TradingEngine.WriteLog($"  - {slaughter.Amount}x {slaughter.EqElement.Item.Name}");
                }
            }

            if (report.SoldItems.Count == 0 && report.BoughtItems.Count == 0 && report.ArbitrageSlaughters.Count == 0)
            {
                TradingEngine.WriteLog("No trades executed.");
            }

            WritePlanBlockSummary(plan);
            TradingEngine.WriteLog("=================================");
        }

        private static void WritePlanBlockSummary(TradePlan plan)
        {
            if (plan.BlockedCandidates.Count == 0)
            {
                return;
            }

            var reasonGroups = plan.BlockedCandidates
                .GroupBy(trace => trace.Reason)
                .OrderByDescending(group => group.Count())
                .ThenBy(group => TradeBlockReasonFormatter.ToSummaryKey(group.Key))
                .ToList();

            string summary = string.Join(", ", reasonGroups
                .Select(group => $"{TradeBlockReasonFormatter.ToSummaryKey(group.Key)}={group.Count()}"));
            TradingEngine.WriteLog($"[Plan Blocks] Remaining candidate blocks: {summary}");

            foreach (var group in reasonGroups.Take(MaxBuySkipDiagnostics))
            {
                string examples = string.Join("; ", group
                    .Take(3)
                    .Select(trace => $"{trace.Phase}:{trace.ItemName} ({TradeBlockReasonFormatter.Format(trace.Reason, trace.Details)})"));
                TradingEngine.WriteLog($"[Plan Block Example] {examples}");
            }

            if (reasonGroups.Count > MaxBuySkipDiagnostics)
            {
                TradingEngine.WriteLog($"[Plan Block Example] Additional block reason examples suppressed after {MaxBuySkipDiagnostics} groups.");
            }
        }

        private static void IncrementReason(Dictionary<TradeBlockReason, int> reasons, TradeBlockReason reason)
        {
            reasons[reason] = reasons.TryGetValue(reason, out int count) ? count + 1 : 1;
        }

        private static int GetBuyPrice(InventoryLogic? logic, TradeMarketStack stack)
        {
            return logic != null ? logic.GetItemPrice(stack.EquipmentElement, true) : stack.Item.Value;
        }

        private static int GetSellPrice(InventoryLogic? logic, TradeMarketStack stack)
        {
            return logic != null ? logic.GetItemPrice(stack.EquipmentElement, false) : 0;
        }

        // InventoryLogic.GetItemPrice refunds the last transfer when reversing
        // direction. A new visit instead quotes the market at the resulting stock.
        private static bool WouldRebuy(TradePlanningRequest request, TradeMarketSnapshot snapshot,
            TradeSimulationState state, TradeMarketStack stack, out int buy, out string details,
            SimulatedTownMarketData? draft = null, int extra = 0, float released = 0)
        {
            buy = 0;
            details = string.Empty;
            var settings = request.Settings;
            var town = request.TownPrices;
            if (town == null || !TradeCandidatePolicy.CanTradeByMode(stack.Item, settings.FoodTradingMode,
                settings.LivestockTradingMode, settings.MountsTradingMode, settings.CraftingMaterialsTradingMode, true))
                return false;
            var context = request.TradeContext;
            var element = stack.EquipmentElement;
            var next = SimulatedTownMarketData.PreviewTransfer(draft ?? context.Logic.MarketData, element, 1);
            if (next == null) return false;
            buy = next.GetPrice(element, context.Party, false, context.Logic.OtherParty);
            int remaining = state.GetOwnedCount(stack.IdentityKey) - extra - 1;
            float weight = state.StartWeight + state.NetWeightAdded - released - (IsAnimalOrMount(stack.Item) ? 0 : stack.Weight);
            bool nearLimit = state.UsableCapacity > 0 && weight / state.UsableCapacity >= settings.CargoLimitThreshold;
            float reference = request.Signals?.Reference(element, preview: next) ?? stack.BuyReferencePrice;
            int? band = request.Signals?.Market(element, preview: next);
            int? discount = request.Signals == null ? town.GetDiscount(element, next.GetPrice(element, null!, false, null!)) : null;
            float saturation = Saturation(settings, state, stack, remaining, next, reference);
            bool accepted = TradeCandidatePolicy.BuyPrice(buy, reference, settings.Stance, nearLimit,
                settings.BuyPriceThresholdFactor, reference * settings.GoodBuyThreshold, band, discount,
                saturation: saturation) == TradeBlockReason.None;
            if (accepted)
                details = $"remaining={remaining}, reference={reference:F2}d, saturation={saturation:F2}d, " +
                    (band.HasValue ? $"signal={band}" : $"discount={discount}%");
            return accepted;
        }

        private static bool WouldResell(TradePlanningRequest request, TradeMarketSnapshot snapshot,
            TradeSimulationState state, TradeMarketStack stack, int price, out int sale,
            int pendingCount = 0, int pendingGold = 0, float weightAdjustment = 0)
        {
            sale = 0;
            var settings = request.Settings;
            var town = request.TownPrices;
            if (town == null || !TradeCandidatePolicy.CanTradeByMode(stack.Item, settings.FoodTradingMode,
                settings.LivestockTradingMode, settings.MountsTradingMode, settings.CraftingMaterialsTradingMode, false))
                return false;
            var context = request.TradeContext;
            var element = stack.EquipmentElement;
            var next = SimulatedTownMarketData.PreviewTransfer(context.Logic.MarketData, element, -1);
            if (next == null) return false;
            sale = next.GetPrice(element, context.Party, true, context.Logic.OtherParty);
            if (!request.HasPurchaseSignal || element.ItemModifier != null)
                return TradeCandidatePolicy.SellPrice(settings, false, sale, stack.BuyReferencePrice,
                    town.GetPremium(element, next.GetPrice(element, null!, false, null!)));

            // Loot adds no cost or units. Conversions check the combined receipt later.
            var owned = snapshot.PlayerStacks.FirstOrDefault(s => s.IdentityKey == stack.IdentityKey);
            int count = state.GetBoughtCount(stack.IdentityKey) + pendingCount;
            int gold = state.GetBuyGold(stack.IdentityKey) + pendingGold;
            float cost = ProjectedCost(owned?.LedgerCount ?? 0, owned?.PurchasePrice ?? 0, count, gold, price);
            if (request.Signals != null)
            {
                float weight = state.StartWeight + state.NetWeightAdded + weightAdjustment +
                    (IsAnimalOrMount(stack.Item) ? 0 : stack.Weight * (pendingCount + 1));
                bool pressure = state.UsableCapacity > 0 && weight / state.UsableCapacity >= settings.CargoLimitThreshold;
                return VanillaSignals.AuthorizeSale(settings.Stance, VanillaSignals.ProfitBand(cost, sale),
                    request.Signals.Market(element, preview: next), pressure);
            }
            return TradeCandidatePolicy.SellPrice(settings, true, sale, cost, null);
        }

        internal static float ProjectedCost(int ledgerCount, float average, int draftCount, int draftGold, int nextPrice) =>
            (ledgerCount * average + (draftGold + nextPrice)) / (ledgerCount + draftCount + 1);

        private static float Saturation(Settings settings, TradeSimulationState state, TradeMarketStack stack, int owned,
            SimulatedTownMarketData? reverse = null, float? reference = null)
        {
            if (IsAnimalOrMount(stack.Item)) return 0f;
            float cargo = TradeCandidatePolicy.SaturationCost(
                settings.InventorySaturationResistance, owned, stack.Weight, state.UsableCapacity);
            return cargo + (state.MarketPressure?.Cost(stack, owned, reverse, reference) ?? 0f);
        }

        private static bool IsAnimalOrMount(ItemObject item)
        {
            return item.IsAnimal || (item.IsMountable && item.HorseComponent != null);
        }

        internal sealed class SwapBasket
        {
            public List<SwapCandidate> Sales { get; } = new List<SwapCandidate>();
            public float Weight { get; private set; }
            public int Revenue { get; private set; }
            public float Cost { get; private set; }
            public float ProfitDensity { get; private set; } = float.NegativeInfinity;

            internal static bool Fits(float gain, int percent, float cost) =>
                percent > 0 && cost < gain && cost <= gain * percent / 100f;

            public void Add(SwapCandidate sale)
            {
                Sales.Add(sale);
                Weight += sale.Stack.Weight;
                Revenue += sale.SellPrice;
                Cost += sale.OpportunityCost;
                ProfitDensity = Math.Max(ProfitDensity, sale.ProfitDensity);
            }
        }

        internal sealed class SwapCandidate
        {
            public SwapCandidate(TradeMarketStack stack, float profitDensity, int sellPrice, float marketReference,
                float expected, float pressure, int available, int count, SimulatedTownMarketData? draft)
            {
                Available = available;
                Count = count;
                Draft = draft;
                Stack = stack;
                ProfitDensity = profitDensity;
                SellPrice = sellPrice;
                Market = marketReference;
                Expected = expected;
                Pressure = pressure;
                OpportunityCost = Math.Max(0, expected - sellPrice);
            }

            public int Available { get; }
            public int Count { get; }
            public SimulatedTownMarketData? Draft { get; }
            public TradeMarketStack Stack { get; }
            public float ProfitDensity { get; }
            public int SellPrice { get; }
            public float OpportunityCost { get; }
            public float Market { get; }
            public float Expected { get; }
            public float Pressure { get; }
        }

        private sealed class SwapCandidateSet
        {
            public static readonly SwapCandidateSet Empty = new SwapCandidateSet(new List<SwapCandidate>());

            public SwapCandidateSet(IReadOnlyList<SwapCandidate> items)
            {
                Items = items;
            }

            public IReadOnlyList<SwapCandidate> Items { get; }
        }
    }
}
