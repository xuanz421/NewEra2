using System;
using System.Collections.Generic;
using NewEra2.KingdomManagement;
using UnityEngine;

namespace NewEra2.Clans
{
    public sealed class ClanAffairSnapshotItem
    {
        public ClanAffairAsset Asset;
        public int Level;
        public int EffectiveLevel;
        public int MaxLevel;
        public float UpgradeProgress;
        public float NextUpgradeCost;
        public float CurrentUpkeep;
        public int DeficitYears;
        public bool ManualPaused;
        public bool AiPaused;
        public bool SuspendedByDeficit;
        public bool IsPriority;
        public bool PriorityLockedByPlayer;
    }

    public sealed class ClanOverviewSnapshot
    {
        public long ClanId;
        public string ClanName = string.Empty;
        public string ChiefName = string.Empty;
        public string SeatCityName = string.Empty;
        public bool SeatDistressed;
        public int MemberCount;
        public int MaxMembers;
        public int ExtraCapacity;
        public float Treasury;
        public float LastIncome;
        public float LastUpkeep;
        public float Influence;
        public int SchoolEffectiveLevel;
        public string ActiveFocusId = ClanTutoringFocusLibrary.BalancedId;
        public bool ManualFocusLocked;
        public bool ManualPriorityLocked;
        public string OriginNote = string.Empty;
        public readonly List<ClanAffairSnapshotItem> Affairs = new List<ClanAffairSnapshotItem>();
    }

    /// <summary>
    /// Plan 2.2 Clan System & Clan Affairs engine:
    /// 1. Adjusts vanilla divine_dozen base member limit from 12 to 20 while preserving ClanTraits & Royal Clan structure;
    /// 2. Connects Plan 1.3 EnnoblementRule to found new Clans for eligible commoner Chief Officers;
    /// 3. Drives the extensible registry-based Clan Affairs simulation (resource upkeep, upgrades, private school tutoring,
    ///    member cap expansion, clan influence, and resource-depletion suspension/downgrade).
    /// </summary>
    public sealed class ClanAffairsSystem
    {
        public const int DivineDozenBaseLimit = 20;
        public const int DowngradeDeficitYears = 2;
        public const int ClanDecisionCooldownYears = 6;
        public const float MaxCultivatedBaseAttribute = 35f;

        private readonly ClanAffairLibrary _library;
        private readonly ClanAffairsManager _manager;
        private readonly KingdomAdminManager _kingdomAdminManager;
        private readonly List<Actor> _tutorCandidates = new List<Actor>();

        public event Action<Kingdom, Actor, Clan, KingdomChiefRole> OnChiefClanFounded;

        public ClanAffairLibrary Library => _library;
        public ClanAffairsManager Manager => _manager;

        public ClanAffairsSystem(
            ClanAffairLibrary library,
            ClanAffairsManager manager,
            KingdomAdminManager kingdomAdminManager)
        {
            _library = library;
            _manager = manager;
            _kingdomAdminManager = kingdomAdminManager;
        }

        public static void ApplyVanillaBaseline()
        {
            var trait = AssetManager.clan_traits?.get("divine_dozen");
            if (trait?.base_stats_meta != null)
            {
                trait.base_stats_meta["limit_clan_members"] = DivineDozenBaseLimit;
            }

            if (World.world?.clans != null)
            {
                foreach (var clan in World.world.clans)
                {
                    if (clan != null && !clan.isRekt())
                        clan.forceRecalcBaseStats();
                }
            }
        }

        public void HandleCommonerChiefEnnoblement(Kingdom kingdom, Actor officer, KingdomChiefRole role)
        {
            TryFoundClanForChief(kingdom, officer, role);
        }

        internal Actor FoundingOfficer { get; private set; }

        public Clan TryFoundClanForChief(Kingdom kingdom, Actor officer, KingdomChiefRole role)
        {
            if (officer == null || officer.isRekt() || !officer.isAlive() || officer.hasClan())
                return null;
            if (World.world?.clans == null)
                return null;

            Clan clan;
            var previous = FoundingOfficer;
            FoundingOfficer = officer;
            try
            {
                clan = World.world.clans.newClan(officer, pAddDefaultTraits: true);
            }
            finally
            {
                FoundingOfficer = previous;
            }
            if (clan == null || clan.isRekt())
                return null;

            if (!clan.hasChief())
                clan.setChief(officer);

            // Include all living direct children even if they already formed separate nuclear Families
            AdoptDirectUnclannedChildren(officer, clan);

            var state = _manager.Get(clan);
            if (state != null)
            {
                state.OriginNote = role == KingdomChiefRole.ChiefScientist ? "chief_scientist" : "chief_cultural";
                state.TutoringFocusId = role == KingdomChiefRole.ChiefScientist
                    ? ClanTutoringFocusLibrary.ScholarshipId
                    : ClanTutoringFocusLibrary.GovernanceId;
                state.Treasury = Mathf.Max(state.Treasury, 18f);
                state.Influence = ComputeClanInfluence(clan, state);
                state.SaveTo(clan);
            }

            clan.forceRecalcBaseStats();
            OnChiefClanFounded?.Invoke(kingdom, officer, clan, role);
            return clan;
        }

