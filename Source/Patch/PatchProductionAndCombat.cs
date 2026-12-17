using System.Collections.Generic;
using System.Reflection.Emit;
using ai.behaviours;
using HarmonyLib;
using NewEra2.CityResearch;
using NewEra2.Const;
using NewEra2.Gameplay;
using UnityEngine;

namespace NewEra2.Patch
{
    [HarmonyPatch(typeof(BehExtractResourcesFromBuilding), nameof(BehExtractResourcesFromBuilding.execute))]
    internal static class PatchHarvestAndMiningOutput
    {
        private static void Postfix(Actor pActor)
        {
            var target = pActor?.beh_building_target;
            var asset = target?.asset;
            var city = pActor?.city;
            var kingdom = city?.kingdom ?? pActor?.kingdom;
            var mod = ModClass.I;
            if (asset == null || mod == null) return;

            var admin = mod.KingdomAdminSystem;
            var techSys = mod.CityTechnologySystem;

            // Wheat harvesting
            if (asset.id == "wheat")
            {
                if (kingdom != null && admin != null)
                {
                    if (admin.HasDevelopment(kingdom, "dev_seed_selection") && Randy.randomChance(0.05f))
                        pActor.addToInventory("wheat", 1);
                    if (admin.HasDevelopment(kingdom, "dev_ever_normal_granary") && Randy.randomChance(0.05f))
                        pActor.addToInventory("wheat", 1);
                    if (admin.HasDevelopment(kingdom, "dev_spec_bountiful_realm") && Randy.randomChance(0.10f))
                        pActor.addToInventory("wheat", 1);
                    if (admin.HasDevelopment(kingdom, "dev_windmill_2_plan") && HasUpgradedWindmill(city) && Randy.randomChance(0.10f))
                        pActor.addToInventory("wheat", 1);
                }

                if (city != null && techSys != null)
                {
                    float farmChance = techSys.GetNumericalEffect(city, "tech_farm_management");
                    if (farmChance > 0f && Randy.randomChance(farmChance))
                    {
                        pActor.addToInventory("wheat", 1);
                        techSys.RecordPractice(city, "tech_farm_management", PracticeSource.Production);
                    }

                    float grainChance = techSys.GetNumericalEffect(city, "tech_grain_stores");
                    if (techSys.GetNumericalEffect(city, "tech_spec_granary_haven") > 0f)
                        grainChance *= 2f;
                    if (grainChance > 0f && Randy.randomChance(grainChance))
                    {
                        pActor.addToInventory("wheat", 1);
                        techSys.RecordPractice(city, "tech_grain_stores", PracticeSource.Production);
                    }
                }
                return;
            }

            // Mineral harvesting
            if (asset.building_type == BuildingType.Building_Mineral && asset.resources_given != null)
            {
                if (asset.id == "mineral_metals")
                {
                    if (kingdom != null && admin != null && admin.HasDevelopment(kingdom, "dev_iron_survey"))
                        pActor.addToInventory("common_metals", 1);

                    float oreChance = (kingdom != null && admin != null && admin.HasDevelopment(kingdom, "dev_ore_grading") ? 0.05f : 0f)
                        + (city != null && techSys != null ? techSys.GetNumericalEffect(city, "tech_ore_yard") : 0f);
                    if (oreChance > 0f && Randy.randomChance(oreChance))
                    {
                        pActor.addToInventory("common_metals", 1);
                        if (city != null) techSys?.RecordAppliedEffect(city, "tech_ore_yard", PracticeSource.Mining);
                    }
                }

                if (kingdom != null && admin != null)
                {
                    for (int i = 0; i < asset.resources_given.Count; i++)
                    {
                        var res = asset.resources_given[i];
                        if (res.amount <= 0) continue;
                        if (res.id == "adamantine" && admin.HasDevelopment(kingdom, "dev_spec_adamantine_smelt") && Randy.randomChance(0.10f))
                            pActor.addToInventory("adamantine", 1);
                        else if ((res.id == "mythril" || res.id == "gems") && admin.HasDevelopment(kingdom, "dev_spec_mythril_smelt") && Randy.randomChance(0.10f))
                            pActor.addToInventory(res.id, 1);
                    }
                }
            }
        }

