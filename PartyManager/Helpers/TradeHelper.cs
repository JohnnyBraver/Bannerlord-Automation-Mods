using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.ObjectSystem;
using SettlementAutomationCore;

namespace PartyManager.Helpers
{
    public static class TradeHelper
    {
        private class RosterElementInfo
        {
            public EquipmentElement EqElement { get; }
            public int Amount { get; }
            public int Price { get; }
            public RosterElementInfo(EquipmentElement eqElement, int amount, int price)
            {
                EqElement = eqElement;
                Amount = amount;
                Price = price;
            }
        }

        public static TradeProposal AnalyzeHerdingCleanup(
            TradeContext context,
            Settings settings)
        {
            var actions = new List<TradeAction>();
            if (context == null || context.Party == null || settings == null || !settings.PreventHerdingPenalty)
            {
                return new TradeProposal(actions);
            }

            var party = context.Party;

            AnimalCalculator.CalculatePartyAnimals(party, out int infantry, out int cavalry, out int riding, out int pack, out int livestock,
                out var ridingItems, out var packItems, out var livestockItems);

            int freePartySlots = Math.Max(0, party.Party.PartySizeLimit - party.MemberRoster.TotalManCount);
            var ridingMode = settings.SellRidingMountsSetting;
            int excessRiding = PartyLogisticsPlanner.CalculateProcessableRidingMounts(
                riding,
                infantry,
                freePartySlots,
                ridingMode,
                settings.PreserveRidingMountsForFootReserve);

            int herdSize = pack + livestock + Math.Max(0, riding - infantry);
            int partySize = infantry + cavalry;
            int herdingExcess = Math.Max(0, herdSize - partySize);

            // 1. Process Riding Mounts that we explicitly want to sell under settings
            int soldRiding = 0;
            if (excessRiding > 0)
            {
                foreach (var el in ridingItems)
                {
                    if (excessRiding <= 0) break;
                    int available = GetSellableQuantity(el, context);
                    int toSell = Math.Min(excessRiding, available);
                    if (toSell <= 0) continue;
                    actions.Add(new TradeAction(el.EquipmentElement, toSell, TradeActionType.Sell));
                    soldRiding += toSell;
                    excessRiding -= toSell;
                }
            }

            // Calculate how much herding excess is reduced by the sold riding mounts
            int currentHerdedRiding = Math.Max(0, riding - infantry);
            int newHerdedRiding = Math.Max(0, (riding - soldRiding) - infantry);
            int herdingReductionFromRiding = currentHerdedRiding - newHerdedRiding;
            int remainingHerdingExcess = Math.Max(0, herdingExcess - herdingReductionFromRiding);

            // 2. Process Livestock first for the remaining herding excess
            if (remainingHerdingExcess > 0)
            {
                foreach (var el in livestockItems)
                {
                    if (remainingHerdingExcess <= 0) break;
                    int available = GetSellableQuantity(el, context);
                    int toProcess = Math.Min(remainingHerdingExcess, available);
                    if (toProcess <= 0) continue;
                    actions.Add(new TradeAction(el.EquipmentElement, toProcess, TradeActionType.Sell));
                    remainingHerdingExcess -= toProcess;
                }
            }

            // 3. Process Pack Animals for the remaining herding excess
            if (remainingHerdingExcess > 0)
            {
                foreach (var el in packItems)
                {
                    if (remainingHerdingExcess <= 0) break;
                    int available = GetSellableQuantity(el, context);
                    int toProcess = Math.Min(remainingHerdingExcess, available);
                    if (toProcess <= 0) continue;
                    actions.Add(new TradeAction(el.EquipmentElement, toProcess, TradeActionType.Sell));
                    remainingHerdingExcess -= toProcess;
                }
            }

            return new TradeProposal(actions);
        }

        private static int GetSellableQuantity(ItemRosterElementInfo element, TradeContext context)
        {
            var sellable = context.SellableItems.FirstOrDefault(item => item.Matches(element.EquipmentElement));
            return Math.Min(element.Amount, sellable?.AvailableQuantity ?? 0);
        }

        public static void SubmitAutomationRequests(MobileParty party, Settings settings)
        {
            if (settings == null || party == null || Hero.MainHero == null) return;

            int partySize = party.MemberRoster.TotalManCount;
            if (partySize <= 0) return;

            AnimalCalculator.CalculatePartyAnimals(party, out int infantry, out _, out int riding, out _, out _, out _, out _, out _);
            var options = PartyNeedsOptions.FromSettings(settings);
            var upgradeMode = options.UpgradeMountPurchaseMode;
            var saleableMounts = options.AutoBuyMounts || upgradeMode != UpgradeMountPurchaseMode.Never
                ? MBObjectManager.Instance.GetObjectTypeList<ItemObject>()
                    .Where(item => item != null && IsRidingMount(item) && !item.NotMerchandise && !item.IsUniqueItem)
                    .ToList()
                : new List<ItemObject>();
            int? lowestOrdinaryMountTier = saleableMounts
                .Where(item => string.Equals(item.ItemCategory?.StringId, "horse", StringComparison.OrdinalIgnoreCase))
                .Select(item => (int?)item.Tier)
                .Min();
            var snapshot = new PartyNeedsSnapshot(
                partySize, infantry, riding, GetKnownFoodItems().Select(item => item.StringId),
                lowestOrdinaryMountTier, GetUpgradeMountNeeds(party, upgradeMode, saleableMounts));

            var requests = PartyNeedsPlanner.BuildRequests(snapshot, options);
            foreach (var request in requests)
            {
                AutomationRegistry.RegisterRequest(request);
            }
        }