        public static void AdoptDirectUnclannedChildren(Actor founder, Clan targetClan)
        {
            if (founder == null || founder.isRekt() || targetClan == null || targetClan.isRekt())
                return;

            foreach (var child in founder.getChildren(pOnlyCurrentFamily: false))
            {
                if (targetClan.isFull()) return;
                if (child != null && !child.isRekt() && child.isAlive() && !child.hasClan())
                {
                    child.setClan(targetClan);
                }
            }

            // Fallback scan when subspecies.units has not yet flushed dirty units mid-frame
            if (founder.data != null && (founder.subspecies == null || founder.subspecies.isDirtyUnits()) && World.world?.units != null)
            {
                long parentId = founder.data.id;
                var allUnits = World.world.units.getSimpleList();
                for (int i = 0; i < allUnits.Count; i++)
                {
                    if (targetClan.isFull()) return;
                    var u = allUnits[i];
                    if (u != null && !u.isRekt() && u != founder && u.isAlive() && !u.hasClan() && u.isChildOf(parentId))
                    {
                        u.setClan(targetClan);
                    }
                }
            }
        }

        public void ProcessYear(int currentYear)
        {
            if (World.world?.clans == null) return;
            foreach (var clan in World.world.clans)
            {
                if (clan == null || clan.isRekt() || clan.units.Count == 0) continue;
                ProcessClan(clan, currentYear);
            }
        }

        public void ProcessClan(Clan clan, int currentYear)
        {
            if (clan == null || clan.isRekt()) return;
            var state = _manager.Get(clan);
            if (state == null || state.LastProcessedYear >= currentYear) return;

            int prevExtraCap = GetExtraMemberCapacity(clan);
            var seatCity = ResolveSeatCity(clan);
            bool distressed = IsSeatCityDistressed(clan, seatCity);
            state.SeatCityDistressed = distressed;

            // 1. Collect annual clan income from seat surplus, office stipends, and wealthy members
            float income = CollectAnnualIncome(clan, seatCity, distressed);
            state.Treasury += income;
            state.LastAnnualIncome = income;

            // 1b. Clan Chief autonomous austerity pause & recovery when seat is not ruined
            SyncClanChiefAusterity(clan, state, distressed);

            // 2. Pay annual upkeep or suspend/downgrade unpaid affairs
            float paidUpkeep = 0f;
            float activeUpkeepTarget = 0f;
            var affairs = _library.Affairs;
            for (int i = 0; i < affairs.Count; i++)
            {
                var asset = affairs[i];
                var entry = state.GetOrCreateAffair(asset.Id);
                if (entry.Level <= 0)
                {
                    entry.SuspendedByDeficit = false;
                    entry.DeficitYears = 0;
                    continue;
                }

                if (entry.ManualPaused || entry.AiPaused)
                {
                    entry.SuspendedByDeficit = false;
                    entry.DeficitYears = 0;
                    continue;
                }

                var tier = asset.GetTier(entry.Level);
                float upkeep = tier != null ? tier.AnnualUpkeep : 0f;
                activeUpkeepTarget += upkeep;

                float effectiveCost = distressed ? upkeep * 1.25f : upkeep;
                if (!distressed && state.Treasury >= effectiveCost
                    || (distressed && state.Treasury >= effectiveCost && upkeep > 0f))
                {
                    state.Treasury -= effectiveCost;
                    paidUpkeep += effectiveCost;
                    entry.SuspendedByDeficit = false;
                    entry.DeficitYears = 0;
                }
                else
                {
                    entry.SuspendedByDeficit = true;
                    entry.DeficitYears++;
                    if (entry.DeficitYears >= DowngradeDeficitYears)
                    {
                        entry.Level = Math.Max(0, entry.Level - 1);
                        entry.UpgradeProgress = 0f;
                        entry.DeficitYears = 0;
                        if (entry.Level == 0)
                            entry.SuspendedByDeficit = false;
                    }
                }
            }
            state.LastAnnualUpkeep = paidUpkeep;

            // 2b. Clan Chief autonomous curriculum focus & upgrade priority evaluation (before tutoring & investment)
            SyncClanChiefPreferences(clan, state, currentYear);

            // 3. Execute yearly effects for operating affairs
            state.LastTutoredCount = 0;
            for (int i = 0; i < affairs.Count; i++)
            {
                var asset = affairs[i];
                if (!state.Affairs.TryGetValue(asset.Id, out var entry) || !entry.IsOperating)
                    continue;

                var tier = asset.GetTier(entry.EffectiveLevel);
                if (tier == null) continue;

                if (tier.TutoringEfficiency > 0f)
                {
                    state.LastTutoredCount += RunPrivateSchoolTutoring(clan, state, entry.EffectiveLevel, tier.TutoringEfficiency);
                }

                asset.CustomYearlyEffect?.Invoke(clan, state, entry.EffectiveLevel);
            }

            // 4. Invest surplus treasury into affair upgrades when seat is healthy
            float invested = 0f;
            if (!distressed)
            {
                var targetAsset = SelectUpgradeTarget(state);
                if (targetAsset != null)
                {
                    var entry = state.GetOrCreateAffair(targetAsset.Id);
                    var curTier = entry.Level > 0 ? targetAsset.GetTier(entry.Level) : null;
                    var nextTier = targetAsset.GetTier(entry.Level + 1);
                    if (nextTier != null && nextTier.UpgradeCost > 0f)
                    {
                        float upkeepDelta = Mathf.Max(0f, nextTier.AnnualUpkeep - (curTier?.AnnualUpkeep ?? 0f));
                        float reserve = Mathf.Max(12f, (activeUpkeepTarget + upkeepDelta) * 2.5f);
                        float investable = Mathf.Max(0f, state.Treasury - reserve) * 0.65f;
                        if (investable >= 0.5f)
                        {
                            float needed = Mathf.Max(0f, nextTier.UpgradeCost - entry.UpgradeProgress);
                            float spend = Mathf.Min(investable, needed);
                            state.Treasury -= spend;
                            entry.UpgradeProgress += spend;
                            invested = spend;

                            if (entry.UpgradeProgress + 0.001f >= nextTier.UpgradeCost)
                            {
                                entry.Level++;
                                entry.UpgradeProgress = 0f;
                                entry.SuspendedByDeficit = false;
                                entry.DeficitYears = 0;
                            }
                        }
                    }
                }
            }
            state.LastAnnualInvested = invested;

            // 5. Recompute Clan Influence & sync member limit stats if capacity changed
            state.Influence = ComputeClanInfluence(clan, state);
            state.LastProcessedYear = currentYear;
            state.SaveTo(clan);

            if (GetExtraMemberCapacity(clan) != prevExtraCap)
                clan.forceRecalcBaseStats();
        }

