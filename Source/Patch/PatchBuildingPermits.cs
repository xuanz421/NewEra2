using ai.behaviours;
using HarmonyLib;
using NewEra2.CityResearch;
using NewEra2.Gameplay;

namespace NewEra2.Patch
{
    [HarmonyPatch(typeof(Building), nameof(Building.completeConstruction))]
    internal static class PatchConstructionPractice
    {
        private static void Prefix(Building __instance, out bool __state)
            => __state = !SmoothLoader.isLoading() && __instance.isUnderConstruction();

        private static void Postfix(Building __instance, bool __state)
        {
            if (!__state || __instance.city == null || __instance.isUnderConstruction()) return;
            var asset = __instance.asset;
            var system = ModClass.I?.CityTechnologySystem;
            if (asset == null || system == null) return;
            string technology = asset.type switch
            {
                "type_mine" => "tech_mine",
                "type_library" => "tech_library",
                "type_market" => "tech_market",
                "type_statue" => "tech_statue",
                "type_temple" => "tech_temple",
                "type_barracks" => "tech_barracks",
                "type_watch_tower" => "tech_watchtower",
                "type_docks" when asset.id.StartsWith("fishing_docks_") => "tech_port_1",
                "type_docks" when asset.id.StartsWith("docks_") => "tech_port_2",
                "type_windmill" when asset.id.EndsWith("_1") => "tech_windmill_2",
                _ => null
            };
            if (asset.id.StartsWith("house_") || asset.id.StartsWith("hall_"))
            {
                bool house = asset.id.StartsWith("house_");
                if (int.TryParse(asset.id.Substring(asset.id.LastIndexOf('_') + 1), out int level)
                    && level >= 0 && level < (house ? 6 : 3))
                    technology = (house ? "tech_house_" : "tech_hall_") + (level + 1);
            }
            var city = __instance.city;
            if (technology != null) system.RecordPractice(city, technology, PracticeSource.Construction);
            if (Ne2BuildingRules.IsStoneHousing(asset)) system.RecordActivity(city, "tech_stone_masonry");
            if (Ne2BuildingRules.IsWoodHousing(asset)) system.RecordActivity(city, "tech_carpentry_joinery");
            if (asset.type == "type_hall" || asset.type == "type_library" || asset.type == "type_temple")
                system.RecordActivity(city, "tech_public_builders");
        }
    }

    [HarmonyPatch(typeof(CityBehBuild), nameof(CityBehBuild.canUseBuildAsset))]
    internal static class PatchBuildOrderPermit
    {
        private static bool Prefix(BuildOrder pBuildAsset, City pCity, ref bool __result)
        {
            if (Ne2BuildingRules.CanUseOrder(pBuildAsset, pCity)) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(CityBehBuild), nameof(CityBehBuild.upgradeBuilding))]
    internal static class PatchBuildingUpgradePermitAndRefund
    {
        private static bool Prefix(Building pBuilding, City pCity, ref bool __result)
        {
            if (Ne2BuildingRules.CanUpgrade(pBuilding, pCity)) return true;
            __result = false;
            return false;
        }

        private static void Postfix(Building pBuilding, City pCity, bool __result)
        {
            if (!__result || pBuilding?.asset == null || pCity == null || DebugConfig.isOn(DebugOption.CityInfiniteResources))
                return;

            var techSys = ModClass.I?.CityTechnologySystem;
            if (techSys == null || !Ne2BuildingRules.IsStoneHousing(pBuilding.asset)) return;

            float masonryChance = techSys.GetNumericalEffect(pCity, "tech_stone_masonry");
            if (masonryChance > 0f && Randy.randomChance(masonryChance))
            {
                pCity.addResourcesToRandomStockpile("stone", 1);
                techSys.RecordPractice(pCity, "tech_stone_masonry", PracticeSource.Construction);
            }

            if (techSys.GetNumericalEffect(pCity, "tech_spec_crane_rigging") > 0f && Randy.randomChance(0.25f))
            {
                var cost = pBuilding.asset.cost;
                if (cost.stone > 0) pCity.addResourcesToRandomStockpile("stone", 1);
                else if (cost.wood > 0) pCity.addResourcesToRandomStockpile("wood", 1);
            }
        }
    }

    [HarmonyPatch(typeof(City), nameof(City.recalculateMaxHouses))]
    internal static class PatchDenseQuartersMaxHouses
    {
        private static void Postfix(City __instance)
        {
            if (__instance?.kingdom == null || DebugConfig.isOn(DebugOption.CityUnlimitedHouses)) return;
            if (ModClass.I?.CityTechnologySystem?.GetNumericalEffect(__instance, "tech_stone_masonry") > 0f
                || ModClass.I?.KingdomAdminSystem?.HasLegacyPermission(__instance.kingdom, "dev_dense_quarters") == true)
            {
                __instance.status.houses_max += __instance.zones.Count;
            }
        }
    }

    [HarmonyPatch(typeof(City), nameof(City.getLimitOfBuildingsType))]
    internal static class PatchWatchtowerBuildingLimit
    {
        private static void Postfix(City __instance, BuildOrder pElement, ref int __result)
        {
            if (__instance?.kingdom == null || pElement?.id != "order_watch_tower") return;
            if (ModClass.I?.KingdomAdminSystem?.HasDevelopment(__instance.kingdom, "dev_spec_tower_expansion") == true)
            {
                __result += 1;
            }
        }
    }
}
