using System;
using System.Collections.Generic;
using NewEra2.Civilization;
using NewEra2.Clans;
using NewEra2.Core;
using UnityEngine;

namespace NewEra2.KingdomManagement
{
    /// <summary>
    /// Plan 1.3 core engine driving:
    /// 1. Kingdom Development (1.0-style single-slot automatic research + two-round pool draw, gated by Civilization Tree);
    /// 2. Civil Affairs (Direction Policy + Wartime Mobilization);
    /// 3. Noble Politics (Appointment Route, global loyalty/efficiency modifiers, Ennoblement Rule, Chief Officer lifecycle).
    /// </summary>
    public sealed class KingdomAdminSystem
    {
        public const int DirectionPolicyCityThreshold = 3;
        public const int AcademyPopulationThreshold = 30;
        public const int EnnoblementTenureYears = 10;
        public const int AiPolicyCooldownYears = 5;
        public const int NobleDecisionCooldownYears = 8;

        // 1.0 ResearchIncome constants migrated to Kingdom Development
        public const float IncomePopulationScale = 170f;
        public const float IncomePopulationHalfPoint = 25f;
        public const float IncomeReferenceIntelligence = 8f;

        private readonly KingdomDevLibrary _devLibrary;
        private readonly KingdomAdminManager _adminManager;
        private readonly CivTreeManager _civManager;
        private readonly KingdomDevPool _pool = new KingdomDevPool();
        private readonly List<Actor> _membersBuffer = new List<Actor>();
        private KingdomInstitutionsSystem _institutions;
        private ClanAffairsSystem _clanSystem;

        public event Action<Kingdom, KingdomDevNodeAsset> OnKingdomDevCompleted;
        public event Action<Kingdom, Actor, KingdomChiefRole> OnCommonerChiefEligibleForEnnoblement;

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

            int cityCount = CountLivingCities(kingdom);
            int totalPop = CollectLivingMembers(kingdom, _membersBuffer);
            bool isAtWar = kingdom.hasEnemies();
            var king = kingdom.king != null && !kingdom.king.isRekt() && kingdom.king.isAlive() ? kingdom.king : null;
            long kingId = king != null ? king.getID() : -1L;
            bool kingChanged = king != null && kingId != state.LastDecisionKingId;

            // 1. Civil Affairs: King-driven Direction Policy & Wartime Mobilization
            SyncCivilAffairs(kingdom, state, king, kingChanged, cityCount, totalPop, isAtWar, currentYear);

            // 2. Noble Politics: King-driven Appointment Route & Ennoblement Rule + Chief Officer lifecycle
            SyncNoblePoliticsAi(kingdom, state, king, kingChanged, cityCount, currentYear);
            SyncChiefOfficers(kingdom, state, totalPop, currentYear);

            if (king != null)
                state.LastDecisionKingId = kingId;

            // 3. Kingdom Development: 1.0-style single-slot automatic research & two-round draw
            AdvanceKingdomDevelopment(kingdom, state, totalPop);

            state.LastProcessedYear = currentYear;
            state.SaveTo(kingdom);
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
            var state = _adminManager.Get(kingdom);
            return state != null && state.OwnedDevNodes.Contains(devNodeId);
        }

        public bool TrySetDirectionPolicy(Kingdom kingdom, KingdomDirectionPolicy policy, int currentYear, bool byPlayer)
        {
            if (kingdom == null || kingdom.isRekt()) return false;
            var state = _adminManager.Get(kingdom);
            if (state == null) return false;

            int cityCount = CountLivingCities(kingdom);
            if (policy != KingdomDirectionPolicy.Balanced && cityCount < DirectionPolicyCityThreshold)
                return false;

            if (!byPlayer && state.LastPolicyChangeYear != int.MinValue && currentYear - state.LastPolicyChangeYear < AiPolicyCooldownYears)
                return false;

            if (byPlayer && state.ManualPolicyLocked && state.DirectionPolicy == policy)
            {
                state.ManualPolicyLocked = false;
                state.SaveTo(kingdom);
                return true;
            }

            state.DirectionPolicy = policy;
            state.LastPolicyChangeYear = currentYear;
            if (byPlayer) state.ManualPolicyLocked = true;
            state.SaveTo(kingdom);
            return true;
        }