        public int GetExtraMemberCapacity(Clan clan)
        {
            if (clan == null || clan.isRekt()) return 0;
            var state = _manager.Get(clan);
            if (state == null || state.Affairs.Count == 0) return 0;

            int extra = 0;
            var affairs = _library.Affairs;
            for (int i = 0; i < affairs.Count; i++)
            {
                var asset = affairs[i];
                if (!state.Affairs.TryGetValue(asset.Id, out var entry) || !entry.IsOperating)
                    continue;
                var tier = asset.GetTier(entry.EffectiveLevel);
                if (tier != null && tier.ExtraMemberCapacity > 0)
                    extra += tier.ExtraMemberCapacity;
            }
            return extra;
        }

        public float GetClanInfluence(Clan clan)
        {
            if (clan == null || clan.isRekt()) return 0f;
            var state = _manager.Get(clan);
            if (state == null) return 0f;
            if (state.LastProcessedYear == int.MinValue && state.Influence <= 0f)
            {
                state.Influence = ComputeClanInfluence(clan, state);
            }
            return state.Influence;
        }

        public int GetEffectiveSchoolLevel(Clan clan)
        {
            if (clan == null || clan.isRekt()) return 0;
            var state = _manager.Get(clan);
            if (state == null) return 0;

            int best = 0;
            var affairs = _library.Affairs;
            for (int i = 0; i < affairs.Count; i++)
            {
                var asset = affairs[i];
                if (!asset.SupportsCurriculumFocus) continue;
                if (state.Affairs.TryGetValue(asset.Id, out var entry) && entry.IsOperating)
                    best = Math.Max(best, entry.EffectiveLevel);
            }
            return best;
        }

        public bool TrySetTutoringFocus(Clan clan, string focusId, bool byPlayer = true)
        {
            if (clan == null || clan.isRekt() || string.IsNullOrEmpty(focusId)) return false;
            var focus = _library.FocusLibrary.Get(focusId);
            if (focus == null) return false;

            int schoolLevel = GetEffectiveSchoolLevel(clan);
            if (schoolLevel < focus.MinSchoolTier) return false;

            var state = _manager.Get(clan);
            if (state == null) return false;

            if (byPlayer && state.ManualFocusLocked && string.Equals(state.TutoringFocusId, focus.Id, StringComparison.Ordinal))
            {
                // Clicking an already player-locked focus hands control back to Clan Chief AI
                state.ManualFocusLocked = false;
                state.SaveTo(clan);
                return true;
            }

            state.TutoringFocusId = focus.Id;
            if (byPlayer) state.ManualFocusLocked = true;
            state.SaveTo(clan);
            return true;
        }

        public bool TrySetPriorityAffair(Clan clan, string affairId, bool byPlayer = true)
        {
            if (clan == null || clan.isRekt()) return false;
            var state = _manager.Get(clan);
            if (state == null) return false;

            if (string.IsNullOrEmpty(affairId) || string.Equals(state.PriorityAffairId, affairId, StringComparison.Ordinal))
            {
                state.PriorityAffairId = string.Empty;
                state.ManualPriorityLocked = false;
                state.SaveTo(clan);
                return true;
            }

            if (!_library.Contains(affairId)) return false;
            state.PriorityAffairId = affairId;
            if (byPlayer) state.ManualPriorityLocked = true;
            state.SaveTo(clan);
            return true;
        }

        public bool TryToggleAffairPaused(Clan clan, string affairId)
        {
            if (clan == null || clan.isRekt() || !_library.Contains(affairId)) return false;
            var state = _manager.Get(clan);
            if (state == null) return false;

            var entry = state.GetOrCreateAffair(affairId);
            if (entry.ManualPaused || entry.AiPaused)
            {
                entry.ManualPaused = false;
                entry.AiPaused = false;
            }
            else
            {
                entry.ManualPaused = true;
                entry.AiPaused = false;
                entry.SuspendedByDeficit = false;
            }
            state.Influence = ComputeClanInfluence(clan, state);
            state.SaveTo(clan);
            clan.forceRecalcBaseStats();
            return true;
        }

