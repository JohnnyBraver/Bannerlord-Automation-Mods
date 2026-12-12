using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Core;
using TaleWorlds.Library;
using SettlementAutomationCore;
using PartyManager.Filters;

namespace PartyManager.Helpers
{
    public static class PrisonerHelper
    {
        public static IReadOnlyList<PrisonerDispositionOrder> GetPrisonerDispositionOrders(PrisonerDispositionContext context, Settings settings)
        {
            var orders = new List<PrisonerDispositionOrder>();
            if (settings == null || context == null) return orders;

            var prisonersById = new Dictionary<string, CharacterObject>(StringComparer.Ordinal);
            var candidates = new List<PrisonerDispositionCandidate>();
            foreach (var stack in context.Prisoners)
            {
                var prisoner = stack.Prisoner;
                if (prisoner == null || stack.Amount <= 0) continue;

                prisonersById[prisoner.StringId] = prisoner;
                candidates.Add(new PrisonerDispositionCandidate(
                    prisoner.StringId,
                    stack.Amount,
                    prisoner.Tier,
                    prisoner.IsHero,
                    PrisonerFilter.MatchKeepFilter(prisoner, settings)));
            }

            var lockedPrisonerIds = GetLockedPrisonerIds();
            var plannedOrders = PrisonerDispositionPlanner.BuildOrders(
                candidates,
                lockedPrisonerIds,
                context.CanDonateToDungeon,
                settings.AutoDonatePrisoners,
                settings.MinDonateTier,
                settings.PrioritizeHighTierDonation,
                context.CanRansom,
                settings.AutoRansomPrisoners,
                settings.KeepHeroPrisoners);

            foreach (var plannedOrder in plannedOrders)
            {
                if (prisonersById.TryGetValue(plannedOrder.PrisonerId, out var prisoner))
                    orders.Add(new PrisonerDispositionOrder(prisoner, plannedOrder.Amount, plannedOrder.Action));
            }

            if (orders.Count > 0)
            {
                var summary = string.Join(", ", orders.Select(o => $"{o.Action}: {o.Amount}x {o.Prisoner.Name}"));
                SettlementAutomationCore.Helpers.Logger.WriteLog("PartyManager", $"Prisoner disposition orders compiled for {context.Settlement.Name}: {summary}");
            }

            return orders;
        }