        public bool TrySetWartimeMobilization(Kingdom kingdom, WartimeMobilizationMode mode, bool byPlayer = true)
        {
            if (kingdom == null || kingdom.isRekt()) return false;
            var state = _adminManager.Get(kingdom);
            if (state == null) return false;

            if (!kingdom.hasEnemies())
            {
                state.WartimeMobilization = WartimeMobilizationMode.None;
                state.ManualMobilizationLocked = false;
                state.SaveTo(kingdom);
                return false;
            }

            if (mode == WartimeMobilizationMode.None) return false;

            if (byPlayer && state.ManualMobilizationLocked && state.WartimeMobilization == mode)
            {
                state.ManualMobilizationLocked = false;
                state.SaveTo(kingdom);
                return true;
            }

            state.WartimeMobilization = mode;
            if (byPlayer) state.ManualMobilizationLocked = true;
            state.SaveTo(kingdom);
            return true;
        }

        public bool TrySetAppointmentRoute(Kingdom kingdom, AppointmentRoute route, bool byPlayer)
        {
            if (kingdom == null || kingdom.isRekt()) return false;
            var state = _adminManager.Get(kingdom);
            if (state == null) return false;

            if (byPlayer && state.ManualAppointmentLocked && state.AppointmentRoute == route)
            {
                state.ManualAppointmentLocked = false;
                state.SaveTo(kingdom);
                return true;
            }

            state.AppointmentRoute = route;
            if (byPlayer) state.ManualAppointmentLocked = true;
            state.SaveTo(kingdom);
            return true;
        }

        public bool TrySetEnnoblementRule(Kingdom kingdom, EnnoblementRule rule, bool byPlayer = true)
        {
            if (kingdom == null || kingdom.isRekt()) return false;
            var state = _adminManager.Get(kingdom);
            if (state == null) return false;

            if (byPlayer && state.ManualEnnoblementLocked && state.EnnoblementRule == rule)
            {
                state.ManualEnnoblementLocked = false;
                state.SaveTo(kingdom);
                return true;
            }

            state.EnnoblementRule = rule;
            if (byPlayer) state.ManualEnnoblementLocked = true;
            int currentYear = World.world != null ? Date.getCurrentYear() : state.LastProcessedYear;
            var sci = ResolveLivingOfficer(kingdom, state.ChiefScientistActorId);
            CheckEnnoblementEligibility(kingdom, state, sci, state.ChiefScientistAppointedYear, KingdomChiefRole.ChiefScientist, currentYear);
            var cul = ResolveLivingOfficer(kingdom, state.ChiefCulturalOfficerActorId);
            CheckEnnoblementEligibility(kingdom, state, cul, state.ChiefCulturalOfficerAppointedYear, KingdomChiefRole.ChiefCulturalOfficer, currentYear);
            state.SaveTo(kingdom);
            return true;
        }

        public float GetAdminEfficiencyMultiplier(Kingdom kingdom)
        {
            var state = _adminManager.Get(kingdom);
            if (state == null) return 1f;
            float mult = GetAppointmentEfficiencyMultiplier(state.AppointmentRoute);
            foreach (string id in state.OwnedDevNodes)
            {
                var node = _devLibrary.Get(id);
                if (node != null) mult += node.admin_efficiency_bonus;
            }
            return Mathf.Max(0.5f, mult);
        }