        public ClanOverviewSnapshot BuildSnapshot(Clan clan)
        {
            var snap = new ClanOverviewSnapshot();
            if (clan == null || clan.isRekt()) return snap;

            var state = _manager.Get(clan);
            var seatCity = ResolveSeatCity(clan);
            bool distressed = IsSeatCityDistressed(clan, seatCity);

            snap.ClanId = clan.getID();
            snap.ClanName = clan.name ?? string.Empty;
            var chief = clan.getChief();
            snap.ChiefName = chief != null && !chief.isRekt() ? chief.getName() : string.Empty;
            snap.SeatCityName = seatCity != null && !seatCity.isRekt() ? seatCity.name : string.Empty;
            snap.SeatDistressed = distressed;
            snap.MemberCount = clan.units.Count;
            snap.ExtraCapacity = GetExtraMemberCapacity(clan);
            snap.MaxMembers = clan.getMaxMembers();
            snap.SchoolEffectiveLevel = GetEffectiveSchoolLevel(clan);

            if (state != null)
            {
                snap.Treasury = state.Treasury;
                snap.LastIncome = state.LastAnnualIncome;
                snap.LastUpkeep = state.LastAnnualUpkeep;
                snap.Influence = ComputeClanInfluence(clan, state);
                snap.OriginNote = state.OriginNote ?? string.Empty;

                var focus = _library.FocusLibrary.GetOrDefault(state.TutoringFocusId);
                if (focus != null && snap.SchoolEffectiveLevel < focus.MinSchoolTier && snap.SchoolEffectiveLevel > 0)
                    focus = _library.FocusLibrary.GetOrDefault(ClanTutoringFocusLibrary.BalancedId);
                snap.ActiveFocusId = focus != null ? focus.Id : ClanTutoringFocusLibrary.BalancedId;
                snap.ManualFocusLocked = state.ManualFocusLocked;
                snap.ManualPriorityLocked = state.ManualPriorityLocked;

                var affairs = _library.Affairs;
                for (int i = 0; i < affairs.Count; i++)
                {
                    var asset = affairs[i];
                    state.Affairs.TryGetValue(asset.Id, out var entry);
                    int level = entry?.Level ?? 0;
                    int effLevel = entry != null ? entry.EffectiveLevel : 0;
                    var curTier = level > 0 ? asset.GetTier(level) : null;
                    var nextTier = level < asset.MaxLevel ? asset.GetTier(level + 1) : null;
                    bool pausedAny = (entry?.ManualPaused ?? false) || (entry?.AiPaused ?? false);

                    snap.Affairs.Add(new ClanAffairSnapshotItem
                    {
                        Asset = asset,
                        Level = level,
                        EffectiveLevel = effLevel,
                        MaxLevel = asset.MaxLevel,
                        UpgradeProgress = entry?.UpgradeProgress ?? 0f,
                        NextUpgradeCost = nextTier?.UpgradeCost ?? 0f,
                        CurrentUpkeep = curTier != null && !pausedAny ? curTier.AnnualUpkeep : 0f,
                        DeficitYears = entry?.DeficitYears ?? 0,
                        ManualPaused = entry?.ManualPaused ?? false,
                        AiPaused = entry?.AiPaused ?? false,
                        SuspendedByDeficit = entry?.SuspendedByDeficit ?? false,
                        IsPriority = string.Equals(state.PriorityAffairId, asset.Id, StringComparison.Ordinal),
                        PriorityLockedByPlayer = state.ManualPriorityLocked && string.Equals(state.PriorityAffairId, asset.Id, StringComparison.Ordinal)
                    });
                }
            }

            return snap;
        }

        private static readonly Dictionary<long, int> SeatCityCountsScratch = new Dictionary<long, int>(16);

        public static City ResolveSeatCity(Clan clan)
        {
            if (clan == null || clan.isRekt()) return null;

            var chief = clan.getChief();
            if (chief?.city != null && !chief.city.isRekt())
                return chief.city;

            City bestRulerCity = null;
            City bestMemberCity = null;
            int bestCount = 0;
            SeatCityCountsScratch.Clear();

            for (int i = 0; i < clan.units.Count; i++)
            {
                var u = clan.units[i];
                if (u == null || u.isRekt() || !u.isAlive() || u.city == null || u.city.isRekt())
                    continue;

                if (bestRulerCity == null && (u.isKing() || u.isCityLeader()))
                    bestRulerCity = u.city;

                long cid = u.city.getID();
                SeatCityCountsScratch.TryGetValue(cid, out int cur);
                cur++;
                SeatCityCountsScratch[cid] = cur;
                if (cur > bestCount)
                {
                    bestCount = cur;
                    bestMemberCity = u.city;
                }
            }

            SeatCityCountsScratch.Clear();
            return bestRulerCity ?? bestMemberCity;
        }

        public static bool IsSeatCityDistressed(Clan clan, City seatCity)
        {
            if (seatCity == null || seatCity.isRekt()) return true;
            if (seatCity.units == null || seatCity.units.Count <= 3) return true;

            if (seatCity.hasStorages() && seatCity.countFood() <= 0)
            {
                int hungry = 0;
                int alive = 0;
                foreach (var u in clan.units)
                {
                    if (u == null || u.isRekt() || !u.isAlive()) continue;
                    alive++;
                    if (u.isHungry()) hungry++;
                }
                if (alive > 0 && hungry * 2 >= alive)
                    return true;
            }

            return false;
        }