        private static bool HasUpgradedWindmill(City city)
        {
            if (city?.buildings == null) return false;
            for (int i = 0; i < city.buildings.Count; i++)
            {
                var b = city.buildings[i];
                if (b != null && !b.isUnderConstruction() && b.asset?.id != null
                    && b.asset.id.StartsWith("windmill_") && b.asset.id.EndsWith("_1"))
                    return true;
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(BehBoatCollectFish), nameof(BehBoatCollectFish.execute))]
    internal static class PatchFishingOutput
    {
        private static void Postfix(Actor pActor)
        {
            var city = pActor?.city ?? pActor?.getHomeBuilding()?.city;
            var kingdom = city?.kingdom ?? pActor?.kingdom;
            var mod = ModClass.I;
            if (mod == null) return;

            if (kingdom != null && mod.KingdomAdminSystem != null)
            {
                if (mod.KingdomAdminSystem.HasDevelopment(kingdom, "dev_fishing_nets") && Randy.randomChance(0.05f))
                    pActor.addToInventory("fish", 1);
                if (mod.KingdomAdminSystem.HasDevelopment(kingdom, "dev_spec_bountiful_realm") && Randy.randomChance(0.10f))
                    pActor.addToInventory("fish", 1);
            }

            if (city != null && mod.CityTechnologySystem != null)
            {
                float fishChance = mod.CityTechnologySystem.GetNumericalEffect(city, "tech_fishery_management");
                if (mod.CityTechnologySystem.GetNumericalEffect(city, "tech_spec_granary_haven") > 0f)
                    fishChance *= 1.5f;
                if (fishChance > 0f && Randy.randomChance(fishChance))
                {
                    pActor.addToInventory("fish", 1);
                    mod.CityTechnologySystem.RecordPractice(city, "tech_fishery_management", PracticeSource.Production);
                }
            }
        }
    }

    [HarmonyPatch(typeof(BehGetResourcesFromMine), nameof(BehGetResourcesFromMine.execute))]
    internal static class PatchMineMineralSpawn
    {
        private static bool Prefix(Actor pActor, ref BehResult __result)
        {
            var city = pActor?.city;
            var kingdom = city?.kingdom ?? pActor?.kingdom;
            var mod = ModClass.I;
            if (mod == null) return true;

            float chance = 0f;
            var admin = mod.KingdomAdminSystem;
            if (kingdom != null && admin != null)
            {
                if (admin.HasDevelopment(kingdom, "dev_steel_picks")) chance = 0.15f;
                else if (admin.HasDevelopment(kingdom, "dev_iron_picks")) chance = 0.12f;
                else if (admin.HasDevelopment(kingdom, "dev_bronze_picks")) chance = 0.08f;
                else if (admin.HasDevelopment(kingdom, "dev_copper_picks")) chance = 0.05f;
            }
            if (city != null && mod.CityTechnologySystem != null)
                chance += mod.CityTechnologySystem.GetNumericalEffect(city, "tech_mine_timbering");

            if (chance <= 0f) return true;

            __result = BehResult.Continue;
            if (Randy.randomChance(0.4f)) return false;
            var mineral = BehGetResourcesFromMine.getRandomAssetFromPool(pActor);
            if (mineral == null) return false;
            var tile = pActor.beh_building_target?.current_tile;
            if (tile == null) return false;

            if (BuildingHelper.tryToBuildNear(tile, mineral) && Randy.randomChance(chance))
            {
                if (BuildingHelper.tryToBuildNear(tile, mineral) && city != null)
                    mod.CityTechnologySystem?.RecordAppliedEffect(city, "tech_mine_timbering", PracticeSource.Mining);
            }

            pActor.addLoot(SimGlobals.m.coins_for_mine);
            return false;
        }
    }