        public float GetGlobalLoyaltyModifier(Kingdom kingdom)
        {
            var state = _adminManager.Get(kingdom);
            if (state == null) return 0f;
            float loyalty = GetAppointmentLoyaltyModifier(state.AppointmentRoute)
                + GetMobilizationLoyaltyModifier(state.WartimeMobilization);
            foreach (string id in state.OwnedDevNodes)
            {
                var node = _devLibrary.Get(id);
                if (node != null) loyalty += node.loyalty_bonus;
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
                if (node != null) mult += node.research_speed_bonus;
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

        public static float GetMobilizationLoyaltyModifier(WartimeMobilizationMode mode)
        {
            switch (mode)
            {
                case WartimeMobilizationMode.TotalWar: return -4f;
                case WartimeMobilizationMode.WarEconomy: return -2f;
                case WartimeMobilizationMode.HomeDefense: return 3f;
                default: return 0f;
            }
        }

        public static float GetPolicyNodeWeightMultiplier(KingdomDirectionPolicy policy, KingdomDevNodeAsset node)
        {
            if (node == null || policy == KingdomDirectionPolicy.Balanced) return 1.00f;
            switch (policy)
            {
                case KingdomDirectionPolicy.Science:
                    return HasAnyTag(node, KingdomDevTagLibrary.Research, KingdomDevTagLibrary.Knowledge, KingdomDevTagLibrary.Inheritance)
                        ? 1.50f : 0.90f;
                case KingdomDirectionPolicy.Industry:
                    return HasAnyTag(node, KingdomDevTagLibrary.Smelting, KingdomDevTagLibrary.Mining, KingdomDevTagLibrary.Craft,
                        KingdomDevTagLibrary.Construction, KingdomDevTagLibrary.Engineering, KingdomDevTagLibrary.Agriculture)
                        ? 1.50f : 0.90f;
                case KingdomDirectionPolicy.Governance:
                    return HasAnyTag(node, KingdomDevTagLibrary.Administration, KingdomDevTagLibrary.Diplomacy,
                        KingdomDevTagLibrary.Settlement, KingdomDevTagLibrary.Lifestyle, KingdomDevTagLibrary.Ideology)
                        ? 1.50f : 0.90f;
                case KingdomDirectionPolicy.Military:
                    return HasAnyTag(node, KingdomDevTagLibrary.Military, KingdomDevTagLibrary.War, KingdomDevTagLibrary.Blueprint)
                        ? 1.50f : 0.90f;
                default:
                    return 1.00f;
            }
        }

        public static float GetMobilizationNodeWeightMultiplier(WartimeMobilizationMode mode, KingdomDevNodeAsset node)
        {
            if (node == null || mode == WartimeMobilizationMode.None || mode == WartimeMobilizationMode.StandardLevy)
                return 1.00f;

            switch (mode)
            {
                case WartimeMobilizationMode.TotalWar:
                    if (HasAnyTag(node, KingdomDevTagLibrary.Military, KingdomDevTagLibrary.War, KingdomDevTagLibrary.Smelting, KingdomDevTagLibrary.Craft))
                        return 1.45f;
                    if (HasAnyTag(node, KingdomDevTagLibrary.Lifestyle, KingdomDevTagLibrary.Culture))
                        return 0.70f;
                    return 0.95f;
                case WartimeMobilizationMode.WarEconomy:
                    if (HasAnyTag(node, KingdomDevTagLibrary.Mining, KingdomDevTagLibrary.Smelting, KingdomDevTagLibrary.Craft, KingdomDevTagLibrary.Engineering))
                        return 1.45f;
                    if (HasAnyTag(node, KingdomDevTagLibrary.Research, KingdomDevTagLibrary.Ideology))
                        return 0.85f;
                    return 1.00f;
                case WartimeMobilizationMode.HomeDefense:
                    if (HasAnyTag(node, KingdomDevTagLibrary.Construction, KingdomDevTagLibrary.Settlement, KingdomDevTagLibrary.Agriculture,
                        KingdomDevTagLibrary.Administration, KingdomDevTagLibrary.Lifestyle))
                        return 1.35f;
                    return 0.95f;
                default:
                    return 1.00f;
            }
        }

        private static bool HasAnyTag(KingdomDevNodeAsset node, params string[] tagIds)
        {
            for (int i = 0; i < tagIds.Length; i++)
            {
                if (node.HasTag(tagIds[i])) return true;
            }
            return false;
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
        {
            if (kingdom == null || kingdom.isRekt() || kingdom.cities == null) return null;
            var royalClan = kingdom.getKingClan();
            var resolvedClanSys = clanSystem ?? ModClass.I?.ClanAffairsSystem;

            Actor best = null;
            float bestScore = float.MinValue;

            foreach (var city in kingdom.cities)
            {
                if (city == null || city.isRekt() || city.units == null) continue;
                foreach (var u in city.units)
                {
                    if (u == null || u.isRekt() || !u.isAlive() || !u.isAdult()) continue;
                    if (u == kingdom.king || u.getID() == excludeActorId) continue;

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
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = u;
                    }
                }
            }

            return best;
        }

        private void SyncCivilAffairs(
            Kingdom kingdom,
            KingdomAdminState state,
            Actor king,
            bool kingChanged,
            int cityCount,
            int totalPop,
            bool isAtWar,
            int currentYear)
        {
            if (cityCount < DirectionPolicyCityThreshold)
            {
                state.DirectionPolicy = KingdomDirectionPolicy.Balanced;
            }
            else if (!state.ManualPolicyLocked)
            {
                bool cooldownReady = state.LastPolicyChangeYear == int.MinValue
                    || currentYear - state.LastPolicyChangeYear >= AiPolicyCooldownYears;
                if (kingChanged || cooldownReady)
                {
                    state.DirectionPolicy = EvaluateKingDirectionPolicy(kingdom, state, king, isAtWar);
                    state.LastPolicyChangeYear = currentYear;
                }
            }

            if (!isAtWar)
            {
                state.WartimeMobilization = WartimeMobilizationMode.None;
                state.ManualMobilizationLocked = false;
            }
            else if (!state.ManualMobilizationLocked)
            {
                if (state.WartimeMobilization == WartimeMobilizationMode.None || kingChanged || (currentYear % 3 == 0))
                {
                    state.WartimeMobilization = EvaluateKingWartimeMobilization(kingdom, state, king, totalPop);
                }
            }
        }

        private void SyncNoblePoliticsAi(
            Kingdom kingdom,
            KingdomAdminState state,
            Actor king,
            bool kingChanged,
            int cityCount,
            int currentYear)
        {
            bool cooldownReady = state.LastNobleDecisionYear == int.MinValue
                || currentYear - state.LastNobleDecisionYear >= NobleDecisionCooldownYears;
            if (!kingChanged && !cooldownReady) return;

            var royalClan = kingdom.getKingClan();
            int royalAdults = 0;
            var nonRoyalClans = new HashSet<Clan>();
            for (int i = 0; i < _membersBuffer.Count; i++)
            {
                var u = _membersBuffer[i];
                if (!u.isAdult() || !u.hasClan() || u.clan.isRekt()) continue;
                if (royalClan != null && u.clan == royalClan)
                    royalAdults++;
                else
                    nonRoyalClans.Add(u.clan);
            }

            float nonRoyalInfluenceSum = 0f;
            if (_clanSystem != null)
            {
                foreach (var c in nonRoyalClans)
                    nonRoyalInfluenceSum += _clanSystem.GetClanInfluence(c);
            }
            int totalClanCount = (royalClan != null && !royalClan.isRekt() ? 1 : 0) + nonRoyalClans.Count;

            if (!state.ManualAppointmentLocked)
            {
                state.AppointmentRoute = EvaluateKingAppointmentRoute(king, state.AppointmentRoute, royalAdults, nonRoyalInfluenceSum);
            }

            if (!state.ManualEnnoblementLocked)
            {
                state.EnnoblementRule = EvaluateKingEnnoblementRule(king, state.EnnoblementRule, state.AppointmentRoute, totalClanCount, cityCount);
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

        private static WartimeMobilizationMode EvaluateKingWartimeMobilization(
            Kingdom kingdom,
            KingdomAdminState state,
            Actor king,
            int ownPop)
        {
            int enemyPop = ComputeEnemyPopulation(kingdom);
            float pressure = ownPop > 0 ? (float)enemyPop / ownPop : 1f;

            int kWar = king != null ? Mathf.Max(1, king.warfare) : 6;
            int kStew = king != null ? Mathf.Max(1, king.stewardship) : 6;

            float wStandard = 14f;
            float wTotal = 6f + kWar * 1.4f + Mathf.Clamp(pressure, 0.5f, 2.5f) * 8f;
            float wEconomy = 7f + kStew * 1.6f;
            float wDefense = 7f + Mathf.Clamp(pressure, 0.5f, 2.5f) * 7f;

            if (king != null)
            {
                if (king.hasTrait("hotheaded") || king.hasTrait("ambitious") || king.hasTrait("evil"))
                    wTotal *= 2.2f;
                if (king.hasTrait("peaceful") || king.hasTrait("paranoid") || king.hasTrait("content"))
                {
                    wDefense *= 2.1f;
                    wTotal *= 0.45f;
                }
                if (king.hasTrait("miner") || king.hasTrait("greedy") || king.hasTrait("wise"))
                    wEconomy *= 1.8f;
            }

            if (pressure < 0.75f)
            {
                wStandard *= 1.8f;
                wTotal *= 0.6f;
            }

            if (state.WartimeMobilization != WartimeMobilizationMode.None)
            {
                switch (state.WartimeMobilization)
                {
                    case WartimeMobilizationMode.StandardLevy: wStandard *= 1.2f; break;
                    case WartimeMobilizationMode.TotalWar: wTotal *= 1.2f; break;
                    case WartimeMobilizationMode.WarEconomy: wEconomy *= 1.2f; break;
                    case WartimeMobilizationMode.HomeDefense: wDefense *= 1.2f; break;
                }
            }

            WartimeMobilizationMode[] modes =
            {
                WartimeMobilizationMode.StandardLevy,
                WartimeMobilizationMode.TotalWar,
                WartimeMobilizationMode.WarEconomy,
                WartimeMobilizationMode.HomeDefense
            };
            float[] raw = { wStandard, wTotal, wEconomy, wDefense };
            return DrawQuadraticChoice(modes, raw);
        }

        private static AppointmentRoute EvaluateKingAppointmentRoute(
            Actor king,
            AppointmentRoute currentRoute,
            int royalAdults,
            float nonRoyalInfluenceSum)
        {
            int kInt = king != null ? Mathf.Max(1, king.intelligence) : 6;
            int kStew = king != null ? Mathf.Max(1, king.stewardship) : 6;
            int kDip = king != null ? Mathf.Max(1, king.diplomacy) : 6;

            float wRoyal = 12f + Mathf.Min(20f, royalAdults * 2.2f);
            float wClan = 8f + kDip * 1.1f + Mathf.Min(35f, nonRoyalInfluenceSum * 0.35f);
            float wMerit = 8f + (kInt * 1.5f + kStew * 1.0f);

            if (royalAdults <= 2) wRoyal *= 0.55f;
            if (nonRoyalInfluenceSum < 5f) wClan *= 0.55f;

            if (king != null)
            {
                if (king.hasTrait("paranoid") || king.hasTrait("greedy") || king.hasTrait("evil"))
                    wRoyal *= 2.1f;
                if (king.hasTrait("content") || king.hasTrait("deceitful") || king.hasTrait("attractive"))
                    wClan *= 1.85f;
                if (king.hasTrait("genius") || king.hasTrait("wise") || king.hasTrait("honest"))
                    wMerit *= 2.3f;
                if (king.hasTrait("ambitious") && kInt >= 10)
                    wMerit *= 1.6f;
                if (king.hasTrait("stupid"))
                    wMerit *= 0.4f;
            }

            switch (currentRoute)
            {
                case AppointmentRoute.RoyalFirst: wRoyal *= 1.2f; break;
                case AppointmentRoute.ClanRecommendation: wClan *= 1.2f; break;
                case AppointmentRoute.MeritExam: wMerit *= 1.2f; break;
            }

            AppointmentRoute[] routes =
            {
                AppointmentRoute.RoyalFirst,
                AppointmentRoute.ClanRecommendation,
                AppointmentRoute.MeritExam
            };
            float[] raw = { wRoyal, wClan, wMerit };
            return DrawQuadraticChoice(routes, raw);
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

        private static int ComputeEnemyPopulation(Kingdom kingdom)
        {
            if (kingdom == null || World.world?.wars == null) return 0;
            int enemyPop = 0;
            foreach (var war in World.world.wars)
            {
                if (war == null || war.isRekt() || war.hasEnded()) continue;
                bool isAttacker = war.isAttacker(kingdom);
                bool isDefender = !isAttacker && war.isDefender(kingdom);
                if (!isAttacker && !isDefender) continue;

                var enemies = isAttacker ? war.getDefenders() : war.getAttackers();
                foreach (var ek in enemies)
                {
                    if (ek != null && !ek.isRekt())
                        enemyPop += CountTotalPopulation(ek);
                }
            }
            return enemyPop;
        }

        private void SyncChiefOfficers(Kingdom kingdom, KingdomAdminState state, int totalPop, int currentYear)
        {
            bool academyOpen = _institutions != null
                ? _institutions.IsAcademyEstablished(kingdom, totalPop)
                : (HasDevelopment(kingdom, KingdomInstitutionsSystem.AcademyPrerequisiteDevId) && totalPop >= AcademyPopulationThreshold);
            bool libraryOpen = CountLibraries(kingdom.capital) > 0;

            bool sciVacatedThisTick = false;
            var currentSci = academyOpen ? ResolveLivingOfficer(kingdom, state.ChiefScientistActorId) : null;
            if (currentSci == null && state.ChiefScientistActorId >= 0L)
            {
                state.ChiefScientistActorId = -1L;
                state.ChiefScientistAppointedYear = int.MinValue;
                sciVacatedThisTick = academyOpen;
            }
            if (academyOpen && currentSci == null && !sciVacatedThisTick)
            {
                var candidate = SelectChiefCandidate(kingdom, state.AppointmentRoute, KingdomChiefRole.ChiefScientist, state.ChiefCulturalOfficerActorId, _clanSystem);
                if (candidate != null)
                {
                    state.ChiefScientistActorId = candidate.getID();
                    state.ChiefScientistAppointedYear = currentYear;
                    currentSci = candidate;
                }
            }
            CheckEnnoblementEligibility(kingdom, state, currentSci, state.ChiefScientistAppointedYear, KingdomChiefRole.ChiefScientist, currentYear);

            bool culVacatedThisTick = false;
            var currentCul = libraryOpen ? ResolveLivingOfficer(kingdom, state.ChiefCulturalOfficerActorId) : null;
            if (currentCul == null && state.ChiefCulturalOfficerActorId >= 0L)
            {
                state.ChiefCulturalOfficerActorId = -1L;
                state.ChiefCulturalOfficerAppointedYear = int.MinValue;
                culVacatedThisTick = libraryOpen;
            }
            if (libraryOpen && currentCul == null && !culVacatedThisTick)
            {
                var candidate = SelectChiefCandidate(kingdom, state.AppointmentRoute, KingdomChiefRole.ChiefCulturalOfficer, state.ChiefScientistActorId, _clanSystem);
                if (candidate != null)
                {
                    state.ChiefCulturalOfficerActorId = candidate.getID();
                    state.ChiefCulturalOfficerAppointedYear = currentYear;
                    currentCul = candidate;
                }
            }
            CheckEnnoblementEligibility(kingdom, state, currentCul, state.ChiefCulturalOfficerAppointedYear, KingdomChiefRole.ChiefCulturalOfficer, currentYear);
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

        /// <summary>
        /// 1.0-style annual single-slot research progression:
        /// 1. Compute core population & average intelligence -> annual XP income;
        /// 2. Validate active slot (clear slot & cost if ineligible, preserving accumulated XP);
        /// 3. If slot is empty, draw from two-round KingdomDevPool;
        /// 4. Add annual XP only when a valid node occupies the slot;
        /// 5. On reaching SlotRequiredXp, grant node and reset slot & XP (no overflow carryover).
        /// </summary>
        private void AdvanceKingdomDevelopment(Kingdom kingdom, KingdomAdminState state, int totalPop)
        {
            if (totalPop <= 0)
            {
                state.LastDevGain = 0f;
                state.LastDevCorePop = 0;
                state.LastDevTotalPop = 0;
                return;
            }

            _membersBuffer.Sort((a, b) => b.intelligence.CompareTo(a.intelligence));
            int corePop = Ne2CorePopulation.GetCoreCount(totalPop);
            float intSum = 0f;
            for (int i = 0; i < corePop; i++) intSum += Mathf.Max(1, _membersBuffer[i].intelligence);
            float avgCoreInt = intSum / corePop;

            int kingStewardship = kingdom.king != null && !kingdom.king.isRekt() ? Mathf.Max(0, kingdom.king.stewardship) : 0;
            float efficiencyMult = GetAdminEfficiencyMultiplier(kingdom);
            float libraryXpMult = _institutions != null ? _institutions.GetSystemWideXpMultiplier(kingdom) : 1f;
            float gain = ComputeResearchIncome(totalPop, avgCoreInt) * efficiencyMult * libraryXpMult * (1f + kingStewardship * 0.02f);

            state.LastDevGain = gain;
            state.LastDevCorePop = corePop;
            state.LastDevTotalPop = totalPop;

            var civOwned = GetCultureOwnedNodes(kingdom);

            // Validate current slot (if no longer eligible, clear slot/cost while keeping accumulated XP)
            if (!string.IsNullOrEmpty(state.SlotNodeId))
            {
                var currentNode = _devLibrary.Get(state.SlotNodeId);
                if (currentNode == null
                    || currentNode.acquisition != KingdomDevAcquisition.Research
                    || !currentNode.IsUnlocked(kingdom, civOwned, state.OwnedDevNodes))
                {
                    state.SlotNodeId = string.Empty;
                    state.SlotRequiredXp = 0f;
                }
            }

            // Draw into empty slot via two-round pool
            if (string.IsNullOrEmpty(state.SlotNodeId))
            {
                if (_pool.Build(kingdom, _devLibrary, civOwned, state.OwnedDevNodes, state.DirectionPolicy, state.WartimeMobilization) > 0)
                {
                    var picked = _pool.Draw();
                    if (picked != null)
                    {
                        state.SlotNodeId = picked.id;
                        state.SlotRequiredXp = KingdomDevCost.Compute(picked, state.OwnedDevNodes.Count);
                    }
                }
            }

            // Accumulate XP only when a valid node is in the slot
            if (!string.IsNullOrEmpty(state.SlotNodeId) && state.SlotRequiredXp > 0f)
            {
                state.SlotXp += gain;
                if (state.SlotXp >= state.SlotRequiredXp)
                {
                    var completed = _devLibrary.Get(state.SlotNodeId);
                    state.OwnedDevNodes.Add(state.SlotNodeId);
                    if (completed != null)
                        completed.action_on_acquire?.Invoke(kingdom, completed);
                    state.SlotNodeId = string.Empty;
                    state.SlotRequiredXp = 0f;
                    state.SlotXp = 0f;
                    if (completed != null)
                        OnKingdomDevCompleted?.Invoke(kingdom, completed);
                }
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