        public float ComputeClanInfluence(Clan clan, ClanAffairsState state)
        {
            if (clan == null || clan.isRekt()) return 0f;

            int living = 0;
            float officeBonus = 0f;
            foreach (var u in clan.units)
            {
                if (u == null || u.isRekt() || !u.isAlive()) continue;
                living++;
                if (u.isKing()) officeBonus += 24f;
                else if (u.isCityLeader()) officeBonus += 10f;

                if (u.kingdom != null && !u.kingdom.isRekt() && _kingdomAdminManager != null)
                {
                    var kState = _kingdomAdminManager.Get(u.kingdom);
                    if (kState != null)
                    {
                        long uid = u.getID();
                        if (kState.ChiefScientistActorId == uid || kState.ChiefCulturalOfficerActorId == uid)
                            officeBonus += 14f;
                    }
                }
            }

            float memberScore = Mathf.Min(32f, living * 1.25f);
            float renownScore = Mathf.Min(25f, clan.getRenown() * 0.4f);
            float bookScore = clan.data != null ? Mathf.Min(20f, clan.data.books_written * 2f) : 0f;

            float affairScore = 0f;
            if (state != null)
            {
                var affairs = _library.Affairs;
                for (int i = 0; i < affairs.Count; i++)
                {
                    var asset = affairs[i];
                    if (!state.Affairs.TryGetValue(asset.Id, out var entry) || !entry.IsOperating)
                        continue;
                    var tier = asset.GetTier(entry.EffectiveLevel);
                    if (tier != null) affairScore += tier.InfluenceOutput;
                }
            }

            float raw = memberScore + renownScore + bookScore + officeBonus + affairScore;
            var seatCity = ResolveSeatCity(clan);
            if (IsSeatCityDistressed(clan, seatCity))
                raw *= 0.55f;

            return Mathf.Max(0f, raw);
        }

        private float CollectAnnualIncome(Clan clan, City seatCity, bool distressed)
        {
            if (distressed || seatCity == null || seatCity.isRekt())
                return 0f;

            int adultCount = 0;
            float officeStipend = 0f;
            float coinContribution = 0f;

            foreach (var u in clan.units)
            {
                if (u == null || u.isRekt() || !u.isAlive() || !u.isAdult()) continue;
                adultCount++;

                if (u.isKing()) officeStipend += 10f;
                else if (u.isCityLeader()) officeStipend += 5f;

                if (u.kingdom != null && !u.kingdom.isRekt() && _kingdomAdminManager != null)
                {
                    var kState = _kingdomAdminManager.Get(u.kingdom);
                    if (kState != null && (kState.ChiefScientistActorId == u.getID() || kState.ChiefCulturalOfficerActorId == u.getID()))
                        officeStipend += 6f;
                }

                if (u.data != null && u.data.money > 25)
                {
                    int tithe = Mathf.Min(3, (u.data.money - 20) / 5);
                    if (tithe > 0)
                    {
                        u.data.money -= tithe;
                        coinContribution += tithe * 1.5f;
                    }
                }
            }

            float citySurplusContribution = 0f;
            if (seatCity.hasStorages())
            {
                int safeFoodReserve = Mathf.Max(12, (seatCity.units?.Count ?? 10) / 2);
                if (seatCity.getResourcesAmount("gold") > 3)
                {
                    seatCity.takeResource("gold", 1);
                    citySurplusContribution += 8f;
                }
                if (seatCity.countFood() > safeFoodReserve)
                {
                    string foodId = FindAvailableSurplusFoodId(seatCity);
                    if (!string.IsNullOrEmpty(foodId))
                    {
                        seatCity.takeResource(foodId, 1);
                        citySurplusContribution += 4f;
                    }
                }
                if (seatCity.getResourcesAmount("wood") > 10)
                {
                    seatCity.takeResource("wood", 1);
                    citySurplusContribution += 3f;
                }
            }

            return adultCount * 0.85f + officeStipend + coinContribution + citySurplusContribution;
        }

        private static string FindAvailableSurplusFoodId(City city)
        {
            if (city?.storages == null) return null;
            foreach (var storage in city.storages)
            {
                if (storage == null || !storage.isUsable() || storage.resources == null) continue;
                foreach (var slot in storage.resources._list_food)
                {
                    if (slot != null && slot.amount >= 2 && !string.IsNullOrEmpty(slot.id))
                        return slot.id;
                }
            }
            return null;
        }

        private ClanAffairAsset SelectUpgradeTarget(ClanAffairsState state)
        {
            if (!string.IsNullOrEmpty(state.PriorityAffairId))
            {
                var prio = _library.Get(state.PriorityAffairId);
                if (prio != null)
                {
                    var entry = state.GetOrCreateAffair(prio.Id);
                    if (!entry.ManualPaused && !entry.AiPaused && !entry.SuspendedByDeficit && entry.Level < prio.MaxLevel)
                        return prio;
                }
            }

            ClanAffairAsset best = null;
            float bestCost = float.MaxValue;
            int bestLevel = int.MaxValue;

            var affairs = _library.Affairs;
            for (int i = 0; i < affairs.Count; i++)
            {
                var asset = affairs[i];
                var entry = state.GetOrCreateAffair(asset.Id);
                if (entry.ManualPaused || entry.AiPaused || entry.SuspendedByDeficit || entry.Level >= asset.MaxLevel)
                    continue;

                var nextTier = asset.GetTier(entry.Level + 1);
                if (nextTier == null) continue;

                if (entry.Level < bestLevel || (entry.Level == bestLevel && nextTier.UpgradeCost < bestCost))
                {
                    bestLevel = entry.Level;
                    bestCost = nextTier.UpgradeCost;
                    best = asset;
                }
            }

            return best;
        }