    [HarmonyPatch(typeof(Actor), nameof(Actor.getConstructionSpeed))]
    internal static class PatchConstructionBonuses
    {
        private static void Postfix(Actor __instance, ref int __result)
        {
            var city = __instance?.city;
            var kingdom = city?.kingdom ?? __instance?.kingdom;
            var mod = ModClass.I;
            if (mod == null) return;

            var target = __instance.beh_building_target;
            bool isUnderConstruction = target != null && target.asset != null && target.isUnderConstruction();
            bool isPublic = isUnderConstruction && (target.asset.type == "type_hall" || target.asset.type == "type_library" || target.asset.type == "type_temple");

            if (kingdom != null && mod.KingdomAdminSystem != null)
            {
                if (mod.KingdomAdminSystem.HasDevelopment(kingdom, "dev_public_works"))
                    __result += 1;
                if (mod.KingdomAdminSystem.HasDevelopment(kingdom, "dev_spec_heavy_rigging")
                    && (isPublic || (isUnderConstruction && Ne2BuildingRules.IsStoneHousing(target.asset))))
                    __result += 1;
            }

            if (city != null && mod.CityTechnologySystem != null && isUnderConstruction)
            {
                if (Ne2BuildingRules.IsWoodHousing(target.asset) && mod.CityTechnologySystem.GetNumericalEffect(city, "tech_carpentry_joinery") > 0f)
                    __result += 1;
                if (isPublic && mod.CityTechnologySystem.GetNumericalEffect(city, "tech_public_builders") > 0f)
                    __result += 1;
                if (isPublic && mod.CityTechnologySystem.GetNumericalEffect(city, "tech_spec_crane_rigging") > 0f)
                    __result += 1;
            }
        }
    }

    [HarmonyPatch(typeof(Actor), "precalcMovementSpeed")]
    internal static class PatchRoadMovementSpeed
    {
        private static void Prefix(Actor __instance, bool pForce, out bool __state)
        {
            __state = pForce || (__instance.is_moving && __instance._precalc_movement_speed_skips <= 0);
        }

        private static void Postfix(Actor __instance, bool __state, ref float ____current_combined_movement_speed)
        {
            if (!__state || __instance.current_tile == null || !__instance.current_tile.Type.road) return;
            var kingdom = __instance.kingdom;
            var admin = ModClass.I?.KingdomAdminSystem;
            if (kingdom == null || admin == null) return;

            float targetMult = 0f;
            if (admin.HasDevelopment(kingdom, "dev_road_3")) targetMult = 1.65f;
            else if (admin.HasDevelopment(kingdom, "dev_road_2")) targetMult = 1.60f;
            else if (admin.HasDevelopment(kingdom, "dev_road_1")) targetMult = 1.55f;

            float nativeMult = __instance.current_tile.Type.walk_multiplier;
            if (targetMult > nativeMult && nativeMult > 0f)
                ____current_combined_movement_speed *= targetMult / nativeMult;
        }
    }

    [HarmonyPatch(typeof(Actor), nameof(Actor.getHit))]
    internal static class PatchStarvationAndJoinOrDie
    {
        private static void Prefix(Actor __instance, ref float pDamage, AttackType pAttackType)
        {
            if (pAttackType != AttackType.Starvation || pDamage <= 0f || __instance?.kingdom == null) return;
            var admin = ModClass.I?.KingdomAdminSystem;
            if (admin == null) return;

            if (admin.HasDevelopment(__instance.kingdom, "dev_spec_bountiful_realm"))
                pDamage *= 0.50f;
            else if (admin.HasDevelopment(__instance.kingdom, "dev_ever_normal_granary"))
                pDamage *= 0.75f;
        }