        private static bool IsRidingMount(ItemObject item) =>
            item.IsMountable && item.HorseComponent != null && !item.HorseComponent.IsPackAnimal;

        private static IReadOnlyList<UpgradeMountNeed> GetUpgradeMountNeeds(
            MobileParty party, UpgradeMountPurchaseMode mode, IReadOnlyList<ItemObject> saleableMounts)
        {
            if (mode == UpgradeMountPurchaseMode.Never) return Array.Empty<UpgradeMountNeed>();

            var mountCategories = new HashSet<ItemCategory>(saleableMounts.Select(item => item.ItemCategory));
            var targets = new Dictionary<ItemCategory, int>();
            for (int i = 0; i < party.MemberRoster.Count; i++)
            {
                var element = party.MemberRoster.GetElementCopyAtIndex(i);
                var troop = element.Character;
                if (troop == null || troop.IsHero || element.Number <= 0) continue;

                var category = GetNextUpgradeMountCategory(troop, mode, mountCategories);
                if (category == null) continue;
                targets.TryGetValue(category, out int target);
                targets[category] = target + element.Number;
            }

            var heldByCategory = new Dictionary<ItemCategory, int>();
            for (int i = 0; i < party.ItemRoster.Count; i++)
            {
                var element = party.ItemRoster.GetElementCopyAtIndex(i);
                var item = element.EquipmentElement.Item;
                if (item == null || !IsRidingMount(item) || item.ItemCategory == null || !targets.ContainsKey(item.ItemCategory)) continue;

                heldByCategory.TryGetValue(item.ItemCategory, out int held);
                heldByCategory[item.ItemCategory] = held + element.Amount;
            }

            return targets.OrderBy(pair => pair.Key.StringId, StringComparer.Ordinal)
                .Select(pair => new UpgradeMountNeed(pair.Key.StringId, pair.Value,
                    heldByCategory.TryGetValue(pair.Key, out int held) ? held : 0))
                .ToList();
        }

        internal static ItemCategory? GetNextUpgradeMountCategory(
            CharacterObject troop, UpgradeMountPurchaseMode mode, HashSet<ItemCategory> mountCategories)
        {
            bool mountedOnly = mode == UpgradeMountPurchaseMode.CurrentMountedTroops ||
                mode == UpgradeMountPurchaseMode.CavalryToFinalTier;
            if (mode == UpgradeMountPurchaseMode.Never || (mountedOnly && !troop.IsMounted)) return null;

            bool finalMountedOnly = mode == UpgradeMountPurchaseMode.CavalryToFinalTier ||
                mode == UpgradeMountPurchaseMode.AnyTroopToFinalMountedTier;
            var pending = new Queue<CharacterObject>();
            var seen = new HashSet<CharacterObject> { troop };
            pending.Enqueue(troop);
            while (pending.Count > 0)
            {
                var current = pending.Dequeue();
                foreach (var target in current.UpgradeTargets ?? Array.Empty<CharacterObject>())
                {
                    if (target == null || !seen.Add(target)) continue;
                    if (finalMountedOnly && !HasMountedLeaf(target, new HashSet<CharacterObject>())) continue;

                    // Prefer the nearest applicable upgrade, using vanilla target order for ties.
                    var category = target.UpgradeRequiresItemFromCategory;
                    if (category != null && mountCategories.Contains(category)) return category;
                    pending.Enqueue(target);
                }
            }

            return null;
        }

        private static bool HasMountedLeaf(CharacterObject troop, HashSet<CharacterObject> seen)
        {
            if (!seen.Add(troop)) return false;
            var targets = troop.UpgradeTargets;
            if (targets == null || targets.All(target => target == null)) return troop.IsMounted;
            return targets.Any(target => target != null && HasMountedLeaf(target, seen));
        }

        private static List<ItemObject> GetKnownFoodItems()
        {
            return MBObjectManager.Instance
                .GetObjectTypeList<ItemObject>()
                .Where(item => item != null && item.IsFood && !string.IsNullOrEmpty(item.StringId))
                .GroupBy(item => item.StringId)
                .Select(group => group.First())
                .OrderBy(item => item.StringId)
                .ToList();
        }
    }
}