        private int RunPrivateSchoolTutoring(Clan clan, ClanAffairsState state, int schoolLevel, float efficiency)
        {
            _tutorCandidates.Clear();
            foreach (var u in clan.units)
            {
                if (u != null && !u.isRekt() && u.isAlive() && u.data != null)
                    _tutorCandidates.Add(u);
            }
            if (_tutorCandidates.Count == 0) return 0;

            // Prioritize younger clan scions first so youths grow before entering candidate pools
            _tutorCandidates.Sort((a, b) => a.getAge().CompareTo(b.getAge()));

            var focus = _library.FocusLibrary.GetOrDefault(state.TutoringFocusId);
            if (focus != null && schoolLevel < focus.MinSchoolTier)
                focus = _library.FocusLibrary.GetOrDefault(ClanTutoringFocusLibrary.BalancedId);

            int maxStudents = 4 + schoolLevel * 3;
            int count = Mathf.Min(_tutorCandidates.Count, maxStudents);
            int expGain = Mathf.Max(4, Mathf.RoundToInt(8f + 6f * efficiency));
            int grownCount = 0;

            for (int i = 0; i < count; i++)
            {
                var student = _tutorCandidates[i];
                student.addExperience(expGain);

                float ageFactor = student.getAge() < 25 ? 1.35f : 1.0f;
                float chance = Mathf.Clamp01((0.22f + 0.16f * efficiency) * ageFactor);
                if (Randy.randomChance(chance))
                {
                    string statKey = PickFocusStatKey(focus);
                    if (student.data[statKey] < MaxCultivatedBaseAttribute)
                    {
                        student.data[statKey] += 1f;
                        student.setStatsDirty();
                        grownCount++;
                    }
                }

                focus?.CustomTutoringHook?.Invoke(student, schoolLevel);
            }

            return grownCount;
        }

        private static string PickFocusStatKey(ClanTutoringFocusAsset focus)
        {
            float wInt = focus != null ? Mathf.Max(0f, focus.IntelligenceWeight) : 1f;
            float wStew = focus != null ? Mathf.Max(0f, focus.StewardshipWeight) : 1f;
            float wDip = focus != null ? Mathf.Max(0f, focus.DiplomacyWeight) : 1f;
            float wWar = focus != null ? Mathf.Max(0f, focus.WarfareWeight) : 1f;
            float total = wInt + wStew + wDip + wWar;
            if (total <= 0.001f) return "intelligence";

            float roll = Randy.randomFloat(0f, total);
            if (roll < wInt) return "intelligence";
            roll -= wInt;
            if (roll < wStew) return "stewardship";
            roll -= wStew;
            if (roll < wDip) return "diplomacy";
            return "warfare";
        }

        public bool IsKingdomChiefOfficer(Actor actor)
        {
            if (actor == null || actor.isRekt() || actor.kingdom == null || actor.kingdom.isRekt() || _kingdomAdminManager == null)
                return false;
            var state = _kingdomAdminManager.Get(actor.kingdom);
            if (state == null) return false;
            long id = actor.getID();
            return state.ChiefScientistActorId == id || state.ChiefCulturalOfficerActorId == id;
        }

        private void SyncClanChiefAusterity(Clan clan, ClanAffairsState state, bool distressed)
        {
            // When the seat city is genuinely ruined/starving, do NOT let AI pause dodge crisis suspension & downgrade
            if (distressed)
            {
                foreach (var kv in state.Affairs)
                {
                    if (kv.Value != null) kv.Value.AiPaused = false;
                }
                return;
            }

            var chief = clan.getChief();
            var affairs = _library.Affairs;
            float runningUpkeep = 0f;
            int runningCount = 0;

            for (int i = 0; i < affairs.Count; i++)
            {
                var asset = affairs[i];
                if (!state.Affairs.TryGetValue(asset.Id, out var entry) || entry.Level <= 0 || entry.ManualPaused || entry.AiPaused)
                    continue;
                var tier = asset.GetTier(entry.Level);
                if (tier != null)
                {
                    runningUpkeep += tier.AnnualUpkeep;
                    runningCount++;
                }
            }

            // 1. Resume AI-paused affairs when clan treasury has recovered comfortable reserves
            for (int i = 0; i < affairs.Count; i++)
            {
                var asset = affairs[i];
                if (!state.Affairs.TryGetValue(asset.Id, out var entry) || entry.Level <= 0 || entry.ManualPaused || !entry.AiPaused)
                    continue;
                var tier = asset.GetTier(entry.Level);
                float addUpkeep = tier != null ? tier.AnnualUpkeep : 0f;
                if (state.Treasury >= (runningUpkeep + addUpkeep) * 2.2f)
                {
                    entry.AiPaused = false;
                    runningUpkeep += addUpkeep;
                    runningCount++;
                }
            }

            // 2. If running multiple affairs and treasury cannot cover total upkeep, Clan Chief pauses least-favored secondary affairs first
            while (runningCount > 1 && state.Treasury < runningUpkeep)
            {
                ClanAffairEntryState leastImportant = null;
                float lowestKeepScore = float.MaxValue;
                float leastUpkeep = 0f;

                for (int i = 0; i < affairs.Count; i++)
                {
                    var asset = affairs[i];
                    if (!state.Affairs.TryGetValue(asset.Id, out var entry) || entry.Level <= 0 || entry.ManualPaused || entry.AiPaused)
                        continue;
                    if (state.ManualPriorityLocked && string.Equals(state.PriorityAffairId, asset.Id, StringComparison.Ordinal))
                        continue;

                    var tier = asset.GetTier(entry.Level);
                    float upkeep = tier != null ? tier.AnnualUpkeep : 0f;
                    float keepScore = ScoreAffairImportanceForChief(clan, chief, asset, entry);
                    if (keepScore < lowestKeepScore)
                    {
                        lowestKeepScore = keepScore;
                        leastImportant = entry;
                        leastUpkeep = upkeep;
                    }
                }

                if (leastImportant == null) break;
                leastImportant.AiPaused = true;
                leastImportant.SuspendedByDeficit = false;
                leastImportant.DeficitYears = 0;
                runningUpkeep -= leastUpkeep;
                runningCount--;
            }
        }

