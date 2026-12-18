using System;
using System.Linq;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.ViewModelCollection.Inventory;
using TaleWorlds.Core;
using TaleWorlds.Library;
using SettlementAutomationCore;

namespace TradeOptimizer
{
    public static class TradingPatches
    {
        private static SPInventoryVM? _pendingCaravan;
        private static WeakReference<InventoryLogic>? _handledCaravan;

        public static void OnSPInventoryVMConstructed(SPInventoryVM __instance)
        {
            // Settlement planning also constructs simulated VMs. Only queue the
            // caravan belonging to the current live trade screen.
            var logic = __instance.GetInventoryLogic();
            if (logic?.OtherParty?.MobileParty?.IsCaravan == true && logic.IsTrading &&
                !(_handledCaravan != null && _handledCaravan.TryGetTarget(out var handled) && handled == logic))
                _pendingCaravan = __instance;
        }

        [HarmonyPatch(typeof(SPInventoryVM), "OnFinalize")]
        [HarmonyPostfix]
        public static void OnFinalizePostfix(SPInventoryVM __instance)
        {
            if (_pendingCaravan == __instance) _pendingCaravan = null;
        }

        internal static void ClearPendingCaravan()
        {
            _pendingCaravan = null;
            _handledCaravan = null;
        }

        internal static void ProcessPendingCaravan()
        {
            var vm = _pendingCaravan;
            if (vm == null) return;
            _pendingCaravan = null;
            RunScreenTrade(vm, automatic: true);
        }

        public static void ManualTrigger(SPInventoryVM vm)
        {
            if (_pendingCaravan == vm) _pendingCaravan = null;
            RunScreenTrade(vm, automatic: false);
        }

