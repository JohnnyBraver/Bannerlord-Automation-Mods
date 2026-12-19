using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;

namespace SettlementAutomationCore.Transactions
{
    public enum PlayerPricingMode
    {
        PerkBased,
        TooltipOnly
    }

    public sealed class MarketPriceReference
    {
        public double Minimum { get; }
        public double Maximum { get; }
        public string Source { get; }

        internal double GetVerifiedCap(float multiplier)
        {
            // A neutral quote divided by 1.30 and multiplied back can land
            // one floating-point step below the original whole-denar price.
            double cap = Minimum * (double)(decimal)multiplier;
            double nearest = Math.Round(cap);
            return Math.Abs(cap - nearest) <= 1e-14 * Math.Abs(cap) ? nearest : cap;
        }

        internal MarketPriceReference(double minimum, double maximum, string source)
        {
            Minimum = minimum;
            Maximum = maximum;
            Source = source;
        }
    }

    public static class PlayerMarketPricing
    {
        public static MarketPriceReference? GetBuyReference(
            InventoryLogic logic, EquipmentElement element, PlayerPricingMode mode) =>
            GetBuyReference(logic, element, mode, logic.CurrentSettlementComponent);

        internal static MarketPriceReference? GetBuyReference(
            InventoryLogic logic, EquipmentElement element, PlayerPricingMode mode, SettlementComponent? settlement) =>
            GetReference(logic, element, mode, settlement, isSelling: false);

        public static MarketPriceReference? GetSellReference(
            InventoryLogic logic, EquipmentElement element, PlayerPricingMode mode) =>
            GetReference(logic, element, mode, logic.CurrentSettlementComponent, isSelling: true);

        private static MarketPriceReference? GetReference(
            InventoryLogic logic, EquipmentElement element, PlayerPricingMode mode,
            SettlementComponent? settlement, bool isSelling)
        {
            var item = element.Item;
            if (item == null || (item.Type != ItemObject.ItemTypeEnum.Goods &&
                item.Type != ItemObject.ItemTypeEnum.Animal && item.Type != ItemObject.ItemTypeEnum.Horse))
            {
                return null;
            }

            MarketPriceReference? tooltip = null;
            bool showsPercentage = false;
            var town = settlement as Town ?? (settlement as Village)?.TradeBound?.Town;
            if (town != null && Town.AllTowns?.Count > 0)
            {
                float deviation = MarketPriceQueries.GetTownPriceDeviation(town, element);
                showsPercentage = deviation < -0.2f || deviation > 0.3f;
                if (settlement is Village)
                {
                    // Vanilla uses the bound town's stock and demand with the village's own trade penalty.
                    // Read the village's market quote directly, independent of any buyback price.
                    var market = logic.MarketData;
                    if (market != null)
                    {
                        int quote = market.GetPrice(element, MobileParty.MainParty, isSelling, logic.OtherParty);
                        tooltip = FromTooltip(quote, deviation, $"village quote {quote}d, {town.Name}", isSelling);
                    }
                }
                else
                {
                    tooltip = FromTooltip(logic.GetItemPrice(element, !isSelling), deviation, isSelling: isSelling);
                }
            }

            if (tooltip != null && showsPercentage) return tooltip;
            if (mode != PlayerPricingMode.PerkBased || element.ItemModifier != null ||
                global::Helpers.InventoryScreenHelper.GetInventoryItemTypeOfItem(item) !=
                    global::Helpers.InventoryScreenHelper.InventoryItemType.Goods)
            {
                return tooltip;
            }

            return GetVisibleRumor(logic, item, settlement?.Settlement, isSelling) ?? tooltip;
        }

        internal static MarketPriceReference? FromTooltip(
            int quote, float deviation, string? villageSource = null, bool isSelling = false)
        {
            if (quote <= 0 || float.IsNaN(deviation) || float.IsInfinity(deviation) || deviation <= -1f)
            {
                return null;
            }

            // Vanilla rounds buy quotes up and sell quotes down.
            double lowQuote = villageSource != null && !isSelling ? quote - 1.0 : quote;
            double highQuote = isSelling ? quote + 1.0 : quote;
            if (lowQuote <= 0) return null;
            string source = villageSource == null ? "vanilla" : $"{villageSource} bound-town";
            if (deviation >= -0.2f && deviation <= 0.3f)
            {
                return new MarketPriceReference(lowQuote / 1.30, highQuote / 0.80, $"{source} near-average tooltip");
            }

            int shownPercent = TaleWorlds.Library.MathF.Round(TaleWorlds.Library.MathF.Abs(deviation * 100f));
            double shownDeviation = (deviation < 0f ? -shownPercent : shownPercent) / 100.0;
            double lowDeviation = Math.Max(deviation > 0f ? 0.30 : -1.0, shownDeviation - 0.005);
            double highDeviation = Math.Min(deviation < 0f ? -0.20 : double.PositiveInfinity, shownDeviation + 0.005);
            double maximum = lowDeviation <= -1 ? double.PositiveInfinity : highQuote / (1.0 + lowDeviation);
            return new MarketPriceReference(lowQuote / (1.0 + highDeviation), maximum, $"{source} tooltip {shownDeviation:+0%;-0%}");
        }

        internal static MarketPriceReference? Average(IReadOnlyList<MarketPriceReference> references)
        {
            if (references.Count == 0) return null;
            return new MarketPriceReference(references.Average(r => r.Minimum), references.Average(r => r.Maximum),
                $"eligible category market average ({references.Count} observed breeds)");
        }

        private static MarketPriceReference? GetVisibleRumor(
            InventoryLogic logic, ItemObject item, Settlement? settlement, bool isSelling)
        {
            // Vanilla decides which rumors this player has access to, including perk-earned rumors.
            var campaign = Campaign.Current;
            var market = logic.MarketData;
            if (campaign?.GameMode != CampaignGameMode.Campaign || market == null || MobileParty.MainParty == null)
            {
                return null;
            }

            var rumors = campaign.GetCampaignBehavior<ITradeRumorCampaignBehavior>();
            if (rumors == null) return null;

            int localSellQuote = market.GetPrice(item, MobileParty.MainParty, true, logic.OtherParty);
            int localBuyQuote = isSelling ? market.GetPrice(item, MobileParty.MainParty, false, logic.OtherParty) : 0;
            var rumor = rumors.TradeRumors
                .Where(r => r.ItemCategory == item && r.Settlement != settlement &&
                    r.RumorEndTime.RemainingDaysFromNow > 0 &&
                    IsVisibleRumorQuote(r.BuyPrice, r.SellPrice, localBuyQuote, localSellQuote, isSelling))
                .OrderByDescending(r => r.RumorEndTime.RemainingDaysFromNow)
                .FirstOrDefault();
            if (rumor == null) return null;
            int quote = isSelling ? rumor.SellPrice : rumor.BuyPrice;
            string side = isSelling ? "sell" : "buy";
            return new MarketPriceReference(quote, quote,
                $"visible {side} rumor from {rumor.Settlement.Name}, expires in {rumor.RumorEndTime.RemainingDaysFromNow:0.0} days");
        }

        internal static bool IsVisibleRumorQuote(int buy, int sell, int localBuy, int localSell, bool isSelling)
        {
            // The vanilla tooltip displays the buy line in preference to the sell line when both qualify.
            bool showsBuy = buy < 0.9f * localSell;
            return isSelling ? !showsBuy && sell > 0 && sell > 1.1f * localBuy : showsBuy && buy > 0;
        }
    }
}