        private void SyncClanChiefPreferences(Clan clan, ClanAffairsState state, int currentYear)
        {
            var chief = clan.getChief();
            if (chief != null && (chief.isRekt() || !chief.isAlive()))
                chief = null;

            long chiefId = chief != null ? chief.getID() : -1L;
            bool chiefChanged = chief != null && chiefId != state.LastDecisionChiefId;
            bool cooldownReady = state.LastDecisionYear == int.MinValue
                || currentYear - state.LastDecisionYear >= ClanDecisionCooldownYears;

            int schoolLevel = GetEffectiveSchoolLevel(clan);
            var curFocus = _library.FocusLibrary.Get(state.TutoringFocusId);
            bool focusInvalid = curFocus == null || (schoolLevel > 0 && schoolLevel < curFocus.MinSchoolTier);

            if (!state.ManualFocusLocked && schoolLevel > 0 && (chiefChanged || cooldownReady || focusInvalid))
            {
                string pickedFocus = EvaluateAutonomousFocus(clan, chief, schoolLevel, state.TutoringFocusId);
                if (!string.IsNullOrEmpty(pickedFocus))
                    state.TutoringFocusId = pickedFocus;
            }

            bool prioCompleted = false;
            if (!string.IsNullOrEmpty(state.PriorityAffairId))
            {
                var prioAsset = _library.Get(state.PriorityAffairId);
                if (prioAsset == null || (state.Affairs.TryGetValue(prioAsset.Id, out var pe) && (pe.Level >= prioAsset.MaxLevel || pe.ManualPaused || pe.AiPaused)))
                    prioCompleted = true;
            }

            if (!state.ManualPriorityLocked && (chiefChanged || cooldownReady || prioCompleted))
            {
                state.PriorityAffairId = EvaluateAutonomousPriorityAffair(clan, chief, state) ?? string.Empty;
            }

            if (chiefChanged || cooldownReady)
            {
                state.LastDecisionChiefId = chiefId;
                state.LastDecisionYear = currentYear;
            }
        }

