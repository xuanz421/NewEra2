using System.Linq;
using ai.behaviours;
using HarmonyLib;
using NewEra2.Const;
using NewEra2.KingdomManagement;
using UnityEngine;

namespace NewEra2.Patch
{
    public static class Ne2KingdomGovernanceLoyalty
    {
        public const string LoyaltyAssetId = "ne2_kingdom_governance";
        private static bool _registered;

        public static void RegisterLoyaltyAsset()
        {
            if (_registered || AssetManager.loyalty_library == null) return;
            _registered = true;
            if (AssetManager.loyalty_library.get(LoyaltyAssetId) != null) return;

            AssetManager.loyalty_library.add(new LoyaltyAsset
            {
                id = LoyaltyAssetId,
                translation_key = "ne2.loyalty.governance",
                calc = CalcCityGovernanceLoyalty
            });
        }

        public static int CalcCityGovernanceLoyalty(City city)
        {
            var kingdom = city?.kingdom;
            var mod = ModClass.I;
            if (kingdom == null || kingdom.isRekt() || !kingdom.isCiv() || city.isCapitalCity() || mod?.KingdomAdminSystem == null)
                return 0;

            var adminSys = mod.KingdomAdminSystem;
            var state = mod.KingdomAdminManager?.Get(kingdom);
            if (state == null) return 0;

            int total = Mathf.RoundToInt(adminSys.GetGlobalLoyaltyModifier(kingdom));

            // dev_legal_code: cancel native opposite-sex monarch loyalty penalty (-50)
            if (adminSys.HasDevelopment(kingdom, "dev_legal_code"))
            {
                var pat = AssetManager.loyalty_library.get("opinion_patriarchy");
                var mat = AssetManager.loyalty_library.get("opinion_matriarchy");
                int genderPenalty = (pat != null ? pat.calc(city) : 0) + (mat != null ? mat.calc(city) : 0);
                if (genderPenalty < 0) total += -genderPenalty;
            }

            // dev_diplomacy_envoy: pacification bonus on recently annexed cities (<5 years)
            if (adminSys.HasDevelopment(kingdom, "dev_diplomacy_envoy") && IsRecentTransfer(city))
                total += 4;

            // dev_spec_frontier_wards: non-capital cities with watchtower gain +4 loyalty
            bool hasWatchtower = city.countBuildingsType("type_watch_tower") > 0;
            bool hasFrontierWards = adminSys.HasDevelopment(kingdom, "dev_spec_frontier_wards");
            if (hasFrontierWards && hasWatchtower)
                total += 4;

            // Provincial Edict (mgt_prov_*)
            switch (state.ProvincialEdict)
            {
                case ProvincialEdict.Liaison:
                    total += 4;
                    break;
                case ProvincialEdict.Harmony:
                {
                    var culAsset = AssetManager.loyalty_library.get("culture");
                    var langAsset = AssetManager.loyalty_library.get("language");
                    int culPen = culAsset != null ? culAsset.calc(city) : 0;
                    int langPen = langAsset != null ? langAsset.calc(city) : 0;
                    if (culPen < 0) total += -culPen;
                    if (langPen < 0) total += -langPen;
                    break;
                }
                case ProvincialEdict.Inspection:
                {
                    var distAsset = AssetManager.loyalty_library.get("distance");
                    int distPen = distAsset != null ? distAsset.calc(city) : 0;
                    if (distPen < 0)
                    {
                        int relief = Mathf.Max(1, -distPen / 4);
                        if (hasFrontierWards && hasWatchtower)
                            relief += Mathf.Min(-distPen - relief, 3);
                        if (-distPen > relief
                            && mod.CityTechnologySystem?.GetNumericalEffect(city, "tech_relay_service") > 0f
                            && HasCompletedMarket(city)
                            && city.isConnectedToCapital())
                        {
                            relief += Mathf.Min(-distPen - relief, 3);
                        }
                        total += relief;
                    }
                    break;
                }
            }

            return total;
        }

        public static bool IsRecentTransfer(City city)
        {
            if (city?.data == null || city.kingdom == null) return false;
            city.data.get(Ne2Const.DataCityTransferKingdom, out long targetId, -1L);
            city.data.get(Ne2Const.DataCityTransferYear, out int year, -1);
            int now = Date.getCurrentYear();
            return targetId == city.kingdom.getID() && year >= 0 && year <= now && now - year < 5;
        }

        private static bool HasCompletedMarket(City city)
        {
            var list = city.getBuildingListOfType("type_market");
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
            {
                var b = list[i];
                if (b != null && b.isAlive() && !b.isRuin() && !b.isUnderConstruction())
                    return true;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(Kingdom), nameof(Kingdom.getMaxCities))]
    internal static class PatchGrandDominionMaxCities
    {
        private static void Postfix(Kingdom __instance, ref int __result)
        {
            if (__instance == null || __instance.isRekt()) return;
            if (ModClass.I?.KingdomAdminSystem?.HasDevelopment(__instance, "dev_spec_grand_dominion") == true)
                __result += 2;
        }
    }

