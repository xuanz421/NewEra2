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
        private readonly HashSet<Clan> _nonRoyalClansScratch = new HashSet<Clan>();
        private KingdomInstitutionsSystem _institutions;
        private ClanAffairsSystem _clanSystem;

        public event Action<Kingdom, KingdomDevNodeAsset> OnKingdomDevCompleted;
        public event Action<Kingdom, Actor, KingdomChiefRole> OnCommonerChiefEligibleForEnnoblement;
        public event Action<Kingdom, string, string, bool> OnManagementChanged;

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

            EnsureAutomaticDevGrants(kingdom, state);

            int cityCount = CountLivingCities(kingdom);
            int totalPop = CollectLivingMembers(kingdom, _membersBuffer);
            bool isAtWar = kingdom.hasEnemies();
            var king = kingdom.king != null && !kingdom.king.isRekt() && kingdom.king.isAlive() ? kingdom.king : null;
            long kingId = king != null ? king.getID() : -1L;
            bool kingChanged = king != null && kingId != state.LastDecisionKingId;

            // 1. Civil Affairs (4 groups): Direction Policy, Tax Regime, Conscription Rule, Wartime Mobilization
            SyncCivilAffairs(kingdom, state, king, kingChanged, cityCount, totalPop, isAtWar, currentYear);

            // 2. Noble Politics (4 groups): Appointment Route, Ennoblement Rule, Succession Law, Provincial Edict + Chief Officers
            SyncNoblePoliticsAi(kingdom, state, king, kingChanged, cityCount, currentYear);
            SyncChiefOfficers(kingdom, state, totalPop, currentYear);

            if (king != null)
                state.LastDecisionKingId = kingId;

            // 3. Kingdom Development: single-slot automatic research & two-round draw
            AdvanceKingdomDevelopment(kingdom, state, totalPop);

            state.LastProcessedYear = currentYear;
            state.SaveTo(kingdom);
        }

        public void EnsureAutomaticDevGrants(Kingdom kingdom, KingdomAdminState state)
        {
            if (kingdom == null || kingdom.isRekt() || state == null) return;
            var civOwned = GetCultureOwnedNodes(kingdom);
            for (int i = 0; i < _devLibrary.List.Count; i++)
            {
                var node = _devLibrary.List[i];
                if (node.acquisition == KingdomDevAcquisition.InitialGrant)
                {
                    state.OwnedDevNodes.Add(node.id);
                }
                else if (node.acquisition == KingdomDevAcquisition.ConditionGrant
                    && node.IsUnlocked(kingdom, civOwned, state.OwnedDevNodes))
                {
                    state.OwnedDevNodes.Add(node.id);
                }
            }
        }

        public static int CountOwnedResearchNodes(KingdomDevLibrary library, HashSet<string> ownedDevNodes)
        {
            if (library == null || ownedDevNodes == null || ownedDevNodes.Count == 0) return 0;
            int count = 0;
            foreach (string id in ownedDevNodes)
            {
                var node = library.Get(id);
                if (node != null && node.acquisition == KingdomDevAcquisition.Research)
                    count++;
            }
            return count;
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
            var node = _devLibrary.Get(devNodeId);
            if (node != null && node.acquisition == KingdomDevAcquisition.InitialGrant) return true;
            var state = _adminManager.Get(kingdom);
            if (state == null) return false;
            if (state.OwnedDevNodes.Contains(devNodeId)) return true;
            if (node != null && node.acquisition == KingdomDevAcquisition.ConditionGrant
                && node.IsUnlocked(kingdom, GetCultureOwnedNodes(kingdom), state.OwnedDevNodes))
            {
                state.OwnedDevNodes.Add(devNodeId);
                return true;
            }
            return false;
        }

        public bool IsPolicyUnlocked(Kingdom kingdom, KingdomDirectionPolicy policy)
            => policy == KingdomDirectionPolicy.Balanced
                || (CountLivingCities(kingdom) >= DirectionPolicyCityThreshold && HasDevelopment(kingdom, "dev_civil_office"));

        public bool IsTaxUnlocked(Kingdom kingdom, TaxRegime tax)
            => tax == TaxRegime.Standard || HasDevelopment(kingdom, "dev_tax_census");

        public bool IsConscriptionUnlocked(Kingdom kingdom, ConscriptionRule rule)
        {
            switch (rule)
            {
                case ConscriptionRule.MaleOnly:
                case ConscriptionRule.FemaleOnly:
                    return HasDevelopment(kingdom, "dev_muster_roll");
                case ConscriptionRule.Universal:
                    return HasDevelopment(kingdom, "dev_legal_code");
                default:
                    return true;
            }
        }

        public bool IsMobilizationUnlocked(Kingdom kingdom, WartimeMobilizationMode mode)
        {
            switch (mode)
            {
                case WartimeMobilizationMode.StandardLevy:
                case WartimeMobilizationMode.None:
                    return true;
                case WartimeMobilizationMode.HomeDefense:
                    return HasDevelopment(kingdom, "dev_muster_roll");
                case WartimeMobilizationMode.WarEconomy:
                    return HasDevelopment(kingdom, "dev_civil_office");
                case WartimeMobilizationMode.Levy40:
                    return HasDevelopment(kingdom, "dev_legal_code");
                case WartimeMobilizationMode.TotalWar:
                    return HasDevelopment(kingdom, "dev_royal_chancery");
                default:
                    return false;
            }
        }

        public bool IsAppointmentUnlocked(Kingdom kingdom, AppointmentRoute route)
        {
            switch (route)
            {
                case AppointmentRoute.ClanRecommendation:
                    return HasDevelopment(kingdom, "dev_royal_genealogy");
                case AppointmentRoute.MeritExam:
                    return HasDevelopment(kingdom, "dev_civil_office");
                default:
                    return true;
            }
        }

        public bool IsSuccessionUnlocked(Kingdom kingdom, SuccessionLaw law)
        {
            switch (law)
            {
                case SuccessionLaw.Oldest:
                case SuccessionLaw.Youngest:
                    return HasDevelopment(kingdom, "dev_royal_genealogy");
                case SuccessionLaw.Martial:
                case SuccessionLaw.Merit:
                    return HasDevelopment(kingdom, "dev_legal_code");
                default:
                    return true;
            }
        }

        public bool IsProvincialEdictUnlocked(Kingdom kingdom, ProvincialEdict edict)
        {
            switch (edict)
            {
                case ProvincialEdict.Liaison:
                case ProvincialEdict.Harmony:
                    return HasDevelopment(kingdom, "dev_diplomacy_envoy");
                case ProvincialEdict.Inspection:
                    return HasDevelopment(kingdom, "dev_royal_chancery");
                default:
                    return true;
            }
        }

        public bool TrySetDirectionPolicy(Kingdom kingdom, KingdomDirectionPolicy policy, int currentYear, bool byPlayer)
        {
            if (kingdom == null || kingdom.isRekt()) return false;
            var state = _adminManager.Get(kingdom);
            if (state == null) return false;

            if (policy != KingdomDirectionPolicy.Balanced && !IsPolicyUnlocked(kingdom, policy))
                return false;

            if (!byPlayer && state.LastPolicyChangeYear != int.MinValue && currentYear - state.LastPolicyChangeYear < AiPolicyCooldownYears)
                return false;

            if (byPlayer && state.ManualPolicyLocked && state.DirectionPolicy == policy)
            {
                state.ManualPolicyLocked = false;
                state.SaveTo(kingdom);
                return true;
            }

            bool changed = state.DirectionPolicy != policy;
            state.DirectionPolicy = policy;
            state.LastPolicyChangeYear = currentYear;
            if (byPlayer) state.ManualPolicyLocked = true;
            state.SaveTo(kingdom);
            if (changed) EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupDirectionPolicy, GetDirectionNodeId(policy), byPlayer);
            return true;
        }

        public bool TrySetTaxRegime(Kingdom kingdom, TaxRegime tax, bool byPlayer = true)
        {
            if (kingdom == null || kingdom.isRekt()) return false;
            var state = _adminManager.Get(kingdom);
            if (state == null || !IsTaxUnlocked(kingdom, tax)) return false;

            if (byPlayer && state.ManualTaxLocked && state.TaxRegime == tax)
            {
                state.ManualTaxLocked = false;
                state.SaveTo(kingdom);
                return true;
            }

            bool changed = state.TaxRegime != tax;
            state.TaxRegime = tax;
            if (byPlayer) state.ManualTaxLocked = true;
            state.SaveTo(kingdom);
            if (changed) EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupTaxRegime, GetTaxNodeId(tax), byPlayer);
            return true;
        }

        public bool TrySetConscriptionRule(Kingdom kingdom, ConscriptionRule rule, bool byPlayer = true)
        {
            if (kingdom == null || kingdom.isRekt()) return false;
            var state = _adminManager.Get(kingdom);
            if (state == null || !IsConscriptionUnlocked(kingdom, rule)) return false;

            if (byPlayer && state.ManualConscriptionLocked && state.ConscriptionRule == rule)
            {
                state.ManualConscriptionLocked = false;
                state.SaveTo(kingdom);
                return true;
            }

            bool changed = state.ConscriptionRule != rule;
            state.ConscriptionRule = rule;
            if (byPlayer) state.ManualConscriptionLocked = true;
            state.SaveTo(kingdom);
            if (changed) EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupConscriptionRule, GetConscriptionNodeId(rule), byPlayer);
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

            if (mode == WartimeMobilizationMode.None || !IsMobilizationUnlocked(kingdom, mode)) return false;

            if (byPlayer && state.ManualMobilizationLocked && state.WartimeMobilization == mode)
            {
                state.ManualMobilizationLocked = false;
                state.SaveTo(kingdom);
                return true;
            }

            bool changed = state.WartimeMobilization != mode;
            state.WartimeMobilization = mode;
            if (byPlayer) state.ManualMobilizationLocked = true;
            state.SaveTo(kingdom);
            if (changed) EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupWartimeMobilization, GetMobilizationNodeId(mode), byPlayer);
            return true;
        }

        public bool TrySetAppointmentRoute(Kingdom kingdom, AppointmentRoute route, bool byPlayer)
        {
            if (kingdom == null || kingdom.isRekt()) return false;
            var state = _adminManager.Get(kingdom);
            if (state == null || !IsAppointmentUnlocked(kingdom, route)) return false;

            if (byPlayer && state.ManualAppointmentLocked && state.AppointmentRoute == route)
            {
                state.ManualAppointmentLocked = false;
                state.SaveTo(kingdom);
                return true;
            }

            bool changed = state.AppointmentRoute != route;
            state.AppointmentRoute = route;
            if (byPlayer) state.ManualAppointmentLocked = true;
            state.SaveTo(kingdom);
            if (changed) EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupAppointmentRoute, GetAppointmentNodeId(route), byPlayer);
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

        public bool TrySetSuccessionLaw(Kingdom kingdom, SuccessionLaw law, bool byPlayer = true)
        {
            if (kingdom == null || kingdom.isRekt()) return false;
            var state = _adminManager.Get(kingdom);
            if (state == null || !IsSuccessionUnlocked(kingdom, law)) return false;

            if (byPlayer && state.ManualSuccessionLocked && state.SuccessionLaw == law)
            {
                state.ManualSuccessionLocked = false;
                state.SaveTo(kingdom);
                return true;
            }

            bool changed = state.SuccessionLaw != law;
            state.SuccessionLaw = law;
            if (byPlayer) state.ManualSuccessionLocked = true;
            state.SaveTo(kingdom);
            if (changed) EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupSuccessionLaw, GetSuccessionNodeId(law), byPlayer);
            return true;
        }

        public bool TrySetProvincialEdict(Kingdom kingdom, ProvincialEdict edict, bool byPlayer = true)
        {
            if (kingdom == null || kingdom.isRekt()) return false;
            var state = _adminManager.Get(kingdom);
            if (state == null || !IsProvincialEdictUnlocked(kingdom, edict)) return false;

            if (byPlayer && state.ManualProvincialLocked && state.ProvincialEdict == edict)
            {
                state.ManualProvincialLocked = false;
                state.SaveTo(kingdom);
                return true;
            }

            bool changed = state.ProvincialEdict != edict;
            state.ProvincialEdict = edict;
            if (byPlayer) state.ManualProvincialLocked = true;
            state.SaveTo(kingdom);
            if (changed) EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupProvincialEdict, GetProvincialNodeId(edict), byPlayer);
            return true;
        }

        private void EmitManagementChanged(Kingdom kingdom, string groupId, string nodeId, bool byPlayer)
            => OnManagementChanged?.Invoke(kingdom, groupId, nodeId, byPlayer);

        public static string GetDirectionNodeId(KingdomDirectionPolicy p) => p switch
        {
            KingdomDirectionPolicy.Science => "mgt_dir_knowledge",
            KingdomDirectionPolicy.Industry => "mgt_dir_industry",
            KingdomDirectionPolicy.Governance => "mgt_dir_governance",
            KingdomDirectionPolicy.Military => "mgt_dir_military",
            _ => "mgt_dir_balanced"
        };

        public static string GetTaxNodeId(TaxRegime t) => t switch
        {
            TaxRegime.Low => "mgt_tax_low",
            TaxRegime.High => "mgt_tax_high",
            _ => "mgt_tax_standard"
        };

        public static string GetConscriptionNodeId(ConscriptionRule r) => r switch
        {
            ConscriptionRule.MaleOnly => "mgt_con_male",
            ConscriptionRule.FemaleOnly => "mgt_con_female",
            ConscriptionRule.Universal => "mgt_con_universal",
            _ => "mgt_con_tradition"
        };

        public static string GetMobilizationNodeId(WartimeMobilizationMode m) => m switch
        {
            WartimeMobilizationMode.HomeDefense => "mgt_mob_home_defense",
            WartimeMobilizationMode.WarEconomy => "mgt_mob_war_economy",
            WartimeMobilizationMode.Levy40 => "mgt_mob_levy_40",
            WartimeMobilizationMode.TotalWar => "mgt_mob_levy_65",
            _ => "mgt_mob_standard"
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

        public static string GetSuccessionNodeId(SuccessionLaw l) => l switch
        {
            SuccessionLaw.Oldest => "mgt_suc_oldest",
            SuccessionLaw.Youngest => "mgt_suc_youngest",
            SuccessionLaw.Martial => "mgt_suc_martial",
            SuccessionLaw.Merit => "mgt_suc_merit",
            _ => "mgt_suc_tradition"
        };

        public static string GetProvincialNodeId(ProvincialEdict e) => e switch
        {
            ProvincialEdict.Liaison => "mgt_prov_liaison",
            ProvincialEdict.Harmony => "mgt_prov_harmony",
            ProvincialEdict.Inspection => "mgt_prov_inspect",
            _ => "mgt_prov_none"
        };

        public float GetAdminEfficiencyMultiplier(Kingdom kingdom)
        {
            var state = _adminManager.Get(kingdom);
            if (state == null) return 1f;
            float mult = GetAppointmentEfficiencyMultiplier(state.AppointmentRoute);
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
            float loyalty = GetAppointmentLoyaltyModifier(state.AppointmentRoute)
                + GetMobilizationLoyaltyModifier(state.WartimeMobilization)
                + GetTaxLoyaltyModifier(state.TaxRegime);
            foreach (string id in state.OwnedDevNodes)
            {
                var node = _devLibrary.Get(id);
                if (node != null) loyalty += node.loyalty_bonus * GetCultureMultiplier(kingdom, node);
            }
            return loyalty;
        }

        public static float GetTaxLoyaltyModifier(TaxRegime tax) => tax switch
        {
            TaxRegime.Low => 4f,
            TaxRegime.High => -5f,
            _ => 0f
        };

        public static float GetMobilizationLoyaltyModifier(WartimeMobilizationMode mode)
        {
            switch (mode)
            {
                case WartimeMobilizationMode.TotalWar: return -4f;
                case WartimeMobilizationMode.Levy40: return -2f;
                case WartimeMobilizationMode.WarEconomy: return -2f;
                case WartimeMobilizationMode.HomeDefense: return 3f;
                default: return 0f;
            }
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
            // Validate unlock prerequisites (fallback to default if locked)
            if (state.DirectionPolicy != KingdomDirectionPolicy.Balanced && !IsPolicyUnlocked(kingdom, state.DirectionPolicy))
                state.DirectionPolicy = KingdomDirectionPolicy.Balanced;
            if (!IsTaxUnlocked(kingdom, state.TaxRegime))
                state.TaxRegime = TaxRegime.Standard;
            if (!IsConscriptionUnlocked(kingdom, state.ConscriptionRule))
                state.ConscriptionRule = ConscriptionRule.Tradition;

            bool cooldownReady = state.LastPolicyChangeYear == int.MinValue
                || currentYear - state.LastPolicyChangeYear >= AiPolicyCooldownYears;

            if (cityCount < DirectionPolicyCityThreshold || !HasDevelopment(kingdom, "dev_civil_office"))
            {
                state.DirectionPolicy = KingdomDirectionPolicy.Balanced;
            }
            else if (!state.ManualPolicyLocked && (kingChanged || cooldownReady))
            {
                var nextPolicy = EvaluateKingDirectionPolicy(kingdom, state, king, isAtWar);
                if (nextPolicy != state.DirectionPolicy)
                {
                    state.DirectionPolicy = nextPolicy;
                    EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupDirectionPolicy, GetDirectionNodeId(nextPolicy), false);
                }
            }

            if (!state.ManualTaxLocked && (kingChanged || cooldownReady) && HasDevelopment(kingdom, "dev_tax_census"))
            {
                var nextTax = EvaluateKingTaxRegime(kingdom, state, king, isAtWar);
                if (nextTax != state.TaxRegime)
                {
                    state.TaxRegime = nextTax;
                    EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupTaxRegime, GetTaxNodeId(nextTax), false);
                }
            }

            if (!state.ManualConscriptionLocked && (kingChanged || cooldownReady)
                && (HasDevelopment(kingdom, "dev_muster_roll") || HasDevelopment(kingdom, "dev_legal_code")))
            {
                var nextCon = EvaluateKingConscriptionRule(kingdom, state, king, isAtWar, totalPop);
                if (nextCon != state.ConscriptionRule)
                {
                    state.ConscriptionRule = nextCon;
                    EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupConscriptionRule, GetConscriptionNodeId(nextCon), false);
                }
            }

            if (kingChanged || cooldownReady)
                state.LastPolicyChangeYear = currentYear;

            if (!isAtWar)
            {
                state.WartimeMobilization = WartimeMobilizationMode.None;
                state.ManualMobilizationLocked = false;
            }
            else
            {
                if (state.WartimeMobilization != WartimeMobilizationMode.None
                    && !IsMobilizationUnlocked(kingdom, state.WartimeMobilization))
                {
                    state.WartimeMobilization = WartimeMobilizationMode.StandardLevy;
                }
                if (!state.ManualMobilizationLocked
                    && (state.WartimeMobilization == WartimeMobilizationMode.None || kingChanged || (currentYear % 3 == 0)))
                {
                    var nextMob = EvaluateKingWartimeMobilization(kingdom, state, king, totalPop);
                    if (nextMob != state.WartimeMobilization)
                    {
                        state.WartimeMobilization = nextMob;
                        EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupWartimeMobilization, GetMobilizationNodeId(nextMob), false);
                    }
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
            if (!IsAppointmentUnlocked(kingdom, state.AppointmentRoute))
                state.AppointmentRoute = AppointmentRoute.RoyalFirst;
            if (!IsSuccessionUnlocked(kingdom, state.SuccessionLaw))
                state.SuccessionLaw = SuccessionLaw.Tradition;
            if (!IsProvincialEdictUnlocked(kingdom, state.ProvincialEdict))
                state.ProvincialEdict = ProvincialEdict.None;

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

            if (!state.ManualSuccessionLocked)
            {
                var nextSuc = EvaluateKingSuccessionLaw(kingdom, king, state.SuccessionLaw);
                if (nextSuc != state.SuccessionLaw)
                {
                    state.SuccessionLaw = nextSuc;
                    EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupSuccessionLaw, GetSuccessionNodeId(nextSuc), false);
                }
            }

            if (!state.ManualProvincialLocked)
            {
                var nextProv = EvaluateKingProvincialEdict(kingdom, king, state.ProvincialEdict, cityCount);
                if (nextProv != state.ProvincialEdict)
                {
                    state.ProvincialEdict = nextProv;
                    EmitManagementChanged(kingdom, KingdomMgtLibrary.GroupProvincialEdict, GetProvincialNodeId(nextProv), false);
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

        private TaxRegime EvaluateKingTaxRegime(Kingdom kingdom, KingdomAdminState state, Actor king, bool isAtWar)
        {
            float avgLoyalty = ComputeAverageNonCapitalLoyalty(kingdom);
            float wStandard = 15f;
            float wLow = 8f + (avgLoyalty < 10f ? 14f : 0f);
            float wHigh = 7f + (isAtWar ? 11f : 0f);

            if (king != null)
            {
                if (king.hasTrait("greedy") || king.hasTrait("evil") || king.hasTrait("ambitious")) wHigh *= 2.1f;
                if (king.hasTrait("honest") || king.hasTrait("peaceful") || king.hasTrait("content")) wLow *= 2.0f;
                if (king.hasTrait("wise")) wStandard *= 1.4f;
            }
            if (avgLoyalty < 0f) wHigh *= 0.35f;

            switch (state.TaxRegime)
            {
                case TaxRegime.Standard: wStandard *= 1.2f; break;
                case TaxRegime.Low: wLow *= 1.2f; break;
                case TaxRegime.High: wHigh *= 1.2f; break;
            }

            return DrawQuadraticChoice(
                new[] { TaxRegime.Standard, TaxRegime.Low, TaxRegime.High },
                new[] { wStandard, wLow, wHigh });
        }

        private ConscriptionRule EvaluateKingConscriptionRule(Kingdom kingdom, KingdomAdminState state, Actor king, bool isAtWar, int ownPop)
        {
            var options = new List<ConscriptionRule>(4) { ConscriptionRule.Tradition };
            var weights = new List<float>(4) { 14f };

            if (IsConscriptionUnlocked(kingdom, ConscriptionRule.MaleOnly))
            {
                float wMale = kingdom.culture?.hasTrait("patriarchy") == true ? 16f : 7f;
                float wFemale = kingdom.culture?.hasTrait("matriarchy") == true ? 16f : 7f;
                options.Add(ConscriptionRule.MaleOnly);
                weights.Add(wMale);
                options.Add(ConscriptionRule.FemaleOnly);
                weights.Add(wFemale);
            }

            if (IsConscriptionUnlocked(kingdom, ConscriptionRule.Universal))
            {
                int enemyPop = isAtWar ? ComputeEnemyPopulation(kingdom) : 0;
                float pressure = ownPop > 0 ? (float)enemyPop / ownPop : 0f;
                float wUni = 9f + (isAtWar ? 10f + Mathf.Clamp(pressure, 0f, 2f) * 8f : 0f);
                if (king != null && (king.hasTrait("ambitious") || king.hasTrait("wise") || king.warfare >= 10))
                    wUni *= 1.6f;
                options.Add(ConscriptionRule.Universal);
                weights.Add(wUni);
            }

            for (int i = 0; i < options.Count; i++)
            {
                if (options[i] == state.ConscriptionRule)
                    weights[i] *= 1.2f;
            }

            return DrawQuadraticChoice(options.ToArray(), weights.ToArray());
        }

        private WartimeMobilizationMode EvaluateKingWartimeMobilization(
            Kingdom kingdom,
            KingdomAdminState state,
            Actor king,
            int ownPop)
        {
            int enemyPop = ComputeEnemyPopulation(kingdom);
            float pressure = ownPop > 0 ? (float)enemyPop / ownPop : 1f;

            int kWar = king != null ? Mathf.Max(1, king.warfare) : 6;
            int kStew = king != null ? Mathf.Max(1, king.stewardship) : 6;

            var modes = new List<WartimeMobilizationMode>(5) { WartimeMobilizationMode.StandardLevy };
            var raw = new List<float>(5) { pressure < 0.75f ? 24f : 14f };

            if (IsMobilizationUnlocked(kingdom, WartimeMobilizationMode.HomeDefense))
            {
                float wDef = 7f + Mathf.Clamp(pressure, 0.5f, 2.5f) * 7f;
                if (king != null && (king.hasTrait("peaceful") || king.hasTrait("paranoid") || king.hasTrait("content")))
                    wDef *= 2.1f;
                modes.Add(WartimeMobilizationMode.HomeDefense);
                raw.Add(wDef);
            }
            if (IsMobilizationUnlocked(kingdom, WartimeMobilizationMode.WarEconomy))
            {
                float wEco = 7f + kStew * 1.6f;
                if (king != null && (king.hasTrait("miner") || king.hasTrait("greedy") || king.hasTrait("wise")))
                    wEco *= 1.8f;
                modes.Add(WartimeMobilizationMode.WarEconomy);
                raw.Add(wEco);
            }
            if (IsMobilizationUnlocked(kingdom, WartimeMobilizationMode.Levy40))
            {
                float w40 = 8f + kWar * 1.1f + Mathf.Clamp(pressure, 0.5f, 2.5f) * 6f;
                if (king != null && (king.hasTrait("ambitious") || king.hasTrait("hotheaded")))
                    w40 *= 1.7f;
                modes.Add(WartimeMobilizationMode.Levy40);
                raw.Add(w40);
            }
            if (IsMobilizationUnlocked(kingdom, WartimeMobilizationMode.TotalWar))
            {
                float wTotal = 6f + kWar * 1.4f + Mathf.Clamp(pressure, 0.5f, 2.5f) * 8f;
                if (king != null && (king.hasTrait("hotheaded") || king.hasTrait("ambitious") || king.hasTrait("evil")))
                    wTotal *= 2.2f;
                if (king != null && (king.hasTrait("peaceful") || king.hasTrait("content")))
                    wTotal *= 0.45f;
                if (pressure < 0.75f) wTotal *= 0.6f;
                modes.Add(WartimeMobilizationMode.TotalWar);
                raw.Add(wTotal);
            }

            for (int i = 0; i < modes.Count; i++)
            {
                if (modes[i] == state.WartimeMobilization)
                    raw[i] *= 1.2f;
            }

            return DrawQuadraticChoice(modes.ToArray(), raw.ToArray());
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

        private SuccessionLaw EvaluateKingSuccessionLaw(Kingdom kingdom, Actor king, SuccessionLaw currentLaw)
        {
            var laws = new List<SuccessionLaw>(5) { SuccessionLaw.Tradition };
            var raw = new List<float>(5) { 14f };

            if (IsSuccessionUnlocked(kingdom, SuccessionLaw.Oldest))
            {
                float wOld = 10f;
                float wYoung = 7f;
                if (king != null && (king.hasTrait("content") || king.hasTrait("honest"))) wOld *= 1.6f;
                if (king != null && king.hasTrait("ambitious")) wYoung *= 1.4f;
                laws.Add(SuccessionLaw.Oldest);
                raw.Add(wOld);
                laws.Add(SuccessionLaw.Youngest);
                raw.Add(wYoung);
            }

            if (IsSuccessionUnlocked(kingdom, SuccessionLaw.Martial))
            {
                int kWar = king != null ? Mathf.Max(1, king.warfare) : 6;
                int kDipStew = king != null ? Mathf.Max(1, king.diplomacy + king.stewardship) : 12;
                float wMartial = 8f + kWar * 1.5f;
                float wMerit = 8f + kDipStew * 0.9f;
                if (king != null)
                {
                    if (king.hasTrait("hotheaded") || king.hasTrait("veteran") || king.hasTrait("ambitious")) wMartial *= 1.9f;
                    if (king.hasTrait("wise") || king.hasTrait("genius") || king.hasTrait("honest")) wMerit *= 2.0f;
                }
                laws.Add(SuccessionLaw.Martial);
                raw.Add(wMartial);
                laws.Add(SuccessionLaw.Merit);
                raw.Add(wMerit);
            }

            for (int i = 0; i < laws.Count; i++)
            {
                if (laws[i] == currentLaw) raw[i] *= 1.2f;
            }

            return DrawQuadraticChoice(laws.ToArray(), raw.ToArray());
        }

        private ProvincialEdict EvaluateKingProvincialEdict(Kingdom kingdom, Actor king, ProvincialEdict currentEdict, int cityCount)
        {
            if (cityCount <= 1) return ProvincialEdict.None;

            int diffCultureOrLang = 0;
            int distantCities = 0;
            if (kingdom.cities != null && kingdom.capital != null)
            {
                var distAsset = AssetManager.loyalty_library?.get("distance");
                foreach (var c in kingdom.cities)
                {
                    if (c == null || c.isRekt() || c.isCapitalCity()) continue;
                    if ((c.culture != null && c.culture != kingdom.capital.culture)
                        || (c.language != null && c.language != kingdom.capital.language))
                        diffCultureOrLang++;
                    if (distAsset != null && distAsset.calc(c) <= -8)
                        distantCities++;
                }
            }

            var edicts = new List<ProvincialEdict>(4) { ProvincialEdict.None };
            var raw = new List<float>(4) { 6f };

            if (IsProvincialEdictUnlocked(kingdom, ProvincialEdict.Liaison))
            {
                float wLiaison = 12f + (king != null ? king.diplomacy * 0.8f : 4f);
                float wHarmony = 7f + diffCultureOrLang * 12f;
                edicts.Add(ProvincialEdict.Liaison);
                raw.Add(wLiaison);
                edicts.Add(ProvincialEdict.Harmony);
                raw.Add(wHarmony);
            }

            if (IsProvincialEdictUnlocked(kingdom, ProvincialEdict.Inspection))
            {
                float wInspect = 8f + distantCities * 11f + (king != null ? king.stewardship * 0.8f : 4f);
                edicts.Add(ProvincialEdict.Inspection);
                raw.Add(wInspect);
            }

            for (int i = 0; i < edicts.Count; i++)
            {
                if (edicts[i] == currentEdict) raw[i] *= 1.2f;
            }

            return DrawQuadraticChoice(edicts.ToArray(), raw.ToArray());
        }

        public float? GetTaxRateOverride(Kingdom kingdom)
        {
            if (kingdom == null || kingdom.isRekt()) return null;
            var state = _adminManager.Get(kingdom);
            if (state == null) return null;
            switch (state.TaxRegime)
            {
                case TaxRegime.Low: return 0.20f;
                case TaxRegime.High: return 0.70f;
                default: return null;
            }
        }

        public float GetArmyEstablishmentRatio(Kingdom kingdom, bool isAtWar)
        {
            if (kingdom == null || kingdom.isRekt()) return 0f;
            var state = _adminManager.Get(kingdom);
            if (state == null) return 0f;

            if (isAtWar)
            {
                if (state.WartimeMobilization == WartimeMobilizationMode.TotalWar && HasDevelopment(kingdom, "dev_royal_chancery"))
                    return 0.65f;
                if (state.WartimeMobilization == WartimeMobilizationMode.Levy40 && HasDevelopment(kingdom, "dev_legal_code"))
                    return 0.40f;
            }
            return HasDevelopment(kingdom, "dev_muster_roll") ? 0.20f : 0f;
        }

        public static int CompareHeirs(Actor first, Actor second, SuccessionLaw law, Kingdom kingdom)
        {
            int cmp = 0;
            switch (law)
            {
                case SuccessionLaw.Oldest:
                    cmp = ListSorters.sortUnitByAgeOldFirst(first, second);
                    break;
                case SuccessionLaw.Youngest:
                    cmp = ListSorters.sortUnitByAgeYoungFirst(first, second);
                    break;
                case SuccessionLaw.Martial:
                    cmp = second.warfare.CompareTo(first.warfare);
                    break;
                case SuccessionLaw.Merit:
                    float s1 = first.diplomacy + first.stewardship + first.renown * 0.1f;
                    float s2 = second.diplomacy + second.stewardship + second.renown * 0.1f;
                    cmp = s2.CompareTo(s1);
                    break;
            }
            if (cmp != 0) return cmp;
            cmp = kingdom?.culture?.hasTrait("ultimogeniture") == true
                ? ListSorters.sortUnitByAgeYoungFirst(first, second)
                : ListSorters.sortUnitByAgeOldFirst(first, second);
            return cmp != 0 ? cmp : first.getID().CompareTo(second.getID());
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

            float avgCoreInt = Ne2CorePopulation.ComputeTopCoreIntelligence(
                _membersBuffer, out _, out int corePop, minUnitIntelligence: 1);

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
                        int ownedResearchCount = CountOwnedResearchNodes(_devLibrary, state.OwnedDevNodes);
                        float discountMult = state.OwnedDevNodes.Contains("dev_royal_chancery") ? 0.95f : 1f;
                        state.SlotRequiredXp = KingdomDevCost.Compute(picked, ownedResearchCount, discountMult);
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