        private string EvaluateAutonomousFocus(Clan clan, Actor chief, int schoolLevel, string currentFocusId)
        {
            var focuses = _library.FocusLibrary.Focuses;
            if (focuses.Count == 0) return ClanTutoringFocusLibrary.BalancedId;

            bool hasScientist = false;
            bool hasCulturalOfficer = false;
            foreach (var u in clan.units)
            {
                if (u == null || u.isRekt() || !u.isAlive() || u.kingdom == null || u.kingdom.isRekt() || _kingdomAdminManager == null)
                    continue;
                var ks = _kingdomAdminManager.Get(u.kingdom);
                if (ks == null) continue;
                if (ks.ChiefScientistActorId == u.getID()) hasScientist = true;
                if (ks.ChiefCulturalOfficerActorId == u.getID()) hasCulturalOfficer = true;
            }

            int cInt = chief != null ? Mathf.Max(1, chief.intelligence) : 5;
            int cStew = chief != null ? Mathf.Max(1, chief.stewardship) : 5;
            int cDip = chief != null ? Mathf.Max(1, chief.diplomacy) : 5;
            int cWar = chief != null ? Mathf.Max(1, chief.warfare) : 5;
            bool atWar = chief?.kingdom != null && !chief.kingdom.isRekt() && chief.kingdom.hasEnemies();

            float totalWeight = 0f;
            var weights = new float[focuses.Count];
            for (int i = 0; i < focuses.Count; i++)
            {
                var f = focuses[i];
                if (schoolLevel < f.MinSchoolTier) continue;

                float score = f.IntelligenceWeight * cInt
                    + f.StewardshipWeight * cStew
                    + f.DiplomacyWeight * cDip
                    + f.WarfareWeight * cWar;

                if (chief != null)
                {
                    if (f.IntelligenceWeight >= 2f)
                    {
                        if (chief.hasTrait("genius") || chief.hasTrait("wise")) score *= 2.4f;
                        if (chief.hasTrait("stupid")) score *= 0.35f;
                    }
                    if (f.StewardshipWeight >= 2f && (chief.hasTrait("honest") || chief.hasTrait("content")))
                        score *= 1.9f;
                    if (f.DiplomacyWeight >= 2f && (chief.hasTrait("ambitious") || chief.hasTrait("deceitful") || chief.hasTrait("attractive")))
                        score *= 2.1f;
                    if (f.WarfareWeight >= 2f)
                    {
                        if (chief.hasTrait("hotheaded") || chief.hasTrait("evil") || chief.hasTrait("strong") || chief.hasTrait("tough"))
                            score *= 2.5f;
                        if (chief.hasTrait("peaceful"))
                            score *= 0.25f;
                    }
                    if (string.Equals(f.Id, ClanTutoringFocusLibrary.BalancedId, StringComparison.Ordinal)
                        && (chief.hasTrait("content") || chief.hasTrait("peaceful")))
                    {
                        score *= 1.5f;
                    }
                }

                if (hasScientist && f.IntelligenceWeight >= 2f) score *= 1.45f;
                if (hasCulturalOfficer && (f.DiplomacyWeight >= 2f || f.StewardshipWeight >= 2f)) score *= 1.35f;
                if (atWar && f.WarfareWeight >= 2f) score *= 1.55f;
                if (string.Equals(f.Id, currentFocusId, StringComparison.Ordinal)) score *= 1.15f;

                float w = Mathf.Max(0.01f, score * score);
                weights[i] = w;
                totalWeight += w;
            }

            if (totalWeight <= 0f) return ClanTutoringFocusLibrary.BalancedId;
            float roll = Randy.randomFloat(0f, totalWeight);
            for (int i = 0; i < focuses.Count; i++)
            {
                if (weights[i] <= 0f) continue;
                if (roll <= weights[i]) return focuses[i].Id;
                roll -= weights[i];
            }
            return focuses[0].Id;
        }

        private string EvaluateAutonomousPriorityAffair(Clan clan, Actor chief, ClanAffairsState state)
        {
            int maxMembers = clan.getMaxMembers();
            bool nearCap = maxMembers > 0 && clan.units.Count >= Mathf.CeilToInt(maxMembers * 0.75f);

            var affairs = _library.Affairs;
            ClanAffairAsset best = null;
            float bestWeight = 0f;
            float totalWeight = 0f;
            var weights = new float[affairs.Count];

            for (int i = 0; i < affairs.Count; i++)
            {
                var asset = affairs[i];
                var entry = state.GetOrCreateAffair(asset.Id);
                if (entry.ManualPaused || entry.AiPaused || entry.SuspendedByDeficit || entry.Level >= asset.MaxLevel)
                    continue;

                float score = ScoreAffairImportanceForChief(clan, chief, asset, entry);
                if (nearCap && asset.GetTier(entry.Level + 1)?.ExtraMemberCapacity > 0)
                    score *= 3.0f;
                if (entry.Level == 0 && asset.SupportsCurriculumFocus)
                    score *= 1.6f;

                float w = Mathf.Max(0.01f, score * score);
                weights[i] = w;
                totalWeight += w;
                if (w > bestWeight)
                {
                    bestWeight = w;
                    best = asset;
                }
            }

            if (totalWeight <= 0f) return string.Empty;
            float roll = Randy.randomFloat(0f, totalWeight);
            for (int i = 0; i < affairs.Count; i++)
            {
                if (weights[i] <= 0f) continue;
                if (roll <= weights[i]) return affairs[i].Id;
                roll -= weights[i];
            }
            return best?.Id ?? string.Empty;
        }

        private static float ScoreAffairImportanceForChief(Clan clan, Actor chief, ClanAffairAsset asset, ClanAffairEntryState entry)
        {
            int refLevel = Math.Max(1, entry.Level);
            var tier = asset.GetTier(refLevel);
            float score = 10f;

            int cInt = chief != null ? Mathf.Max(1, chief.intelligence) : 6;
            int cDip = chief != null ? Mathf.Max(1, chief.diplomacy) : 6;
            int cStew = chief != null ? Mathf.Max(1, chief.stewardship) : 6;

            if (asset.SupportsCurriculumFocus || (tier != null && tier.TutoringEfficiency > 0f))
            {
                score += 12f + cInt * 1.4f;
                if (chief != null && (chief.hasTrait("genius") || chief.hasTrait("wise")))
                    score *= 1.8f;
            }

            if (tier != null && tier.ExtraMemberCapacity > 0)
            {
                score += 8f + cStew * 0.9f + clan.units.Count * 0.7f;
                if (chief != null && (chief.hasTrait("lustful") || chief.hasTrait("fertile") || chief.hasTrait("content")))
                    score *= 1.4f;
            }

            if (tier != null && tier.InfluenceOutput > 0f && !asset.SupportsCurriculumFocus && tier.ExtraMemberCapacity == 0)
            {
                score += 7f + cDip * 1.3f;
                if (chief != null && (chief.hasTrait("ambitious") || chief.hasTrait("deceitful") || chief.hasTrait("greedy")))
                    score *= 1.9f;
                if (chief != null && chief.hasTrait("content"))
                    score *= 0.75f;
            }

            return score;
        }
    }
}
