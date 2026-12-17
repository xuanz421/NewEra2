using System;
using System.Collections.Generic;
using NewEra2.Civilization;
using NewEra2.Clans;
using NewEra2.Const;
using NewEra2.Core;
using UnityEngine;

namespace NewEra2.KingdomManagement
{
    public sealed class KingdomAdminSystem
    {
        public const int DirectionPolicyCityThreshold = 3;
        public const int AcademyPopulationThreshold = 30;
        public const int EnnoblementTenureYears = 10;
        public const int AiPolicyCooldownYears = 5;
        public const int NobleDecisionCooldownYears = 8;

        public const float IncomePopulationScale = 170f;
        public const float IncomePopulationHalfPoint = 25f;
        public const float IncomeReferenceIntelligence = 8f;

        private readonly KingdomDevLibrary _devLibrary;
        private readonly KingdomAdminManager _adminManager;
        private readonly CivTreeManager _civManager;
        private readonly List<Actor> _membersBuffer = new List<Actor>();
        private readonly HashSet<Clan> _nonRoyalClansScratch = new HashSet<Clan>();
        private KingdomInstitutionsSystem _institutions;
        private ClanAffairsSystem _clanSystem;

        public event Action<Kingdom, Actor, KingdomChiefRole> OnCommonerChiefEligibleForEnnoblement;
        internal event Action<Kingdom, Actor, KingdomChiefRole, int, Actor> OnChiefChanged;
        public event Action<Kingdom, string, string, bool> OnManagementChanged;
        internal event Action<Kingdom, string, string, bool, bool> OnManagementApplied;

        public KingdomAdminSystem(KingdomDevLibrary devLibrary, KingdomAdminManager adminManager, CivTreeManager civManager)
        {
            _devLibrary = devLibrary;
            _adminManager = adminManager;
            _civManager = civManager;
        }

        internal void AttachInstitutions(KingdomInstitutionsSystem institutions)
        {
            _institutions = institutions;
        }

        internal void AttachClanSystem(ClanAffairsSystem clanSystem)
        {
            _clanSystem = clanSystem;
        }

        public void RefreshOfficers(Kingdom kingdom, int currentYear)
        {
            if (kingdom == null || kingdom.isRekt()) return;
            var state = _adminManager.Get(kingdom);
            if (state == null) return;
            int totalPop = CollectLivingMembers(kingdom, _membersBuffer);
            SyncQualifications(kingdom, state);
            SyncChiefOfficers(kingdom, state, totalPop, currentYear);
            state.SaveTo(kingdom);
        }

        public void ProcessYear(int currentYear)
        {
            if (World.world?.kingdoms == null) return;
            foreach (var kingdom in World.world.kingdoms)
            {
                if (kingdom == null || kingdom.isRekt() || !kingdom.isCiv()) continue;
                ProcessKingdom(kingdom, currentYear);
            }
        }

        public void ProcessKingdom(Kingdom kingdom, int currentYear)
        {
            var state = _adminManager.Get(kingdom);
            if (state == null || state.LastProcessedYear >= currentYear) return;

            MigrateLegacyProject(kingdom, state);

            int totalPop = CollectLivingMembers(kingdom, _membersBuffer);
            ReviewGovernment(kingdom, state, currentYear);
            SyncChiefOfficers(kingdom, state, totalPop, currentYear);
            state.LastProcessedYear = currentYear;
            state.SaveTo(kingdom);
        }

        internal void OnSuccession(Kingdom kingdom, int currentYear)
        {
            if (kingdom.data.total_kings < 2 || kingdom.king == null || !kingdom.king.isAlive()) return;
            var state = _adminManager.Get(kingdom);
            if (state == null || state.LastDecisionKingId == kingdom.king.getID()) return;
            CollectLivingMembers(kingdom, _membersBuffer);
            ReviewGovernment(kingdom, state, currentYear);
            state.SaveTo(kingdom);
        }

        private void ReviewGovernment(Kingdom kingdom, KingdomAdminState state, int currentYear)
        {
            int cityCount = CountLivingCities(kingdom);
            bool isAtWar = kingdom.hasEnemies();
            var king = kingdom.king != null && !kingdom.king.isRekt() && kingdom.king.isAlive() ? kingdom.king : null;
            long kingId = king != null ? king.getID() : -1L;
            bool kingChanged = king != null && kingId != state.LastDecisionKingId;
            SyncQualifications(kingdom, state);

            SyncDirectionPolicy(kingdom, state, king, kingChanged, cityCount, isAtWar, currentYear);
            SyncOfficialsAi(kingdom, state, king, kingChanged, cityCount, currentYear);
            state.LastDecisionKingId = kingId;
        }

