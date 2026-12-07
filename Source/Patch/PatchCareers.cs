using ai.behaviours;
using HarmonyLib;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchCareers
    {
        [HarmonyPatch(typeof(Actor), nameof(Actor.Dispose))]
        [HarmonyPrefix]
        private static void OnActorDispose(Actor __instance)
        {
            ModClass.I?.CareerSystem?.RemoveActor(__instance);
        }

        [HarmonyPatch(typeof(Actor), "updateStats")]
        [HarmonyPostfix]
        private static void AfterActorUpdateStats(Actor __instance)
        {
            var cs = ModClass.I?.CareerSystem;
            if (cs == null || __instance?.data == null || __instance.stats == null) return;
            if (!cs.TryGetBonusStats(__instance.data.id, out short hp, out byte dmg, out byte armor, out short stam))
                return;

            if (hp > 0) __instance.stats["health"] += hp;
            if (dmg > 0) __instance.stats["damage"] += dmg;
            if (armor > 0) __instance.stats["armor"] += armor;
            if (stam > 0) __instance.stats["stamina"] += stam;
        }

        [HarmonyPatch(typeof(Actor), nameof(Actor.addTrait), typeof(ActorTrait), typeof(bool))]
        [HarmonyPrefix]
        private static bool BeforeActorAddTrait(Actor __instance, ActorTrait pTrait, ref bool __result)
        {
            var cs = ModClass.I?.CareerSystem;
            if (cs != null && cs.DisableImmortality && pTrait != null && pTrait.id == "immortal"
                && __instance != null && !__instance.isRekt() && __instance.isSapient())
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.saveWorldToDirectory))]
        [HarmonyPrefix]
        private static void BeforeSaveWorldToDirectory()
        {
            ModClass.I?.CareerSystem?.FlushAllToActorData();
        }

        [HarmonyPatch(typeof(SaveManager), nameof(SaveManager.saveMapData))]
        [HarmonyPrefix]
        private static void BeforeSaveMapData()
        {
            ModClass.I?.CareerSystem?.FlushAllToActorData();
        }

        // 1 & 3a. Harvesting (crops/plants/hives/trees) & Surface Mineral Deposit Mining
        [HarmonyPatch(typeof(BehExtractResourcesFromBuilding), nameof(BehExtractResourcesFromBuilding.execute))]
        [HarmonyPostfix]
        private static void AfterExtractResourcesFromBuilding(Actor pActor)
        {
            var cs = ModClass.I?.CareerSystem;
            if (cs == null || pActor == null) return;
            var bAsset = pActor.beh_building_target?.asset;
            if (bAsset == null) return;

            if (bAsset.building_type == BuildingType.Building_Mineral)
                cs.RecordActivity(pActor, cs.Library.ChMine, 1);
            else
                cs.RecordActivity(pActor, cs.Library.ChHarvest, 1);
        }

        // 2. Fishing (boat catch credited to city fisher / citizen)
        [HarmonyPatch(typeof(BehBoatCollectFish), nameof(BehBoatCollectFish.execute))]
        [HarmonyPostfix]
        private static void AfterBoatCollectFish(Actor pActor)
        {
            ModClass.I?.CareerSystem?.RecordBoatFishingCatch(pActor);
        }

        // 3b. Mine Shaft Extraction (deduplicated: only counts when loot increased from successful mineral extraction)
        [HarmonyPatch(typeof(BehGetResourcesFromMine), nameof(BehGetResourcesFromMine.execute))]
        [HarmonyPrefix]
        private static void BeforeMineExecute(Actor pActor, out int __state)
        {
            __state = pActor?.data?.loot ?? 0;
        }

        [HarmonyPatch(typeof(BehGetResourcesFromMine), nameof(BehGetResourcesFromMine.execute))]
        [HarmonyPostfix]
        private static void AfterMineExecute(Actor pActor, int __state)
        {
            if (pActor?.data != null && pActor.data.loot > __state)
            {
                var cs = ModClass.I?.CareerSystem;
                cs?.RecordActivity(pActor, cs.Library.ChMine, 1);
            }
        }

        // 4. Forging / Blacksmith Behavioral Proxy (adds smith quality tries & counts only completed crafts)
        [HarmonyPatch(typeof(ItemCrafting), nameof(ItemCrafting.craftItem))]
        [HarmonyPrefix]
        private static void BeforeCraftItem(Actor pActor, ref int pTries, City pCity)
        {
            var cs = ModClass.I?.CareerSystem;
            if (cs == null) return;
            int bonus = cs.GetCitySmithCraftingBonusTries(pActor, pCity);
            if (bonus > 0) pTries += bonus;
        }

        [HarmonyPatch(typeof(ItemCrafting), nameof(ItemCrafting.craftItem))]
        [HarmonyPostfix]
        private static void AfterCraftItem(Actor pActor, City pCity, bool __result)
        {
            if (__result)
            {
                ModClass.I?.CareerSystem?.RecordEquipmentForged(pActor, pCity);
            }
        }

        // 5. Building Construction
        [HarmonyPatch(typeof(BehBuildTarget), nameof(BehBuildTarget.execute))]
        [HarmonyPrefix]
        private static void BeforeBuildTarget(Actor pActor, out bool __state)
        {
            __state = pActor?.beh_building_target != null && pActor.beh_building_target.isUnderConstruction();
        }

        [HarmonyPatch(typeof(BehBuildTarget), nameof(BehBuildTarget.execute))]
        [HarmonyPostfix]
        private static void AfterBuildTarget(Actor pActor, bool __state)
        {
            if (__state)
            {
                var cs = ModClass.I?.CareerSystem;
                cs?.RecordActivity(pActor, cs.Library.ChBuild, 1);
            }
        }

        // 6. Combat Kills
        [HarmonyPatch(typeof(Actor), nameof(Actor.newKillAction))]
        [HarmonyPostfix]
        private static void AfterNewKillAction(Actor __instance)
        {
            var cs = ModClass.I?.CareerSystem;
            cs?.RecordActivity(__instance, cs.Library.ChCombat, 3);
        }

        // 7. Governance Appointment
        [HarmonyPatch(typeof(City), nameof(City.setLeader))]
        [HarmonyPostfix]
        private static void AfterSetCityLeader(Actor pActor, bool pNew)
        {
            if (pNew && pActor != null)
            {
                var cs = ModClass.I?.CareerSystem;
                cs?.RecordActivity(pActor, cs.Library.ChGovern, 3);
            }
        }

        // 8. Vanilla Book Writing
        [HarmonyPatch(typeof(BookManager), nameof(BookManager.newBook))]
        [HarmonyPostfix]
        private static void AfterNewVanillaBook(Actor pActor, Book __result)
        {
            if (__result != null && pActor != null)
            {
                var cs = ModClass.I?.CareerSystem;
                cs?.RecordActivity(pActor, cs.Library.ChScholar, 5);
            }
        }
    }
}