        private static void RunScreenTrade(SPInventoryVM vm, bool automatic)
        {
            string tag = automatic ? "[Caravan Auto]" : "[Manual Trade]";
            TradingEngine.WriteLog($"{tag} Triggered");
            void Skip(string reason)
            {
                TradingEngine.WriteLog($"{tag} Skipped: {reason}");
                if (!automatic) InformationManager.DisplayMessage(new InformationMessage($"[TradeOptimizer] {reason}"));
            }

            try
            {
                var logic = vm.GetInventoryLogic();
                if (logic == null || !logic.IsTrading || MobileParty.MainParty == null ||
                    !(GameStateManager.Current?.ActiveState is TaleWorlds.CampaignSystem.GameState.InventoryState screen) ||
                    screen.InventoryLogic != logic || screen.InventoryMode != global::Helpers.InventoryScreenHelper.InventoryMode.Trade)
                {
                    Skip("Open a settlement or caravan trade screen first.");
                    return;
                }

                bool caravan = logic.OtherParty?.MobileParty?.IsCaravan == true;
                var settlement = caravan ? null : logic.CurrentSettlementComponent?.Settlement;
                if ((!caravan && settlement == null) || (automatic && !caravan))
                {
                    Skip("Unsupported trader.");
                    return;
                }
                var settings = Settings.Instance;
                if (settings == null)
                {
                    Skip("Settings unavailable.");
                    return;
                }
                bool tier1 = PricingService.HasTier1Perks();
                bool tier2 = PricingService.HasTier2Perks();
                TradingEngine.WriteLog($"{tag} trader={logic.OtherParty?.Name}, caravan={caravan}, Tier1={tier1}, Tier2={tier2}, pricing={settings.PricingReference}, stance={settings.Stance}, simulation={settings.SimulationMode}, pendingDebt={logic.TransactionDebt}d");
                if (caravan)
                {
                    _handledCaravan = new WeakReference<InventoryLogic>(logic);
                    var rows = vm.LeftItemListVM;
                    int colored = rows.Count(row => row.ProfitType != 0);
                    int comparisons = rows.Count(row => row.ItemRosterElement.EquipmentElement.Item?.ItemCategory is { } category
                        && logic.GetAveragePriceFactorItemCategory(category) > 0);
                    TradingEngine.WriteLog($"[Caravan] settlement={logic.CurrentSettlementComponent?.Settlement?.Name?.ToString() ?? "none"}, merchantRows={rows.Count}, colored={colored}, categoryAverages={comparisons}, gold={logic.InventoryListener.GetGold()}d");
                    string? block = TradeCandidatePolicy.CaravanDraftBlock(!automatic, settings.ModEnabled,
                        settings.AutoDraftCaravanTrade, logic.GetBoughtItems().Count != 0 || logic.GetSoldItems().Count != 0);
                    if (block != null)
                    {
                        Skip(block);
                        return;
                    }
                    if (settings.PricingReference == PricingReferenceMode.PerkBased)
                        TradingEngine.WriteLog($"[Caravan] Tier 1 cost available={tier1 && settings.CostBasis != CostBasisMode.Never}, live Tier 2 comparison={tier2 && comparisons > 0}");
                }

                float elapsedDays = Campaign.Current.Models.CampaignTimeModel.CampaignStartTime.ElapsedDaysUntilNow;
                if (elapsedDays < settings.InitialSettlementDaysDelay)
                {
                    Skip($"Economy settling period (day {elapsedDays:F1}/{settings.InitialSettlementDaysDelay}).");
                    return;
                }
                if (!TradeCandidatePolicy.AllowsMarket(settlement?.IsVillage == true, caravan, tier1, tier2, settings.PricingReference))
                {
                    Skip("Village and caravan trades require a Trade pricing perk in Perk-Based mode.");
                    return;
                }

                var lockKeys = InventoryLockHelper.GetCurrentLockKeys();
                var sellableItems = vm.RightItemListVM?
                    .Where(item => item?.ItemRosterElement.EquipmentElement.Item != null)
                    .Select(item => new SellableItem(
                        item.ItemRosterElement.EquipmentElement,
                        InventoryLockHelper.IsLocked(item.ItemRosterElement.EquipmentElement, lockKeys) ? 0 : item.ItemCount))
                    .ToList() ?? new System.Collections.Generic.List<SellableItem>();
                var tradeContext = TradeContextFactory.Create(MobileParty.MainParty, settlement, logic, sellableItems);

                int initialGold = Hero.MainHero?.Gold ?? 0;
                var report = TradingEngine.RunOptimization(vm, isSellPhase: true, isBuyPhase: true, tradeContext);
                
                int finalGold = Hero.MainHero?.Gold ?? 0;
                string traderName = logic.OtherParty?.Name?.ToString() ?? "Trader";
                
                TradingEngine.WriteLog($"{tag} {(settings.SimulationMode ? "Preview" : "Draft")} complete: sold={report.SoldItems.Sum(x => x.Count)}, bought={report.BoughtItems.Sum(x => x.Count)}, pendingDebt={logic.TransactionDebt}d");

                // Show TLDR in-game
                PrintTradeReport(finalGold, initialGold, report, traderName);
                
                // Print cargo after the full run so weight is accurate
                bool isSim = Settings.Instance?.SimulationMode ?? false;
                if (report.SoldItems.Count > 0 || report.BoughtItems.Count > 0)
                    PrintCargoStatus(isSim);
                
                // Refresh values on UI
                vm.RefreshValues();
            }
            catch (Exception ex)
            {
                TradingEngine.WriteLog($"{tag} Failed: {ex}");
                InformationManager.DisplayMessage(new InformationMessage($"Trade Optimizer Error: {ex.Message}"));
            }
        }