    [HarmonyPatch(typeof(Kingdom), nameof(Kingdom.getTaxRateLocal))]
    internal static class PatchTaxRegimeLocal
    {
        private static void Postfix(Kingdom __instance, ref float __result)
        {
            float? over = ModClass.I?.KingdomAdminSystem?.GetTaxRateOverride(__instance);
            if (over.HasValue) __result = over.Value;
        }
    }

    [HarmonyPatch(typeof(Kingdom), nameof(Kingdom.getTaxRateTribute))]
    internal static class PatchTaxRegimeTribute
    {
        private static void Postfix(Kingdom __instance, ref float __result)
        {
            float? over = ModClass.I?.KingdomAdminSystem?.GetTaxRateOverride(__instance);
            if (over.HasValue) __result = over.Value;
        }
    }

    [HarmonyPatch(typeof(City), nameof(City.joinAnotherKingdom))]
    internal static class PatchCityTransferRecord
    {
        private static void Prefix(City __instance, out Kingdom __state) => __state = __instance?.kingdom;

        private static void Postfix(City __instance, Kingdom __state)
        {
            if (__instance?.data == null || __state == null || __instance.kingdom == null || __instance.kingdom == __state)
                return;
            __instance.data.set(Ne2Const.DataCityTransferKingdom, __instance.kingdom.getID());
            __instance.data.set(Ne2Const.DataCityTransferYear, Date.getCurrentYear());
        }
    }

    [HarmonyPatch(typeof(BehActorGiveTax), nameof(BehActorGiveTax.payTributeToKing))]
    internal static class PatchAnnexationTributeRebate
    {
        private static bool Prefix(Actor pActor, Actor pKing, float pTaxRate)
        {
            var city = pActor?.city;
            if (city?.kingdom == null || pActor.loot <= 0
                || !Ne2KingdomGovernanceLoyalty.IsRecentTransfer(city)
                || ModClass.I?.KingdomAdminSystem?.HasDevelopment(city.kingdom, "dev_diplomacy_envoy") != true)
                return true;

            int tribute = (int)(pActor.loot * pTaxRate);
            int rebate = tribute / 4;
            if (rebate <= 0) return true;

            int surplus = pActor.loot - tribute;
            int reserve = surplus / 2;
            int before = city.getResourcesAmount("gold");
            city.addResourcesToRandomStockpile("gold", reserve + rebate);
            rebate = Mathf.Clamp(city.getResourcesAmount("gold") - before - reserve, 0, rebate);
            pActor.addMoney(surplus - reserve);
            pKing.addLoot(tribute - rebate);
            pActor.paidTax(pTaxRate, "fx_money_paid_tribute");
            return false;
        }
    }

    [HarmonyPatch(typeof(CityBehCheckLeader), nameof(CityBehCheckLeader.tryGetClanLeader))]
    internal static class PatchCivilOfficeStewardLeader
    {
        private static void Postfix(City pCity, ref Actor __result)
        {
            if (__result == null || pCity?.kingdom == null
                || ModClass.I?.KingdomAdminSystem?.HasDevelopment(pCity.kingdom, "dev_civil_office") != true)
                return;

            var royalClan = World.world.clans.get(pCity.kingdom.data.royal_clan_id);
            bool royalPool = royalClan != null && __result.clan == royalClan;
            foreach (var city in pCity.kingdom.getCities())
            {
                if (city == null || city.isRekt()) continue;
                foreach (var candidate in city.getUnits())
                {
                    if (!candidate.isUnitFitToRule() || candidate.isKing() || candidate.isCityLeader() || !candidate.hasClan()) continue;
                    if ((royalClan != null && candidate.clan == royalClan) != royalPool) continue;
                    if (candidate.stewardship > __result.stewardship) __result = candidate;
                }
            }
        }
    }

    [HarmonyPatch(typeof(City), nameof(City.getArmyMaxMultiplier))]
    internal static class PatchArmyCapacityBonus
    {
        private static void Postfix(City __instance, ref float __result)
        {
            var kingdom = __instance?.kingdom;
            var admin = ModClass.I?.KingdomAdminSystem;
            if (kingdom == null || admin == null) return;

            float bonus = 0f;
            if (admin.HasDevelopment(kingdom, "dev_annual_drill")) bonus += 0.05f;
            if (admin.HasDevelopment(kingdom, "dev_spec_martial_fervor")) bonus += 0.10f;
            if (bonus > 0f) __result *= 1f + bonus;
        }
    }

    [HarmonyPatch(typeof(CityBehCheckCitizenTasks), nameof(CityBehCheckCitizenTasks.getPossibleWarriors))]
    internal static class PatchArmyEstablishmentCap
    {
        private static void Postfix(City pCity, ref int __result)
            => __result = ComputeEstablishmentLimit(pCity, __result);

