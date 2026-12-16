using ai.behaviours;
using HarmonyLib;
using NewEra2.Gameplay;

namespace NewEra2.Patch
{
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
                pCity.addResourcesToRandomStockpile("stone", 1);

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
            if (ModClass.I?.KingdomAdminSystem?.HasDevelopment(__instance.kingdom, "dev_dense_quarters") == true)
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