        private static HashSet<string> GetLockedPrisonerIds()
        {
            var lockedIds = Campaign.Current?.GetCampaignBehavior<IViewDataTracker>()?.GetPartyPrisonerLocks();
            return new HashSet<string>(lockedIds ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
        }

        public static PostBattleAutomationResult ProcessPostBattleDiscard(MobileParty party, Settings settings)
        {
            var result = new PostBattleAutomationResult();
            if (settings == null || !settings.AutoDiscardPrisonersPostBattle) return result;

            int currentCount = party.PrisonRoster.TotalManCount;
            int limit = party.Party.PrisonerSizeLimit;

            if (currentCount > limit)
            {
                int excess = currentCount - limit;
                int discardedTotal = 0;
                var prisonRoster = party.PrisonRoster;

                // Collect all non-hero candidates matching discard policy
                var candidates = new List<TaleWorlds.CampaignSystem.Roster.TroopRosterElement>();
                for (int i = 0; i < prisonRoster.Count; i++)
                {
                    var el = prisonRoster.GetElementCopyAtIndex(i);
                    if (el.Character != null && !el.Character.IsHero && el.Number > 0)
                    {
                        bool isCandidate = false;

                        if (settings.UsePerkBasedPrisonerDiscard && Hero.MainHero != null)
                        {
                            bool stoutDefender = Hero.MainHero.GetPerkValue(TaleWorlds.CampaignSystem.CharacterDevelopment.DefaultPerks.Leadership.StoutDefender);
                            bool ferventAttacker = Hero.MainHero.GetPerkValue(TaleWorlds.CampaignSystem.CharacterDevelopment.DefaultPerks.Leadership.FerventAttacker);

                            if (stoutDefender && ferventAttacker)
                            {
                                isCandidate = el.Character.Tier <= settings.DiscardPrisonersUpToTier;
                            }
                            else if (stoutDefender)
                            {
                                // Protect T4-6, discard T1-3 (subject to standard discard limits)
                                isCandidate = el.Character.Tier <= settings.DiscardPrisonersUpToTier && el.Character.Tier < 4;
                            }
                            else if (ferventAttacker)
                            {
                                // Protect T1-3, discard T4-6 (noble bypass protects noble prisoners)
                                bool isNoble = el.Character.Tier >= 6;
                                bool protectNoble = isNoble && settings.BypassNoblePrisonerTierLimit;
                                if (!protectNoble)
                                {
                                    isCandidate = el.Character.Tier >= 4;
                                }
                            }
                            else
                            {
                                isCandidate = el.Character.Tier <= settings.DiscardPrisonersUpToTier;
                            }
                        }
                        else
                        {
                            isCandidate = el.Character.Tier <= settings.DiscardPrisonersUpToTier;
                        }

                        if (isCandidate)
                        {
                            candidates.Add(el);
                        }
                    }
                }

                // Sort candidates by value approximation: mounted units and higher tier units are sorted last (retaining them)
                var sortedCandidates = candidates.OrderBy(c => {
                    // Lower tiers are discarded first
                    int baseScore = c.Character.Tier * 100;
                    
                    // Use classifier to check if the troop has a mounted role
                    var role = TroopClassifier.TroopRoleClassifier.Classify(c.Character);
                    bool isMountedRole = role == TroopClassifier.TroopRole.MeleeCavalry ||
                                         role == TroopClassifier.TroopRole.HorseArcher ||
                                         role == TroopClassifier.TroopRole.MountedSkirmisher ||
                                         role == TroopClassifier.TroopRole.Lancer ||
                                         role == TroopClassifier.TroopRole.MountedCrossbowman ||
                                         role == TroopClassifier.TroopRole.MountedSlinger;
                    if (isMountedRole)
                    {
                        baseScore += 50;
                    }
                    
                    // Nobles are extremely valuable
                    var leafTroops = new List<CharacterObject>();
                    SettlementAutomationCore.Helpers.TroopHelper.GetLeafTroops(c.Character, leafTroops);
                    int maxLeafTier = leafTroops.Count > 0 ? leafTroops.Max(l => l.Tier) : c.Character.Tier;
                    if (maxLeafTier >= 6)
                    {
                        baseScore += 500;
                    }
                    
                    return baseScore;
                }).ToList();

                foreach (var cand in sortedCandidates)
                {
                    if (excess <= 0) break;
                    int toDiscard = Math.Min(excess, cand.Number);
                    if (toDiscard > 0)
                    {
                        prisonRoster.AddToCounts(cand.Character, -toDiscard);
                        excess -= toDiscard;
                        discardedTotal += toDiscard;
                    }
                }

                if (discardedTotal > 0)
                {
                    result.AddActivity($"discarded {discardedTotal} low-value prisoners due to party capacity limits");
                }
            }

            return result;
        }

        public static void ProcessPostAutomationAlerts(Settlement settlement, Settings settings)
        {
            if (settings == null) return;

            var party = MobileParty.MainParty;
            if (party == null || party.PrisonRoster == null) return;

            int prisonerCount = party.PrisonRoster.TotalManCount;
            int prisonerSizeLimit = party.Party.PrisonerSizeLimit;

            // 1. Capacity Alert
            if (settings.PrisonerCapacityAlertPercent > 0 && prisonerSizeLimit > 0)
            {
                int percentFill = (prisonerCount * 100) / prisonerSizeLimit;
                if (percentFill >= settings.PrisonerCapacityAlertPercent)
                {
                    string msg = $"Prisoner capacity alert: {prisonerCount}/{prisonerSizeLimit} prisoners ({percentFill}% fill).";
                    InformationManager.DisplayMessage(new InformationMessage($"[PartyManager] WARNING: {msg}", new Color(0.9f, 0.6f, 0.2f)));
                }
            }

            // 2. Stack Size Alert
            if (settings.PrisonerStackAlertPercentLimit > 0 && prisonerSizeLimit > 0)
            {
                int percentThreshold = Math.Max(1, (settings.PrisonerStackAlertPercentLimit * prisonerSizeLimit) / 100);
                var highStacks = new List<string>();
                var prisonRoster = party.PrisonRoster;
                for (int i = 0; i < prisonRoster.Count; i++)
                {
                    var el = prisonRoster.GetElementCopyAtIndex(i);
                    if (el.Character != null && el.Number >= percentThreshold)
                    {
                        highStacks.Add($"{el.Character.Name} (x{el.Number})");
                    }
                }

                if (highStacks.Count > 0)
                {
                    string msg = $"High count prisoner stack(s) detected: {string.Join(", ", highStacks)}";
                    InformationManager.DisplayMessage(new InformationMessage($"[PartyManager] WARNING: {msg}", new Color(0.9f, 0.6f, 0.2f)));
                }
            }
        }

    }
}