        internal static int ComputeEstablishmentLimit(City city, int nativeLimit)
        {
            var kingdom = city?.kingdom;
            var admin = ModClass.I?.KingdomAdminSystem;
            var state = ModClass.I?.KingdomAdminManager?.Get(kingdom);
            if (kingdom == null || admin == null || state == null) return nativeLimit;

            bool isAtWar = kingdom.hasEnemies();
            float ratio = admin.GetArmyEstablishmentRatio(kingdom, isAtWar);
            if (ratio <= 0f) return nativeLimit;

            int adults = city.status.population_adults;
            int eligible = 0;
            var conRule = state.ConscriptionRule;
            for (int i = 0; i < city.units.Count; i++)
            {
                var actor = city.units[i];
                if (actor == null || actor.isRekt() || !actor.isAlive() || actor.asset.is_boat || actor.city != city || !actor.isAdult()) continue;
                if (conRule == ConscriptionRule.Tradition)
                {
                    if (city.culture?.hasTrait("conscription_male_only") == true && actor.isSexFemale()) continue;
                    if (city.culture?.hasTrait("conscription_female_only") == true && actor.isSexMale()) continue;
                }
                else if ((conRule == ConscriptionRule.MaleOnly && actor.isSexFemale())
                    || (conRule == ConscriptionRule.FemaleOnly && actor.isSexMale()))
                {
                    continue;
                }
                eligible++;
            }

            int civilReserve = Mathf.CeilToInt(adults * (ratio >= 0.60f ? 0.10f : 0.20f));
            return Mathf.Min(Mathf.FloorToInt(adults * ratio), eligible, Mathf.Max(0, adults - civilReserve));
        }
    }

    [HarmonyPatch(typeof(CityBehCheckCitizenTasks), nameof(CityBehCheckCitizenTasks.execute))]
    internal static class PatchArmyEstablishmentJobs
    {
        private static void Postfix(City pCity)
        {
            var attacker = CitizenJobLibrary.attacker;
            int assigned = pCity.jobs.countCurrentJobs(attacker);
            if (assigned <= 0) return;

            int limit = PatchArmyEstablishmentCap.ComputeEstablishmentLimit(pCity, assigned);
            if (assigned <= limit) return;
            if (limit == 0) pCity.jobs.jobs.Remove(attacker);
            else pCity.jobs.jobs[attacker] = limit;
            pCity.jobs._total_tasks -= assigned - limit;
        }
    }

    [HarmonyPatch(typeof(City), nameof(City.checkCanMakeWarrior))]
    internal static class PatchConscriptionEligibility
    {
        private static bool Prefix(City __instance, Actor pActor, ref bool __result)
        {
            var state = ModClass.I?.KingdomAdminManager?.Get(__instance?.kingdom);
            if (state == null || state.ConscriptionRule == ConscriptionRule.Tradition) return true;

            __result = !__instance.isArmyFull() && !pActor.isBaby()
                && (state.ConscriptionRule != ConscriptionRule.MaleOnly || !pActor.isSexFemale())
                && (state.ConscriptionRule != ConscriptionRule.FemaleOnly || !pActor.isSexMale());
            return false;
        }
    }

    [HarmonyPatch(typeof(SuccessionTool), nameof(SuccessionTool.getKingFromRoyalClan))]
    internal static class PatchSuccessionLawOverride
    {
        private static void Postfix(Kingdom pKingdom, Actor pExcludeActor, ref Actor __result)
        {
            var state = ModClass.I?.KingdomAdminManager?.Get(pKingdom);
            if (state == null || state.SuccessionLaw == SuccessionLaw.Tradition) return;

            var clan = World.world.clans.get(pKingdom.data.royal_clan_id);
            if (clan == null) return;

            Actor best = null;
            for (int i = 0; i < clan.units.Count; i++)
            {
                var actor = clan.units[i];
                if (actor == pExcludeActor || !clan.fitToRule(actor, pKingdom)) continue;
                if (best == null || KingdomAdminSystem.CompareHeirs(actor, best, state.SuccessionLaw, pKingdom) < 0)
                    best = actor;
            }
            __result = best;
        }
    }

    [HarmonyPatch(typeof(KingdomBehCheckKing), nameof(KingdomBehCheckKing.findKingFromRoyalClan))]
    internal static class PatchRoyalChanceryExtinctionElection
    {
        private static void Postfix(KingdomBehCheckKing __instance, Kingdom pKingdom, ref Actor __result)
        {
            if (__result != null || pKingdom == null || pKingdom.isRekt()) return;
            if (ModClass.I?.KingdomAdminSystem?.HasDevelopment(pKingdom, "dev_royal_chancery") != true) return;

            var elected = SuccessionTool.getKingFromLeaders(pKingdom);
            if (elected != null)
            {
                __instance.makeKingAndMoveToCapital(pKingdom, elected);
                __result = elected;
            }
        }
    }
}