        private static void Postfix(Actor __instance, AttackType pAttackType, BaseSimObject pAttacker)
        {
            if (pAttackType != AttackType.Weapon || pAttacker == null || !pAttacker.isActor() || !__instance.isAlive()) return;
            var attacker = pAttacker.a;
            if (attacker == null || !attacker.isKingdomCiv() || attacker.kingdom == __instance.kingdom) return;
            if (!__instance.isKingdomCiv() && (__instance.kingdom == null || !__instance.kingdom.isNomads())) return;
            if (!__instance.isSapient() || __instance.hasTag("strong_mind")) return;
            if (__instance.getHealthRatio() > 0.30f) return;

            if (ModClass.I?.KingdomAdminSystem?.HasDevelopment(attacker.kingdom, "dev_spec_join_or_die") == true
                && Randy.randomChance(0.30f))
            {
                __instance.removeFromPreviousFaction();
                __instance.joinKingdom(attacker.kingdom);
                attacker.clearAttackTarget();
                __instance.clearAttackTarget();
                __instance.applyRandomForce();
            }
        }
    }

    [HarmonyPatch(typeof(Actor), nameof(Actor.addStatusEffect), typeof(StatusAsset), typeof(float), typeof(bool))]
    internal static class PatchHerbalCareStatusDuration
    {
        private static void Prefix(Actor __instance, StatusAsset pStatusAsset, ref float pOverrideTimer)
        {
            if (pStatusAsset == null || __instance?.kingdom == null) return;
            string id = pStatusAsset.id;
            if (id != "poisoned" && id != "cough" && id != "ash_fever" && id != "plague") return;
            if (__instance.hasStatus(id) && !pStatusAsset.allow_timer_reset && pOverrideTimer == 0f) return;

            if (ModClass.I?.KingdomAdminSystem?.HasDevelopment(__instance.kingdom, "dev_herbal_care") == true)
            {
                float baseDuration = pOverrideTimer > 0f ? pOverrideTimer : pStatusAsset.duration;
                pOverrideTimer = Mathf.Max(1f, baseDuration * 0.75f);
            }
        }
    }

    [HarmonyPatch(typeof(Actor), "updateAge")]
    internal static class PatchAnnualDrillHealth
    {
        private static void Postfix(Actor __instance)
        {
            if (__instance == null || !__instance.isAlive() || __instance.kingdom == null || !__instance.isAdult()) return;
            if (ModClass.I?.KingdomAdminSystem?.HasDevelopment(__instance.kingdom, "dev_annual_drill") != true) return;

            int year = Date.getCurrentYear();
            __instance.data.get(Ne2Const.DataActorDrillYear, out int lastYear, int.MinValue);
            if (lastYear >= year) return;
            __instance.data.set(Ne2Const.DataActorDrillYear, year);

            if (Randy.randomChance(0.05f))
            {
                __instance.data.get(Ne2Const.DataActorDrillHealth, out int bonusHp, 0);
                __instance.data.set(Ne2Const.DataActorDrillHealth, bonusHp + 2);
                __instance.setStatsDirty();
            }
        }
    }

    [HarmonyPatch(typeof(Actor), "updateStats")]
    internal static class PatchDevAndCityResidentStats
    {
        private static void Prefix(Actor __instance, out bool __state)
            => __state = __instance != null && __instance.isStatsDirty();