        internal static void MigrateLegacyProject(Kingdom kingdom, KingdomAdminState state)
        {
            kingdom.data.get(Ne2Const.DataKingdomLegacySlot, out string id, string.Empty);
            if (string.IsNullOrEmpty(id)) return;
            kingdom.data.get(Ne2Const.DataKingdomLegacySlotCity, out long recipient, -1L);
            if (recipient != -1L) return;
            var city = kingdom.capital;
            if (city == null || city.isRekt() || city.kingdom != kingdom) return;
            kingdom.data.get(Ne2Const.DataKingdomLegacySlotXp, out float experience, 0f);
            kingdom.data.get(Ne2Const.DataKingdomLegacySlotCost, out float cost, 0f);
            bool transferred = !state.OwnedDevNodes.Contains(id)
                && ModClass.I.CityTechnologySystem.TryImportBlueprint(city, id, experience, cost);
            kingdom.data.set(Ne2Const.DataKingdomLegacySlotCity, transferred ? city.getID() : 0L);
        }

        public static float ComputeResearchIncome(int population, float averageIntelligence)
        {
            if (population <= 0 || averageIntelligence <= 0f
                || float.IsNaN(averageIntelligence) || float.IsInfinity(averageIntelligence)) return 0f;

            return IncomePopulationScale * (population / (population + IncomePopulationHalfPoint))
                * Mathf.Sqrt(averageIntelligence / IncomeReferenceIntelligence);
        }

        public bool HasDevelopment(Kingdom kingdom, string devNodeId)
        {
            if (kingdom == null || kingdom.isRekt() || string.IsNullOrEmpty(devNodeId)) return false;
            return _adminManager.Get(kingdom)?.OwnedDevNodes.Contains(devNodeId) == true;
        }

        internal bool HasLegacyPermission(Kingdom kingdom, string id)
            => kingdom != null && !kingdom.isRekt() && _adminManager.Get(kingdom)?.LegacyPermissions.Contains(id) == true;

        internal bool HasAcademyQualification(Kingdom kingdom)
            => GetCultureOwnedNodes(kingdom)?.Contains(CivNodeLibrary.CoreScholarshipId) == true
                || HasLegacyPermission(kingdom, KingdomInstitutionsSystem.AcademyPrerequisiteDevId);

        private bool HasCivilOfficeQualification(Kingdom kingdom)
            => GetCultureOwnedNodes(kingdom)?.Contains(CivNodeLibrary.CoreBureaucracyId) == true
                || HasLegacyPermission(kingdom, "dev_civil_office");

        public bool IsPolicyUnlocked(Kingdom kingdom, KingdomDirectionPolicy policy)
            => policy == KingdomDirectionPolicy.Balanced
                || (CountLivingCities(kingdom) >= DirectionPolicyCityThreshold && HasCivilOfficeQualification(kingdom));

        public bool IsAppointmentUnlocked(Kingdom kingdom, AppointmentRoute route)
        {
            switch (route)
            {
                case AppointmentRoute.ClanRecommendation:
                    return GetCultureOwnedNodes(kingdom)?.Contains(CivNodeLibrary.CoreScriptRitesId) == true
                        || HasLegacyPermission(kingdom, "dev_royal_genealogy");
                case AppointmentRoute.MeritExam:
                    return HasCivilOfficeQualification(kingdom);
                default:
                    return true;
            }
        }

        public bool TrySetDirectionPolicy(Kingdom kingdom, KingdomDirectionPolicy policy, int currentYear, bool byPlayer)
        {
            if (kingdom == null || kingdom.isRekt()) return false;
            var state = _adminManager.Get(kingdom);
            if (state == null) return false;

            if (byPlayer && state.ManualPolicyLocked && state.LockedPolicy == policy)
            {
                SyncQualifications(kingdom, state);
                state.ManualPolicyLocked = false;
                state.SaveTo(kingdom);
                return true;
            }

            if (!IsPolicyUnlocked(kingdom, policy) || !byPlayer && (state.ManualPolicyLocked
                || state.LastPolicyChangeYear != int.MinValue && currentYear - state.LastPolicyChangeYear < AiPolicyCooldownYears))
                return false;
            SyncQualifications(kingdom, state);
            bool changed = state.DirectionPolicy != policy;
            state.DirectionPolicy = policy;
            state.LastPolicyChangeYear = currentYear;
            if (byPlayer)
            {
                state.LockedPolicy = policy;
                state.ManualPolicyLocked = true;
            }
            state.SaveTo(kingdom);
            if (changed) EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupDirectionPolicy, GetDirectionNodeId(policy), byPlayer);
            return true;
        }

