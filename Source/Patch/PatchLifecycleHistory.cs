using HarmonyLib;
using NewEra2.History;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchLifecycleHistory
    {
        [HarmonyPatch(typeof(KingdomManager), nameof(KingdomManager.makeNewCivKingdom))]
        [HarmonyPostfix]
        private static void AfterKingdomCreated(Kingdom __result)
        {
            if (__result?.data == null || SmoothLoader.isLoading()) return;
            ModClass.I?.HistorySystem?.RecordLifecycle(Ne2HistoryEntityType.Kingdom, __result.getID(), __result.name, "kingdom_created");
        }

        [HarmonyPatch(typeof(KingdomManager), nameof(KingdomManager.removeObject))]
        [HarmonyPrefix]
        private static void BeforeKingdomRemoved(Kingdom pKingdom)
        {
            if (pKingdom?.data == null || SmoothLoader.isLoading() || !pKingdom.isCiv()) return;
            ModClass.I?.HistorySystem?.RecordLifecycle(Ne2HistoryEntityType.Kingdom, pKingdom.getID(), pKingdom.name, "kingdom_ended");
        }

        [HarmonyPatch(typeof(CityManager), nameof(CityManager.buildNewCity))]
        [HarmonyPostfix]
        private static void AfterCityCreated(City __result)
        {
            if (__result?.data == null || SmoothLoader.isLoading()) return;
            ModClass.I?.HistorySystem?.RecordLifecycle(Ne2HistoryEntityType.City, __result.getID(), __result.name, "city_created");
        }

        [HarmonyPatch(typeof(CityManager), nameof(CityManager.removeObject))]
        [HarmonyPrefix]
        private static void BeforeCityRemoved(City pObject)
        {
            if (pObject?.data == null || SmoothLoader.isLoading()) return;
            ModClass.I?.HistorySystem?.RecordLifecycle(Ne2HistoryEntityType.City, pObject.getID(), pObject.name, "city_ended");
        }
    }
}
