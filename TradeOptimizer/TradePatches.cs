using System;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.ViewModelCollection.Inventory;
using TaleWorlds.Core;
using TaleWorlds.Library;
using SettlementAutomationCore;

namespace TradeOptimizer
{
    internal static class TradingPatches
    {
        internal static void ManualTrigger(SPInventoryVM vm)
        {
            const string tag = "[Manual Trade]";
            TradingEngine.WriteLog($"{tag} Triggered");
            void Skip(string reason)
            {
                TradingEngine.WriteLog($"{tag} Skipped: {reason}");
                InformationManager.DisplayMessage(new InformationMessage($"[TradeOptimizer] {reason}"));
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
                if (!caravan && settlement == null)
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
                TradingEngine.WriteLog($"{tag} trader={logic.OtherParty?.Name}, caravan={caravan}, Tier1={tier1}, Tier2={tier2}, access={settings.InformationAccessDropdown.SelectedValue}, stance={settings.Stance}, simulation={settings.SimulationMode}, pendingDebt={logic.TransactionDebt}d");
                if (caravan)
                {
                    var rows = vm.LeftItemListVM;
                    int colored = rows.Count(row => row.ProfitType != 0);
                    int comparisons = rows.Count(row => row.ItemRosterElement.EquipmentElement.Item?.ItemCategory is { } category
                        && logic.GetAveragePriceFactorItemCategory(category) > 0);
                    TradingEngine.WriteLog($"[Caravan] settlement={logic.CurrentSettlementComponent?.Settlement?.Name?.ToString() ?? "none"}, merchantRows={rows.Count}, colored={colored}, categoryAverages={comparisons}, gold={logic.InventoryListener.GetGold()}d");
                    TradingEngine.WriteLog($"[Caravan] Tier 1 cost available={tier1}, live Tier 2 comparison={tier2 && comparisons > 0}");
                }

                float elapsedDays = Campaign.Current.Models.CampaignTimeModel.CampaignStartTime.ElapsedDaysUntilNow;
                if (elapsedDays < settings.InitialSettlementDaysDelay)
                {
                    Skip($"Economy settling period (day {elapsedDays:F1}/{settings.InitialSettlementDaysDelay}).");
                    return;
                }
                if (!TradeCandidatePolicy.AllowsMarket(settlement?.IsVillage == true, caravan, tier1, tier2))
                {
                    Skip("Village and caravan trades require a Trade pricing perk with Vanilla Progression.");
                    return;
                }

                var sellableItems = SettlementAutomationCore.SubModule.GetDraftSellableItems(
                    settlement, logic.GetElementsInRoster(InventoryLogic.InventorySide.PlayerInventory));
                var tradeContext = TradeContextFactory.Create(MobileParty.MainParty, settlement, logic, sellableItems);

                var plan = TradingEngine.PlanOptimization(vm, isSellPhase: true, isBuyPhase: true, tradeContext);
                var report = plan.ToTransactionReport();
                string traderName = logic.OtherParty?.Name?.ToString() ?? "Trader";
                
                TradingEngine.WriteLog($"{tag} {(settings.SimulationMode ? "Preview" : "Draft")} complete: sold={report.SoldItems.Sum(x => x.Count)}, bought={report.BoughtItems.Sum(x => x.Count)}, pendingDebt={logic.TransactionDebt}d");

                PrintTradeReport(report, traderName);
                if (!settings.SimulationMode && plan.ManualSplitItems.Count > 0)
                {
                    string message = $"Preserve XP stopped at the purchased units of {string.Join(", ", plan.ManualSplitItems)}. To review the remainder, confirm this draft and reopen trade.";
                    InformationManager.DisplayMessage(new InformationMessage(message));
                    TradingEngine.WriteLog($"{tag} {message}");
                }

                // The player roster still reflects the unconfirmed draft's starting weight.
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

        private static void PrintTradeReport(TradeTransactionReport report, string traderName)
        {
            bool isSim = Settings.Instance?.SimulationMode ?? false;
            string simPrefix = isSim ? "[Simulation] " : "[Draft] ";

            if (report.SoldItems.Count == 0 && report.BoughtItems.Count == 0)
            {
                string noTradeMsg = $"{simPrefix}Trade Optimizer: No eligible trades in this pass at {traderName}.";
                InformationManager.DisplayMessage(new InformationMessage(noTradeMsg));
                TradingEngine.WriteLog(noTradeMsg);
                return;
            }

            // Determine accuracy level from settings and trade perks
            bool hasTier1 = PricingService.HasTier1Perks();
            bool hasTier2 = PricingService.HasTier2Perks();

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
                if (totalPremium > 0 && estimateMode)
                {
                    string premStr = $"~{(int)Math.Round(pctPremium)}% premium";
                    saleHeader = $"{simPrefix}Trade Optimizer @ {traderName} — Sales: {saleNetText} | Premium: {premStr}";
                }
                else
                {
                    saleHeader = $"{simPrefix}Trade Optimizer @ {traderName} — Sales: {saleNetText}";
                }

                InformationManager.DisplayMessage(new InformationMessage(saleHeader, Color.FromUint(0x40FF40FF))); // Green
                TradingEngine.WriteLog(saleHeader);

                string soldLabel = isSim ? "  Would sell: " : "  Sell: ";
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
                if (totalDiscount > 0 && estimateMode)
                {
                    string discStr = $"~{(int)Math.Round(pctDiscount)}% discount";
                    buyHeader = $"{simPrefix}Trade Optimizer @ {traderName} — Purchases: {buyNetText} | Discount: {discStr}";
                }
                else
                {
                    buyHeader = $"{simPrefix}Trade Optimizer @ {traderName} — Purchases: {buyNetText}";
                }

                InformationManager.DisplayMessage(new InformationMessage(buyHeader, Color.FromUint(0xFF9900FF))); // Amber
                TradingEngine.WriteLog(buyHeader);

                string buyLabel = isSim ? "  Would buy: " : "  Buy: ";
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
        private static void PrintCargoStatus(bool isSim = false)
        {
            if (TaleWorlds.CampaignSystem.Party.MobileParty.MainParty == null) return;
            float curWeight = GetRosterWeight(TaleWorlds.CampaignSystem.Party.MobileParty.MainParty.ItemRoster);
            float capacity = TaleWorlds.CampaignSystem.Party.MobileParty.MainParty.InventoryCapacity;
            int pct = (int)Math.Round((curWeight / capacity) * 100);
            string cargoLabel = isSim ? "  Current cargo" : "  Cargo before confirmation";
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