        public bool TrySetAppointmentRoute(Kingdom kingdom, AppointmentRoute route, bool byPlayer)
        {
            if (kingdom == null || kingdom.isRekt()) return false;
            var state = _adminManager.Get(kingdom);
            if (state == null || !byPlayer && state.ManualAppointmentLocked) return false;

            if (byPlayer && state.ManualAppointmentLocked && state.LockedRoute == route)
            {
                SyncQualifications(kingdom, state);
                state.ManualAppointmentLocked = false;
                state.SaveTo(kingdom);
                return true;
            }

            if (!IsAppointmentUnlocked(kingdom, route)) return false;
            SyncQualifications(kingdom, state);
            bool changed = state.AppointmentRoute != route;
            state.AppointmentRoute = route;
            if (byPlayer)
            {
                state.LockedRoute = route;
                state.ManualAppointmentLocked = true;
            }
            state.SaveTo(kingdom);
            if (changed) EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupAppointmentRoute, GetAppointmentNodeId(route), byPlayer);
            return true;
        }

        public bool TrySetEnnoblementRule(Kingdom kingdom, EnnoblementRule rule, bool byPlayer = true)
        {
            if (kingdom == null || kingdom.isRekt()) return false;
            var state = _adminManager.Get(kingdom);
            if (state == null) return false;

            if (!byPlayer && state.ManualEnnoblementLocked) return false;
            if (byPlayer && state.ManualEnnoblementLocked && state.EnnoblementRule == rule)
            {
                state.ManualEnnoblementLocked = false;
                state.SaveTo(kingdom);
                return true;
            }

            bool changed = state.EnnoblementRule != rule;
            state.EnnoblementRule = rule;
            if (byPlayer) state.ManualEnnoblementLocked = true;
            int currentYear = World.world != null ? Date.getCurrentYear() : state.LastProcessedYear;
            var sci = ResolveLivingOfficer(kingdom, state.ChiefScientistActorId);
            CheckEnnoblementEligibility(kingdom, state, sci, state.ChiefScientistAppointedYear, KingdomChiefRole.ChiefScientist, currentYear);
            var cul = ResolveLivingOfficer(kingdom, state.ChiefCulturalOfficerActorId);
            CheckEnnoblementEligibility(kingdom, state, cul, state.ChiefCulturalOfficerAppointedYear, KingdomChiefRole.ChiefCulturalOfficer, currentYear);
            state.SaveTo(kingdom);
            if (changed) EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupEnnoblementRule, GetEnnoblementNodeId(rule), byPlayer);
            return true;
        }

        private void EmitManagementChanged(Kingdom kingdom, string groupId, string nodeId, bool byPlayer, bool qualification = false)
        {
            OnManagementApplied?.Invoke(kingdom, groupId, nodeId, byPlayer, qualification);
            OnManagementChanged?.Invoke(kingdom, groupId, nodeId, byPlayer);
        }

        internal KingdomDirectionPolicy EffectivePolicy(Kingdom kingdom, KingdomAdminState state)
        {
            var target = state.ManualPolicyLocked ? state.LockedPolicy : state.DirectionPolicy;
            return IsPolicyUnlocked(kingdom, target) ? target : KingdomDirectionPolicy.Balanced;
        }

        internal AppointmentRoute EffectiveRoute(Kingdom kingdom, KingdomAdminState state)
        {
            var target = state.ManualAppointmentLocked ? state.LockedRoute : state.AppointmentRoute;
            return IsAppointmentUnlocked(kingdom, target) ? target : AppointmentRoute.RoyalFirst;
        }

        private void SyncQualifications(Kingdom kingdom, KingdomAdminState state)
        {
            var policy = EffectivePolicy(kingdom, state);
            if (state.DirectionPolicy != policy)
            {
                state.DirectionPolicy = policy;
                EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupDirectionPolicy, GetDirectionNodeId(policy), false, true);
            }
            var route = EffectiveRoute(kingdom, state);
            if (state.AppointmentRoute != route)
            {
                state.AppointmentRoute = route;
                EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupAppointmentRoute, GetAppointmentNodeId(route), false, true);
            }
        }

        public static string GetDirectionNodeId(KingdomDirectionPolicy p) => p switch
        {
            KingdomDirectionPolicy.Science => "mgt_dir_knowledge",
            KingdomDirectionPolicy.Industry => "mgt_dir_industry",
            KingdomDirectionPolicy.Governance => "mgt_dir_governance",
            KingdomDirectionPolicy.Military => "mgt_dir_military",
            _ => "mgt_dir_balanced"
        };

        public static string GetAppointmentNodeId(AppointmentRoute r) => r switch
        {
            AppointmentRoute.ClanRecommendation => "mgt_app_clan",
            AppointmentRoute.MeritExam => "mgt_app_merit",
            _ => "mgt_app_royal"
        };

        public static string GetEnnoblementNodeId(EnnoblementRule r) => r switch
        {
            EnnoblementRule.OnAppointment => "mgt_enn_appoint",
            EnnoblementRule.OnTenure => "mgt_enn_tenure",
            _ => "mgt_enn_none"
        };

        public float GetAdminEfficiencyMultiplier(Kingdom kingdom)
        {
            var state = _adminManager.Get(kingdom);
            if (state == null) return 1f;
            float mult = GetAppointmentEfficiencyMultiplier(EffectiveRoute(kingdom, state));
            foreach (string id in state.OwnedDevNodes)
            {
                var node = _devLibrary.Get(id);
                if (node != null) mult += node.admin_efficiency_bonus * GetCultureMultiplier(kingdom, node);
            }
            return Mathf.Max(0.5f, mult);
        }

        public float GetGlobalLoyaltyModifier(Kingdom kingdom)
        {
            var state = _adminManager.Get(kingdom);
            if (state == null) return 0f;
            float loyalty = GetAppointmentLoyaltyModifier(EffectiveRoute(kingdom, state));
            foreach (string id in state.OwnedDevNodes)
            {
                var node = _devLibrary.Get(id);
                if (node != null) loyalty += node.loyalty_bonus * GetCultureMultiplier(kingdom, node);
            }
            return loyalty;
        }

        public float GetResearchSpeedMultiplier(Kingdom kingdom)
        {
            var state = _adminManager.Get(kingdom);
            if (state == null) return 1f;
            float mult = 1f;
            foreach (string id in state.OwnedDevNodes)
            {
                var node = _devLibrary.Get(id);
                if (node != null) mult += node.research_speed_bonus * GetCultureMultiplier(kingdom, node);
            }
            return mult;
        }

        public static float GetAppointmentLoyaltyModifier(AppointmentRoute route)
        {
            switch (route)
            {
                case AppointmentRoute.RoyalFirst: return 4f;
                case AppointmentRoute.ClanRecommendation: return 2f;
                case AppointmentRoute.MeritExam: return -4f;
                default: return 0f;
            }
        }

        private static float GetCultureMultiplier(Kingdom kingdom, KingdomDevNodeAsset node)
            => ModClass.I?.CivTreeSystem?.GetTagMultiplier(kingdom.culture, node.tag_ids) ?? 1f;

        public static float GetAppointmentEfficiencyMultiplier(AppointmentRoute route)
        {
            switch (route)
            {
                case AppointmentRoute.RoyalFirst: return 0.95f;
                case AppointmentRoute.ClanRecommendation: return 1.00f;
                case AppointmentRoute.MeritExam: return 1.15f;
                default: return 1.00f;
            }
        }

        public static Actor ResolveLivingOfficer(Kingdom kingdom, long actorId)
        {
            if (kingdom == null || kingdom.isRekt() || actorId < 0L || World.world?.units == null) return null;
            var actor = World.world.units.get(actorId);
            if (actor == null || actor.isRekt() || !actor.isAlive() || actor.kingdom != kingdom) return null;
            if (kingdom.king == actor) return null;
            return actor;
        }

        public static Actor SelectChiefCandidate(
            Kingdom kingdom,
            AppointmentRoute route,
            KingdomChiefRole role,
            long excludeActorId,
            ClanAffairsSystem clanSystem = null)
            => SelectChiefCandidate(kingdom, route, role, excludeActorId, clanSystem, out _);

        private static Actor SelectChiefCandidate(Kingdom kingdom, AppointmentRoute route, KingdomChiefRole role,
            long excludeActorId, ClanAffairsSystem clanSystem, out Actor recommender)
        {
            recommender = null;
            if (kingdom == null || kingdom.isRekt() || kingdom.cities == null) return null;
            var royalClan = kingdom.getKingClan();
            var resolvedClanSys = clanSystem ?? ModClass.I?.ClanAffairsSystem;

            Actor best = null;
            float bestScore = float.MinValue;

            foreach (var city in kingdom.cities)
            {
                if (city == null || city.isRekt() || city.kingdom != kingdom || city.units == null) continue;
                Actor nominee = null;
                float localScore = float.MinValue;
                foreach (var u in city.units)
                {
                    if (u == null || u.isRekt() || !u.isAlive() || !u.isAdult()) continue;
                    if (u.kingdom != kingdom || u.city != city || u == kingdom.king || u.getID() == excludeActorId) continue;

                    float competency = role == KingdomChiefRole.ChiefScientist
                        ? u.intelligence * 2f + u.stewardship * 0.5f
                        : u.intelligence * 1.2f + u.diplomacy * 1.3f + u.stewardship * 0.5f;

                    float clanInfluence = u.hasClan() && resolvedClanSys != null
                        ? resolvedClanSys.GetClanInfluence(u.clan)
                        : 0f;

                    float routeBonus = 0f;
                    if (route == AppointmentRoute.RoyalFirst)
                    {
                        if (royalClan != null && u.clan == royalClan) routeBonus = 1000f + clanInfluence * 0.5f;
                        else if (u.hasClan()) routeBonus = 260f + clanInfluence * 1.5f;
                    }
                    else if (route == AppointmentRoute.ClanRecommendation)
                    {
                        if (u.hasClan()) routeBonus = 650f + clanInfluence * 4.5f;
                    }

                    float score = routeBonus + competency;
                    if (score > localScore)
                    {
                        localScore = score;
                        nominee = u;
                    }
                }
                if (nominee == null || localScore <= bestScore) continue;
                best = nominee;
                bestScore = localScore;
                var leader = city.leader;
                recommender = leader != null && !leader.isRekt() && leader.isAlive() && leader.city == city
                    && leader.kingdom == kingdom && leader != nominee && leader != kingdom.king ? leader : null;
            }

            return best;
        }

        private void SyncDirectionPolicy(
            Kingdom kingdom,
            KingdomAdminState state,
            Actor king,
            bool kingChanged,
            int cityCount,
            bool isAtWar,
            int currentYear)
        {
            if (king == null || state.ManualPolicyLocked) return;

            bool cooldownReady = state.LastPolicyChangeYear == int.MinValue
                || currentYear - state.LastPolicyChangeYear >= AiPolicyCooldownYears;

            if (cityCount < DirectionPolicyCityThreshold || !HasCivilOfficeQualification(kingdom)) return;
            if (kingChanged || cooldownReady)
            {
                var nextPolicy = EvaluateKingDirectionPolicy(kingdom, state, king, isAtWar);
                if (nextPolicy != state.DirectionPolicy)
                {
                    state.DirectionPolicy = nextPolicy;
                    EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupDirectionPolicy, GetDirectionNodeId(nextPolicy), false);
                }
                state.LastPolicyChangeYear = currentYear;
            }
        }

        private void SyncOfficialsAi(
            Kingdom kingdom,
            KingdomAdminState state,
            Actor king,
            bool kingChanged,
            int cityCount,
            int currentYear)
        {
            if (king == null || state.ManualAppointmentLocked && state.ManualEnnoblementLocked) return;

            bool cooldownReady = state.LastNobleDecisionYear == int.MinValue
                || currentYear - state.LastNobleDecisionYear >= NobleDecisionCooldownYears;
            if (!kingChanged && !cooldownReady) return;

            var royalClan = kingdom.getKingClan();
            int royalAdults = 0;
            _nonRoyalClansScratch.Clear();
            for (int i = 0; i < _membersBuffer.Count; i++)
            {
                var u = _membersBuffer[i];
                if (!u.isAdult() || !u.hasClan() || u.clan.isRekt()) continue;
                if (royalClan != null && u.clan == royalClan)
                    royalAdults++;
                else
                    _nonRoyalClansScratch.Add(u.clan);
            }

            float nonRoyalInfluenceSum = 0f;
            if (_clanSystem != null)
            {
                foreach (var c in _nonRoyalClansScratch)
                    nonRoyalInfluenceSum += _clanSystem.GetClanInfluence(c);
            }
            int totalClanCount = (royalClan != null && !royalClan.isRekt() ? 1 : 0) + _nonRoyalClansScratch.Count;
            _nonRoyalClansScratch.Clear();

            if (!state.ManualAppointmentLocked)
            {
                var nextApp = EvaluateKingAppointmentRoute(kingdom, king, state.AppointmentRoute, royalAdults, nonRoyalInfluenceSum);
                if (nextApp != state.AppointmentRoute)
                {
                    state.AppointmentRoute = nextApp;
                    EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupAppointmentRoute, GetAppointmentNodeId(nextApp), false);
                }
            }

            if (!state.ManualEnnoblementLocked)
            {
                var nextEnn = EvaluateKingEnnoblementRule(king, state.EnnoblementRule, state.AppointmentRoute, totalClanCount, cityCount);
                if (nextEnn != state.EnnoblementRule)
                {
                    state.EnnoblementRule = nextEnn;
                    EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupEnnoblementRule, GetEnnoblementNodeId(nextEnn), false);
                }
            }

            state.LastNobleDecisionYear = currentYear;
        }

        private KingdomDirectionPolicy EvaluateKingDirectionPolicy(
            Kingdom kingdom,
            KingdomAdminState state,
            Actor king,
            bool isAtWar)
        {
            int kInt = king != null ? Mathf.Max(1, king.intelligence) : 6;
            int kStew = king != null ? Mathf.Max(1, king.stewardship) : 6;
            int kDip = king != null ? Mathf.Max(1, king.diplomacy) : 6;
            int kWar = king != null ? Mathf.Max(1, king.warfare) : 6;

            float avgNonCapLoyalty = ComputeAverageNonCapitalLoyalty(kingdom);

            float wBalanced = 10f + (kInt + kStew + kDip + kWar) * 0.35f;
            float wScience = 6f + kInt * 2.1f;
            float wIndustry = 6f + kStew * 1.9f;
            float wGovernance = 6f + (kStew + kDip) * 1.3f;
            float wMilitary = 6f + kWar * 2.2f;

            if (king != null)
            {
                if (king.hasTrait("genius") || king.hasTrait("wise")) wScience *= 2.3f;
                if (king.hasTrait("stupid")) wScience *= 0.3f;
                if (king.hasTrait("miner") || king.hasTrait("greedy")) wIndustry *= 1.9f;
                if (king.hasTrait("honest")) wGovernance *= 1.8f;
                if (king.hasTrait("content") || king.hasTrait("peaceful"))
                {
                    wBalanced *= 1.7f;
                    wMilitary *= 0.45f;
                }
                if (king.hasTrait("ambitious") || king.hasTrait("hotheaded") || king.hasTrait("evil"))
                    wMilitary *= 2.2f;
            }

            if (isAtWar) wMilitary *= 2.2f;
            if (avgNonCapLoyalty < 5f) wGovernance *= 1.75f;
            if (_institutions != null && _institutions.IsAcademyEstablished(kingdom)) wScience *= 1.25f;

            // Mild inertia toward active policy so kingdoms do not oscillate randomly without cause
            switch (state.DirectionPolicy)
            {
                case KingdomDirectionPolicy.Balanced: wBalanced *= 1.15f; break;
                case KingdomDirectionPolicy.Science: wScience *= 1.20f; break;
                case KingdomDirectionPolicy.Industry: wIndustry *= 1.20f; break;
                case KingdomDirectionPolicy.Governance: wGovernance *= 1.20f; break;
                case KingdomDirectionPolicy.Military: wMilitary *= 1.20f; break;
            }

            KingdomDirectionPolicy[] options =
            {
                KingdomDirectionPolicy.Balanced,
                KingdomDirectionPolicy.Science,
                KingdomDirectionPolicy.Industry,
                KingdomDirectionPolicy.Governance,
                KingdomDirectionPolicy.Military
            };
            float[] raw = { wBalanced, wScience, wIndustry, wGovernance, wMilitary };
            return DrawQuadraticChoice(options, raw);
        }

        private AppointmentRoute EvaluateKingAppointmentRoute(
            Kingdom kingdom,
            Actor king,
            AppointmentRoute currentRoute,
            int royalAdults,
            float nonRoyalInfluenceSum)
        {
            int kInt = king != null ? Mathf.Max(1, king.intelligence) : 6;
            int kStew = king != null ? Mathf.Max(1, king.stewardship) : 6;
            int kDip = king != null ? Mathf.Max(1, king.diplomacy) : 6;

            float wRoyal = 12f + Mathf.Min(20f, royalAdults * 2.2f);
            if (royalAdults <= 2) wRoyal *= 0.55f;
            if (king != null && (king.hasTrait("paranoid") || king.hasTrait("greedy") || king.hasTrait("evil")))
                wRoyal *= 2.1f;

            var routes = new List<AppointmentRoute>(3) { AppointmentRoute.RoyalFirst };
            var raw = new List<float>(3) { wRoyal };

            if (IsAppointmentUnlocked(kingdom, AppointmentRoute.ClanRecommendation))
            {
                float wClan = 8f + kDip * 1.1f + Mathf.Min(35f, nonRoyalInfluenceSum * 0.35f);
                if (nonRoyalInfluenceSum < 5f) wClan *= 0.55f;
                if (king != null && (king.hasTrait("content") || king.hasTrait("deceitful") || king.hasTrait("attractive")))
                    wClan *= 1.85f;
                routes.Add(AppointmentRoute.ClanRecommendation);
                raw.Add(wClan);
            }

            if (IsAppointmentUnlocked(kingdom, AppointmentRoute.MeritExam))
            {
                float wMerit = 8f + (kInt * 1.5f + kStew * 1.0f);
                if (king != null)
                {
                    if (king.hasTrait("genius") || king.hasTrait("wise") || king.hasTrait("honest")) wMerit *= 2.3f;
                    if (king.hasTrait("ambitious") && kInt >= 10) wMerit *= 1.6f;
                    if (king.hasTrait("stupid")) wMerit *= 0.4f;
                }
                routes.Add(AppointmentRoute.MeritExam);
                raw.Add(wMerit);
            }

            for (int i = 0; i < routes.Count; i++)
            {
                if (routes[i] == currentRoute) raw[i] *= 1.2f;
            }

            return DrawQuadraticChoice(routes.ToArray(), raw.ToArray());
        }

        private static EnnoblementRule EvaluateKingEnnoblementRule(
            Actor king,
            EnnoblementRule currentRule,
            AppointmentRoute route,
            int clanCount,
            int cityCount)
        {
            float wNone = 8f + Mathf.Max(0, clanCount - cityCount) * 4f;
            float wAppoint = 8f + (clanCount <= 1 ? 10f : 0f);
            float wTenure = 14f;

            if (route == AppointmentRoute.MeritExam)
            {
                wTenure *= 1.35f;
                wAppoint *= 1.25f;
            }
            else if (route == AppointmentRoute.RoyalFirst)
            {
                wNone *= 1.45f;
            }

            if (king != null)
            {
                if (king.hasTrait("greedy") || king.hasTrait("paranoid") || king.hasTrait("evil"))
                    wNone *= 2.2f;
                if (king.hasTrait("ambitious") || king.hasTrait("lustful"))
                    wAppoint *= 1.95f;
                if (king.hasTrait("honest") || king.hasTrait("wise") || king.hasTrait("content"))
                    wTenure *= 1.8f;
            }

            switch (currentRule)
            {
                case EnnoblementRule.None: wNone *= 1.2f; break;
                case EnnoblementRule.OnAppointment: wAppoint *= 1.2f; break;
                case EnnoblementRule.OnTenure: wTenure *= 1.2f; break;
            }

            EnnoblementRule[] rules =
            {
                EnnoblementRule.None,
                EnnoblementRule.OnAppointment,
                EnnoblementRule.OnTenure
            };
            float[] raw = { wNone, wAppoint, wTenure };
            return DrawQuadraticChoice(rules, raw);
        }

        private static T DrawQuadraticChoice<T>(T[] options, float[] rawScores)
        {
            float total = 0f;
            var weights = new float[options.Length];
            for (int i = 0; i < options.Length; i++)
            {
                float s = Mathf.Max(0.1f, rawScores[i]);
                float w = s * s;
                weights[i] = w;
                total += w;
            }

            float roll = Randy.randomFloat(0f, total);
            for (int i = 0; i < options.Length; i++)
            {
                if (roll <= weights[i]) return options[i];
                roll -= weights[i];
            }
            return options[0];
        }

        private static float ComputeAverageNonCapitalLoyalty(Kingdom kingdom)
        {
            if (kingdom?.cities == null) return 50f;
            int count = 0;
            float sum = 0f;
            foreach (var c in kingdom.cities)
            {
                if (c == null || c.isRekt() || c.isCapitalCity()) continue;
                count++;
                sum += c.getCachedLoyalty();
            }
            return count > 0 ? sum / count : 50f;
        }

        private void SyncChiefOfficers(Kingdom kingdom, KingdomAdminState state, int totalPop, int currentYear)
        {
            bool academyOpen = _institutions != null
                ? _institutions.IsAcademyEstablished(kingdom, totalPop)
                : (HasAcademyQualification(kingdom) && totalPop >= AcademyPopulationThreshold);
            bool libraryOpen = CountLibraries(kingdom.capital) > 0;

            SyncChief(kingdom, state, KingdomChiefRole.ChiefScientist, academyOpen, currentYear,
                ref state.ChiefScientistActorId, ref state.ChiefScientistAppointedYear, state.ChiefCulturalOfficerActorId);
            SyncChief(kingdom, state, KingdomChiefRole.ChiefCulturalOfficer, libraryOpen, currentYear,
                ref state.ChiefCulturalOfficerActorId, ref state.ChiefCulturalOfficerAppointedYear, state.ChiefScientistActorId);
        }

        private void SyncChief(Kingdom kingdom, KingdomAdminState state, KingdomChiefRole role, bool open,
            int year, ref long actorId, ref int appointedYear, long otherOfficerId)
        {
            long previous = actorId;
            Actor recommender = null;
            var officer = open ? ResolveLivingOfficer(kingdom, actorId) : null;
            if (officer == null && previous >= 0L)
            {
                actorId = -1L;
                appointedYear = int.MinValue;
            }
            else if (open && officer == null)
            {
                officer = SelectChiefCandidate(kingdom, state.AppointmentRoute, role, otherOfficerId, _clanSystem, out recommender);
                if (officer == null) return;
                actorId = officer.getID();
                appointedYear = year;
            }
            if (previous != actorId) OnChiefChanged?.Invoke(kingdom, officer, role, year, recommender);
            CheckEnnoblementEligibility(kingdom, state, officer, appointedYear, role, year);
        }

        private void CheckEnnoblementEligibility(
            Kingdom kingdom,
            KingdomAdminState state,
            Actor officer,
            int appointedYear,
            KingdomChiefRole role,
            int currentYear)
        {
            if (officer == null || officer.hasClan() || state.EnnoblementRule == EnnoblementRule.None) return;
            long id = officer.getID();
            if (state.EnnobledChiefIds.Contains(id)) return;

            bool eligible = state.EnnoblementRule == EnnoblementRule.OnAppointment
                || (state.EnnoblementRule == EnnoblementRule.OnTenure
                    && appointedYear != int.MinValue
                    && currentYear - appointedYear >= EnnoblementTenureYears);

            if (!eligible) return;
            OnCommonerChiefEligibleForEnnoblement?.Invoke(kingdom, officer, role);
            if (officer.hasClan() || OnCommonerChiefEligibleForEnnoblement == null)
            {
                state.EnnobledChiefIds.Add(id);
            }
        }

        private HashSet<string> GetCultureOwnedNodes(Kingdom kingdom)
        {
            if (kingdom?.culture == null || kingdom.culture.isRekt() || _civManager == null) return null;
            return _civManager.Get(kingdom.culture)?.OwnedNodes;
        }

        private static int CollectLivingMembers(Kingdom kingdom, List<Actor> buffer)
        {
            buffer.Clear();
            if (kingdom?.cities == null) return 0;
            foreach (var c in kingdom.cities)
            {
                if (c == null || c.isRekt() || c.units == null) continue;
                foreach (var u in c.units)
                {
                    if (u != null && !u.isRekt() && u.isAlive()) buffer.Add(u);
                }
            }
            return buffer.Count;
        }

        public static int CountLivingCities(Kingdom kingdom)
        {
            if (kingdom?.cities == null) return 0;
            int count = 0;
            foreach (var c in kingdom.cities)
            {
                if (c != null && !c.isRekt()) count++;
            }
            return count;
        }

        public static int CountTotalPopulation(Kingdom kingdom)
        {
            if (kingdom?.cities == null) return 0;
            int pop = 0;
            foreach (var c in kingdom.cities)
            {
                if (c != null && !c.isRekt() && c.units != null) pop += c.units.Count;
            }
            return pop;
        }

        public static int CountLibraries(City city)
        {
            if (city == null || city.isRekt() || city.buildings == null) return 0;
            int count = 0;
            foreach (var b in city.buildings)
            {
                if (b != null && b.asset != null && !b.isUnderConstruction() && b.asset.type == "type_library")
                    count++;
            }
            return count;
        }
    }
}
