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
        private const int MaxBuyLoopIterations = 1000;
        private const int MaxBuySkipDiagnostics = 25;

        public TradePlan CreatePlan(TradePlanningRequest request)
        {

            var plan = new TradePlan();
            var vm = request.InventoryVm;
            var settings = request.Settings;
            var logic = vm.GetInventoryLogic();
            string otherPartyName = logic?.OtherParty?.Name?.ToString() ?? "Unknown";
            TradingEngine.WriteLog($"=== Optimization Run started for: {otherPartyName} (Version: {SubModule.Version}, Simulation Mode: {settings.SimulationMode}) ===");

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
            var estimates = request.RunBuyPhase ? RumorPricing.Capture(logic, snapshot.MerchantStacks) : null;

            if (request.RunSellPhase)
            {
                PlanSellPhase(request, snapshot, state, plan, localExcludedItems, logic);
            }

            if (request.RunBuyPhase)
            {
                PlanBuyPhase(request, snapshot, state, plan, localExcludedItems, logic, estimates!);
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
            InventoryLogic? logic)
        {
            var settings = request.Settings;
            foreach (var stack in snapshot.PlayerStacks)
            {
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
                    || request.PriorRebuys.Any(r => r.Element.Equals(stack.EquipmentElement))
                    || state.GetBoughtCount(stack.IdentityKey) > 0) continue;
                var sellableEntry = request.TradeContext.SellableItems.FirstOrDefault(s => s.Matches(stack.EquipmentElement));
                int maxSellable = (sellableEntry?.AvailableQuantity ?? 0) - state.GetSoldCount(stack.IdentityKey);
                if (maxSellable <= 0)
                {
                    if (!request.InitialSales) TradingEngine.WriteLog($"[Reserve] {stack.Name}: owned={stack.InitialCount}, available=0 (locked or reserved)");
                    continue;
                }

                // RecordSales credits tracked units at the whole transaction's mean
                // sale price. Commit them separately before cheaper units dilute XP.
                bool split = settings.PreserveXp && stack.Mixed;
                if (request.InitialSales && !split) continue;
                if (split) maxSellable = Math.Min(maxSellable, stack.Purchased.GetValueOrDefault());
                bool profitOnly = request.TradeContext.SellPricesAreStatic && stack.BuyReferencePrice <= 0;
                if (profitOnly)
                {
                    // No market signal for the tail. Liquidate and surplus rules
                    // must not inherit the profitable color of the purchased units.
                    maxSellable = Math.Min(maxSellable, stack.Purchased.GetValueOrDefault());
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

                    bool forceLootSale = isLoot && settings.LootHandling == LootHandlingMode.Liquidate;
                    // RecordSales consumes tracked units first, even in an unsplit draft.
                    bool useCost = stack.UsesCostAt(sold);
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

                        bool surplusSale = surplusFood && stack.InitialCount - sold > settings.FoodStockLimit
                            && TradeCandidatePolicy.PassesSellPriceThreshold(currentPrice, marketReference, settings.FoodSurplusThreshold);
                        shouldSell = surplusSale || (bandSale
                            ? VanillaSignals.AuthorizeSale(settings.Stance, profitBand, marketBand, pressure)
                            : TradeCandidatePolicy.SellPrice(settings, useCost, currentPrice, baseReferencePrice, premium));
                        if (bandSale && (sold == 0 || !shouldSell))
                            TradingEngine.WriteLog($"[Sale signals] {stack.Name}: quote={currentPrice}d, profit={profitBand}, market={marketBand}, cargoPressure={pressure}, surplus={surplusSale}, eligible={shouldSell}");
                        if (split && currentPrice < stack.PurchasePrice) shouldSell = false;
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
                        WouldRebuy(request, snapshot, state, stack, out int reverseBuy))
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
                            saturation: Saturation(settings, state, stack, state.GetOwnedCount(snapshot, stack.IdentityKey))) == TradeBlockReason.None;
                        // Aggressive only breaks a tie after ordinary sale checks pass.
                        // Recheck each unit because the price and tracked remainder change.
                        if (isBuyCandidate && !TradeCandidatePolicy.PrioritizeProfitableSale(
                            settings.Stance, stack.Purchased, sold, stack.PurchasePrice, currentPrice))
                        {
                            if (settings.Stance == TradingStance.Selective ||
                                (settings.Stance == TradingStance.Aggressive && stack.Purchased > sold &&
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
                    state.RecordSold(stack.IdentityKey, 1);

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
                logic == null || sale.BuyReferencePrice <= 0 || price <= sale.PurchasePrice) return false;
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
                        int owned = state.GetOwnedCount(snapshot, buy.IdentityKey) + count;
                        float fundingReference = request.TownSignals?.Reference(buy.EquipmentElement) ?? buy.BuyReferencePrice;
                        float margin = fundingReference - quote - Saturation(settings, state, buy, owned);
                        float overpay = Math.Max(0, -margin);
                        if (quote <= 0 || !CanFundSale(premium, loss + overpay, settings.SwapOpportunityCostPercent)) continue;
                        var prior = request.PriorRebuys.FirstOrDefault(r => r.Element.Equals(buy.EquipmentElement));
                        var input = new TradeBuyCandidateInput
                        {
                            FundingSale = true, InitialMerchantCount = buy.InitialCount,
                            BoughtSoFar = state.GetBoughtCount(buy.IdentityKey) + count,
                            PriorRebuyCount = prior?.Quantity ?? 0,
                            EnforceCargoLimit = request.TradeContext.EnforceCargoLimit,
                            FreeCargo = free, ItemWeight = buy.Weight,
                            PurchaseLimitScope = settings.PurchaseLimitScope,
                            CurrentlyOwned = owned,
                            VisitSpentSoFar = state.GetBuyGold(buy.IdentityKey) + (prior?.Cost ?? 0)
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
            var loggedSwapBlocks = new HashSet<string>(StringComparer.Ordinal);
            int buySkipDiagnosticsWritten = 0;
            bool buySkipDiagnosticsSuppressed = false;
            int buyLoopIterations = 0;
            bool marginSwappingEnabled = settings.EnableMarginSwapping;
            var rebuys = request.PriorRebuys.ToDictionary(r => TradingEngine.GetTradeIdentityKey(r.Element));
            float largestCargoItem = marginSwappingEnabled && request.TradeContext.EnforceCargoLimit
                ? snapshot.MerchantStacks.Where(s => !IsAnimalOrMount(s.Item)).Select(s => s.Weight).DefaultIfEmpty().Max()
                : 0f;

            while (true)
            {
                buyLoopIterations++;
                if (buyLoopIterations > MaxBuyLoopIterations)
                {
                    TradingEngine.WriteLog($"[Buy Loop Guard] Stopped buy optimization after {MaxBuyLoopIterations} iterations to keep town-entry automation responsive.");
                    break;
                }

                SwapCandidateSet swapCandidates = largestCargoItem > 0 && largestCargoItem > request.TradeContext.CargoCapacityBalance - state.NetWeightAdded
                    ? FindWorstOwnedSwapCandidates(request, snapshot, state, logic, localExcludedItems)
                    : SwapCandidateSet.Empty;

                TradeMarketStack? bestItem = null;
                TradeBuyCandidateDecision? bestDecision = null;
                float bestProfitDensity = -1f;
                float bestRank = float.NegativeInfinity;
                SwapCandidate? bestSwapCandidate = null;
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

                    rebuys.TryGetValue(stack.IdentityKey, out var rebuy);
                    int boughtSoFar = state.GetBoughtCount(stack.IdentityKey);
                    int currentPrice = GetBuyPrice(logic, stack);
                    float avgPrice = categoryAllowed && request.TownSignals != null
                        ? request.TownSignals.Reference(stack.EquipmentElement)
                        : snapshot.GetBuyReferencePrice(stack.IdentityKey);
                    int currentlyOwned = state.GetOwnedCount(snapshot, stack.IdentityKey);
                    float saturation = Saturation(settings, state, stack, currentlyOwned);
                    float unitProfit = avgPrice - currentPrice - saturation;
                    float itemWeightDivisor = stack.Weight > 0.01f ? stack.Weight : 0.01f;
                    float profitDensity = unitProfit / itemWeightDivisor;
                    bool isAnimalOrMount = IsAnimalOrMount(stack.Item);
                    float fullness = state.CargoFullness;
                    float freeCargo = request.TradeContext.CargoCapacityBalance - state.NetWeightAdded;

                    var selectedSwap = SelectSwapCandidateFor(
                        stack,
                        swapCandidates,
                        stack.Weight - freeCargo, currentPrice - state.CurrentBalance, unitProfit, settings.SwapOpportunityCostPercent);
                    var input = new TradeBuyCandidateInput
                    {
                        CategoryAllowed = categoryAllowed,
                        InitialMerchantCount = stack.InitialCount,
                        BoughtSoFar = boughtSoFar,
                        PriorRebuyCount = rebuy?.Quantity ?? 0,
                        IsAnimalOrMount = isAnimalOrMount,
                        AnimalsBoughtSoFar = state.TotalAnimalsBoughtInSim,
                        RemainingAnimalSlots = request.TradeContext.FreeAnimalSlots,
                        EnforceCargoLimit = request.TradeContext.EnforceCargoLimit,
                        FreeCargo = freeCargo,
                        ItemWeight = stack.Weight,
                        MarginSwappingEnabled = marginSwappingEnabled,
                        SwapCandidateAvailable = selectedSwap != null,
                        SwapSellPrice = selectedSwap?.SellPrice ?? 0,
                        SwapFreedCargo = selectedSwap?.Stack.Weight ?? 0f,
                        SwapProfitDensity = selectedSwap?.ProfitDensity ?? float.MaxValue,
                        ProfitDensity = profitDensity,
                        SaturationCost = saturation,
                        Stance = settings.Stance,
                        CargoFullness = fullness,
                        CargoLimitThreshold = settings.CargoLimitThreshold,
                        GoodBuyLimit = avgPrice * settings.GoodBuyThreshold,
                        PurchaseLimitScope = settings.PurchaseLimitScope,
                        CurrentlyOwned = currentlyOwned,
                        VisitSpentSoFar = state.GetBuyGold(stack.IdentityKey) + (rebuy?.Cost ?? 0),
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

                    var decision = TradeBuyCandidateEvaluator.Evaluate(input);
                    if (decision.Accepted && WouldResell(request, snapshot, state, stack, currentPrice, out int reverseSell,
                        weightAdjustment: decision.RequiresSwap ? -selectedSwap!.Stack.Weight : 0))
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
                            var alternative = freeCargo >= stack.Weight ? null : selectedSwap ?? swapCandidates.Items.FirstOrDefault(c =>
                                c.Stack.Item != stack.Item && c.Stack.Weight >= stack.Weight - freeCargo &&
                                c.SellPrice >= currentPrice - state.CurrentBalance);
                            LogSwap(request, snapshot, state, stack, currentPrice, alternative, decision.Reason.ToString());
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
                    ExecuteSwapSell(request, snapshot, state, plan, logic, localExcludedItems, bestItem, bestSwapCandidate, bestProfitDensity);
                }

                ExecuteBuy(request, snapshot, state, plan, logic, bestItem, buyPrice, bestProfitDensity, bestDecision.RequiresSwap ? TradePlanPhase.MarginSwap : TradePlanPhase.DirectBuy);
            }

            WriteBuyActionLogs(plan);
        }

        // Values are recorded before either transfer. A plan is not a confirmation.
        private static void LogSwap(TradePlanningRequest request, TradeMarketSnapshot snapshot,
            TradeSimulationState state, TradeMarketStack buy, int quote, SwapCandidate? candidate, string result)
        {
            var settings = request.Settings;
            int owned = state.GetOwnedCount(snapshot, buy.IdentityKey);
            var opening = snapshot.PlayerStacks.FirstOrDefault(s => s.IdentityKey == buy.IdentityKey);
            float pressure = Saturation(settings, state, buy, owned);
            float reference = request.TownSignals?.Reference(buy.EquipmentElement) ?? buy.BuyReferencePrice;
            float gain = reference - quote - pressure;
            float allowed = Math.Max(0, gain) * settings.SwapOpportunityCostPercent / 100f;
            string details = $"[Swap Evaluation] {result} | capacity={state.UsableCapacity:F1}, resistance={settings.InventorySaturationResistance}, premium={settings.ExpectedFutureSalePremiumPercent}%, limit={settings.SwapOpportunityCostPercent}% | " +
                $"buy={buy.Name}, owned={owned}, weight={buy.Weight:F2}, quote={quote}, market={reference:F4}, saturation={pressure:F4}, gain={gain:F4}, maxCost={allowed:F4}";
            if (opening != null)
                details += $", openingTracked={opening.Purchased?.ToString() ?? "unknown"}, openingAverage={opening.PurchasePrice:F4}";
            if (candidate != null)
            {
                var sell = candidate.Stack;
                int sold = state.GetSoldCount(sell.IdentityKey) + state.GetExtraSoldCount(sell.IdentityKey);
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
                details += $" | sell={sell.Name}, owned={state.GetOwnedCount(snapshot, sell.IdentityKey)}, weight={sell.Weight:F2}, tracked={tracked?.ToString() ?? "unknown"}, average={sell.PurchasePrice:F4}, offer={candidate.SellPrice}, market={candidate.Market:F4}, expected={candidate.Expected:F4}, {targets}, saturation={candidate.Pressure:F4}, forgone={candidate.OpportunityCost:F4}";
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
            TradeMarketStack targetBuy,
            SwapCandidate swapCandidate,
            float buyProfitDensity)
        {
            var swapStack = swapCandidate.Stack;
            int swapPrice = GetSellPrice(logic, swapStack);
            ApplyTransfer(request, logic, swapStack.ItemVm, swapStack.EquipmentElement, quantity: 1, isBuy: false);

            state.CurrentBalance += swapPrice;
            state.CurrentMerchantGold -= swapPrice;
            state.NetWeightAdded -= swapStack.Weight;

            state.RecordExtraSold(swapStack.IdentityKey, 1);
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

            TradingEngine.WriteLog($"[Margin Swap] Plan to sell 1x {swapStack.Name} (Future Profit Density: {swapCandidate.ProfitDensity:F1}, Price={swapPrice}, forgone={swapCandidate.OpportunityCost:F2}d, limit={request.Settings.SwapOpportunityCostPercent}%) to buy {targetBuy.Name} (Buy Profit Density: {buyProfitDensity:F1})");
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

        private static SwapCandidateSet FindWorstOwnedSwapCandidates(
            TradePlanningRequest request,
            TradeMarketSnapshot snapshot,
            TradeSimulationState state,
            InventoryLogic? logic, ISet<string> excluded)
        {
            var candidates = new List<SwapCandidate>();

            foreach (var ownStack in snapshot.PlayerStacks)
            {
                if (!request.Automatic && excluded.Contains(ownStack.IdentityKey)) continue;
                if (!TradeCandidatePolicy.CanTradeByMode(
                        ownStack.Item,
                        request.Settings.FoodTradingMode,
                        request.Settings.LivestockTradingMode,
                        request.Settings.MountsTradingMode,
                        request.Settings.CraftingMaterialsTradingMode,
                        isBuy: false))
                {
                    continue;
                }

                // A mount does not free ordinary cargo. Never churn a purchase or
                // bypass a mixed stack's separate sale and food protections.
                if (request.PriorRebuys.Any(r => r.Element.Equals(ownStack.EquipmentElement))
                    || IsAnimalOrMount(ownStack.Item) || ownStack.Weight <= 0
                    || state.GetBoughtCount(ownStack.IdentityKey) > 0
                    || (ownStack.Mixed && request.Settings.PreserveXp)
                    || (ownStack.Item.IsFood && request.Settings.SellSurplusFood
                        && ownStack.InitialCount - state.GetSoldCount(ownStack.IdentityKey)
                           - state.GetExtraSoldCount(ownStack.IdentityKey) <= request.Settings.FoodStockLimit))
                    continue;

                var sellableEntry = request.TradeContext.SellableItems.FirstOrDefault(s => s.Matches(ownStack.EquipmentElement));
                int maxSellable = (sellableEntry?.AvailableQuantity ?? 0)
                    - state.GetSoldCount(ownStack.IdentityKey)
                    - state.GetExtraSoldCount(ownStack.IdentityKey);
                if (maxSellable <= 0)
                {
                    continue;
                }

                int ownSellPrice = GetSellPrice(logic, ownStack);
                if (ownSellPrice <= 0 || state.CurrentMerchantGold < ownSellPrice)
                {
                    continue;
                }

                if (request.Signals != null && ownStack.UsesCostAt(state.GetSoldCount(ownStack.IdentityKey)
                    + state.GetExtraSoldCount(ownStack.IdentityKey)))
                {
                    if (VanillaSignals.ProfitBand(ownStack.PurchasePrice, ownSellPrice) <= 0) continue;
                }
                else if (ownSellPrice < ownStack.PurchasePrice) continue;
                if (WouldRebuy(request, snapshot, state, ownStack, out _)) continue;
                if (request.Settings.SellSurplusFood && ownStack.Item.IsFood
                    && ownStack.Purchased == 0 && ownSellPrice < ownStack.SellReferencePrice * request.Settings.FoodSurplusThreshold)
                    continue;
                float ownAvgPrice = request.TownSignals?.Reference(ownStack.EquipmentElement)
                    ?? PricingService.GetReferencePrice(logic, ownStack.EquipmentElement, null, 0, true);
                if (ownAvgPrice <= 0f)
                    continue;
                float ownWeightDivisor = ownStack.Weight > 0.01f ? ownStack.Weight : 0.01f;
                // Prefer releasing concentrated cargo, but keep the monetary
                // opportunity-cost limit based on expected resale before pressure.
                int remaining = state.GetOwnedCount(snapshot, ownStack.IdentityKey) - 1;
                float pressure = Saturation(request.Settings, state, ownStack, remaining);
                float expected = TradeCandidatePolicy.ExpectedSale(ownAvgPrice, request.Settings.ExpectedFutureSalePremiumPercent);
                float ownFutureProfitDensity = (expected - ownSellPrice - pressure) / ownWeightDivisor;
                candidates.Add(new SwapCandidate(ownStack, ownFutureProfitDensity, ownSellPrice, ownAvgPrice, expected, pressure));
            }

            return new SwapCandidateSet(candidates
                .OrderBy(candidate => candidate.ProfitDensity)
                .ToList());
        }

        private static SwapCandidate? SelectSwapCandidateFor(
            TradeMarketStack buyStack,
            SwapCandidateSet candidates,
            float requiredCargo, int goldShortfall, float expectedGain, int maxCostPercent)
        {
            if (maxCostPercent <= 0 || expectedGain <= 0 || requiredCargo <= 0 || IsAnimalOrMount(buyStack.Item)) return null;
            float maxCost = expectedGain * maxCostPercent / 100f;
            return candidates.Items.FirstOrDefault(candidate =>
                candidate.Stack.Item != buyStack.Item
                && candidate.Stack.Weight >= requiredCargo
                && candidate.SellPrice >= goldShortfall
                && candidate.OpportunityCost <= maxCost
                && candidate.OpportunityCost < expectedGain);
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
            TradeSimulationState state, TradeMarketStack stack, out int buy)
        {
            buy = 0;
            var settings = request.Settings;
            var town = request.TownPrices;
            if (town == null || !TradeCandidatePolicy.CanTradeByMode(stack.Item, settings.FoodTradingMode,
                settings.LivestockTradingMode, settings.MountsTradingMode, settings.CraftingMaterialsTradingMode, true))
                return false;
            var context = request.TradeContext;
            var element = stack.EquipmentElement;
            var next = SimulatedTownMarketData.PreviewTransfer(context.Logic.MarketData, element, 1);
            if (next == null) return false;
            buy = next.GetPrice(element, context.Party, false, context.Logic.OtherParty);
            int remaining = state.GetOwnedCount(snapshot, stack.IdentityKey) - 1;
            float weight = state.StartWeight + state.NetWeightAdded - (IsAnimalOrMount(stack.Item) ? 0 : stack.Weight);
            bool nearLimit = state.UsableCapacity > 0 && weight / state.UsableCapacity >= settings.CargoLimitThreshold;
            float reference = request.Signals?.Reference(element, preview: next) ?? stack.BuyReferencePrice;
            return TradeCandidatePolicy.BuyPrice(buy, reference, settings.Stance, nearLimit,
                settings.BuyPriceThresholdFactor, reference * settings.GoodBuyThreshold,
                request.Signals?.Market(element, preview: next),
                request.Signals == null ? town.GetDiscount(element, next.GetPrice(element, null!, false, null!)) : null,
                saturation: Saturation(settings, state, stack, remaining)) == TradeBlockReason.None;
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

            // Loot adds no cost or units to the weighted ledger. Include the
            // staged conversion, which shares this purchase's final receipt.
            var owned = snapshot.PlayerStacks.FirstOrDefault(s => s.IdentityKey == stack.IdentityKey);
            var conversion = request.PriorRebuys.FirstOrDefault(q => q.Element.Equals(element));
            int count = state.GetBoughtCount(stack.IdentityKey) + pendingCount + (conversion?.Quantity ?? 0);
            int gold = state.GetBuyGold(stack.IdentityKey) + pendingGold + (conversion?.Cost ?? 0);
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

        private static float Saturation(Settings settings, TradeSimulationState state, TradeMarketStack stack, int owned) =>
            IsAnimalOrMount(stack.Item) ? 0f : TradeCandidatePolicy.SaturationCost(
                settings.InventorySaturationResistance, owned, stack.Weight, state.UsableCapacity);

        private static bool IsAnimalOrMount(ItemObject item)
        {
            return item.IsAnimal || (item.IsMountable && item.HorseComponent != null);
        }

        private sealed class SwapCandidate
        {
            public SwapCandidate(TradeMarketStack stack, float profitDensity, int sellPrice, float marketReference,
                float expected, float pressure)
            {
                Stack = stack;
                ProfitDensity = profitDensity;
                SellPrice = sellPrice;
                Market = marketReference;
                Expected = expected;
                Pressure = pressure;
                OpportunityCost = Math.Max(0, expected - sellPrice);
            }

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