        private static void Postfix(Actor __instance, bool __state)
        {
            if (!__state || __instance == null || !__instance.isAlive() || __instance.stats == null) return;
            var mod = ModClass.I;
            if (mod == null) return;

            // 1. Kingdom Development base_stats & persistent annual drill HP
            var kingdom = __instance.kingdom;
            if (kingdom != null && !kingdom.isRekt() && kingdom.isCiv())
            {
                var adminState = mod.KingdomAdminManager?.Get(kingdom);
                var devLib = mod.KingdomDevLibrary;
                if (adminState != null && devLib != null && adminState.OwnedDevNodes.Count > 0)
                {
                    foreach (string id in adminState.OwnedDevNodes)
                    {
                        var node = devLib.Get(id);
                        if (node?.base_stats != null && !node.base_stats.isEmpty())
                            __instance.stats.mergeStats(node.base_stats);
                    }
                }
            }

            __instance.data.get(Ne2Const.DataActorDrillHealth, out int drillHp, 0);
            if (drillHp > 0) __instance.stats["health"] += drillHp;

            // 2. City Technology resident & garrison numerical bonuses
            var city = __instance.city;
            var techSys = mod.CityTechnologySystem;
            if (city != null && !city.isRekt() && techSys != null)
            {
                float cleanWater = techSys.GetNumericalEffect(city, "tech_clean_water");
                if (cleanWater > 0f) __instance.stats["health"] += cleanWater;

                float publicHealth = techSys.GetNumericalEffect(city, "tech_public_health");
                if (publicHealth > 0f) __instance.stats["lifespan"] += publicHealth;

                float granaryHaven = techSys.GetNumericalEffect(city, "tech_spec_granary_haven");
                if (granaryHaven > 0f)
                {
                    __instance.stats["health"] += granaryHaven;
                    __instance.stats["lifespan"] += 3f;
                }

                if (__instance.isWarrior())
                {
                    float eliteArsenal = techSys.GetNumericalEffect(city, "tech_spec_elite_arsenal");
                    if (eliteArsenal > 0f) __instance.stats["health"] += eliteArsenal;
                }

                if (__instance.current_tile?.zone?.city == city)
                {
                    float fortWalls = techSys.GetNumericalEffect(city, "tech_spec_fortress_walls");
                    if (fortWalls > 0f) __instance.stats["armor"] += fortWalls;
                }
            }
        }
    }

    [HarmonyPatch(typeof(City), nameof(City.makeWarrior))]
    internal static class PatchRecruitDrillXp
    {
        private static void Postfix(City __instance, Actor pActor)
        {
            if (__instance == null || pActor == null || !pActor.isWarrior()) return;
            var techSys = ModClass.I?.CityTechnologySystem;
            if (techSys == null) return;

            float drillXp = techSys.GetNumericalEffect(__instance, "tech_drill_manual");
            if (drillXp <= 0f) return;
            if (techSys.GetNumericalEffect(__instance, "tech_spec_elite_arsenal") > 0f)
                drillXp *= 2f;
            pActor.addExperience(Mathf.RoundToInt(drillXp));
        }
    }

    [HarmonyPatch(typeof(City), "updateCapture")]
    internal static class PatchWatchtowerDefensePoints
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var addPoints = AccessTools.Method(typeof(City), "addCapturePoints", new[] { typeof(Kingdom), typeof(int) });
            var towerPoints = AccessTools.Method(typeof(PatchWatchtowerDefensePoints), nameof(AddTowerPoints));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(addPoints))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = towerPoints;
                }
                yield return instruction;
            }
        }

        private static void AddTowerPoints(City city, Kingdom defender, int nativePoints)
        {
            if (city != null && defender == city.kingdom && nativePoints > 0)
            {
                int towers = city.countBuildingsType("type_watch_tower");
                if (towers > 0)
                {
                    int bonusPerTower = 0;
                    if (ModClass.I?.KingdomAdminSystem?.HasDevelopment(defender, "dev_spec_tower_expansion") == true)
                        bonusPerTower += 2;
                    if (ModClass.I?.CityTechnologySystem?.GetNumericalEffect(city, "tech_garrison_watch") > 0f)
                        bonusPerTower += 2;
                    if (ModClass.I?.CityTechnologySystem?.GetNumericalEffect(city, "tech_spec_fortress_walls") > 0f)
                        bonusPerTower += 1;
                    nativePoints += towers * bonusPerTower;
                }
            }
            city.addCapturePoints(defender, nativePoints);
        }
    }
}