        public static void PrintTradeReport(int finalGold, int initialGold, TradeTransactionReport report, string traderName)
        {
            bool isSim = Settings.Instance?.SimulationMode ?? false;
            string simPrefix = isSim ? "[Simulation] " : "";

            if (report.SoldItems.Count == 0 && report.BoughtItems.Count == 0)
            {
                string noTradeMsg = $"{simPrefix}Trade Optimizer: Visited {traderName} - No profitable trades found.";
                InformationManager.DisplayMessage(new InformationMessage(noTradeMsg));
                TradingEngine.WriteLog(noTradeMsg);
                return;
            }

            // Determine accuracy level from settings and trade perks
            bool hasTier1 = PricingService.HasTier1Perks();
            bool hasTier2 = PricingService.HasTier2Perks();

            var settings = Settings.Instance;
            bool alwaysGlobal = settings?.PricingReference == PricingReferenceMode.AlwaysGlobal;
            bool exactMode = alwaysGlobal;
            bool estimateMode = hasTier1 || hasTier2;

            // ─── Sales Report ───────────────────────────────────────────────────
            if (report.SoldItems.Count > 0)
            {
                int totalSaleGold = report.SoldItems.Sum(s => s.Gold);
                double totalPremium = report.SoldItems
                    .Where(s => s.MarketPrice > 0)
                    .Sum(s => s.Gold - (s.MarketPrice * s.Count));
                double pctPremium = totalSaleGold > 0 ? (totalPremium / totalSaleGold) * 100 : 0;

                string saleNetText = $"+{totalSaleGold}d";
                string saleHeader;
                if (totalPremium > 0 && (exactMode || estimateMode))
                {
                    string premStr = exactMode
                        ? $"+{(int)Math.Round(pctPremium)}% (+{(int)Math.Round(totalPremium)}d)"
                        : $"~{(int)Math.Round(pctPremium)}% premium";
                    saleHeader = $"{simPrefix}Trade Optimizer @ {traderName} — Sales: {saleNetText} | Premium: {premStr}";
                }
                else
                {
                    saleHeader = $"{simPrefix}Trade Optimizer @ {traderName} — Sales: {saleNetText}";
                }

                InformationManager.DisplayMessage(new InformationMessage(saleHeader, Color.FromUint(0x40FF40FF))); // Green
                TradingEngine.WriteLog(saleHeader);

                string soldLabel = isSim ? "  Would sell: " : "  Sold: ";
                var soldList = report.SoldItems.Select(s => $"{s.Count}x {s.Name} (+{s.Gold}d)");
                string soldMsg = soldLabel + string.Join(", ", soldList);
                InformationManager.DisplayMessage(new InformationMessage(soldMsg));
                TradingEngine.WriteLog("  " + soldMsg.Trim());
            }

            // ─── Purchases Report ────────────────────────────────────────────────
            if (report.BoughtItems.Count > 0)
            {
                int totalBuyGold = report.BoughtItems.Sum(b => b.Gold);
                double totalDiscount = report.BoughtItems
                    .Where(b => b.MarketPrice > 0)
                    .Sum(b => (b.MarketPrice * b.Count) - b.Gold);
                double pctDiscount = totalBuyGold > 0 ? (totalDiscount / totalBuyGold) * 100 : 0;

                string buyNetText = $"-{totalBuyGold}d";
                string buyHeader;
                if (totalDiscount > 0 && (exactMode || estimateMode))
                {
                    string discStr = exactMode
                        ? $"+{(int)Math.Round(pctDiscount)}% (-{(int)Math.Round(totalDiscount)}d saved)"
                        : $"~{(int)Math.Round(pctDiscount)}% discount";
                    buyHeader = $"{simPrefix}Trade Optimizer @ {traderName} — Purchases: {buyNetText} | Discount: {discStr}";
                }
                else
                {
                    buyHeader = $"{simPrefix}Trade Optimizer @ {traderName} — Purchases: {buyNetText}";
                }

                InformationManager.DisplayMessage(new InformationMessage(buyHeader, Color.FromUint(0xFF9900FF))); // Amber
                TradingEngine.WriteLog(buyHeader);

                string buyLabel = isSim ? "  Would buy: " : "  Bought: ";
                var boughtList = report.BoughtItems.Select(b => $"{b.Count}x {b.Name} (-{b.Gold}d)");
                string buyMsg = buyLabel + string.Join(", ", boughtList);
                InformationManager.DisplayMessage(new InformationMessage(buyMsg));
                TradingEngine.WriteLog("  " + buyMsg.Trim());
            }
        }

        /// <summary>
        /// Prints final cargo capacity status. Call this only AFTER all automation phases have
        /// completed so the weight reading reflects the final inventory state.
        /// </summary>
        public static void PrintCargoStatus(bool isSim = false)
        {
            if (TaleWorlds.CampaignSystem.Party.MobileParty.MainParty == null) return;
            float curWeight = GetRosterWeight(TaleWorlds.CampaignSystem.Party.MobileParty.MainParty.ItemRoster);
            float capacity = TaleWorlds.CampaignSystem.Party.MobileParty.MainParty.InventoryCapacity;
            int pct = (int)Math.Round((curWeight / capacity) * 100);
            string cargoLabel = isSim ? "  Current cargo" : "  Cargo";
            string cargoMsg = $"{cargoLabel}: {(int)curWeight} / {(int)capacity} capacity ({pct}%)";
            InformationManager.DisplayMessage(new InformationMessage(cargoMsg));
            TradingEngine.WriteLog("  " + cargoMsg.Trim());
        }

        private static float GetRosterWeight(TaleWorlds.CampaignSystem.Roster.ItemRoster roster)
        {
            if (roster == null) return 0f;
            float weight = 0f;
            for (int i = 0; i < roster.Count; i++)
            {
                var element = roster.GetElementCopyAtIndex(i);
                if (element.EquipmentElement.Item != null)
                {
                    var item = element.EquipmentElement.Item;
                    if (item.IsAnimal || item.IsMountable)
                    {
                        continue;
                    }
                    weight += item.Weight * element.Amount;
                }
            }
            return weight;
        }
    }
}
