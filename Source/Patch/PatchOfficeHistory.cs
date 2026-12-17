using HarmonyLib;
using NewEra2.History;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchOfficeHistory
    {
        [HarmonyPatch(typeof(SavedMap), nameof(SavedMap.create))]
        [HarmonyPrefix]
        private static void BeforeWorldSnapshot() => ModClass.I?.HistorySystem?.SaveLedger();

        [HarmonyPatch(typeof(Kingdom), nameof(Kingdom.setKing))]
        [HarmonyPostfix]
        private static void AfterSetKing(Kingdom __instance, Actor pActor, bool pFromLoad)
        {
            if (pFromLoad || SmoothLoader.isLoading() || pActor == null || __instance.king != pActor) return;
            int year = Date.getCurrentYear();
            ModClass.I?.HistorySystem?.ChangeOffice(__instance, pActor.city, pActor, OfficeRole.King, year);
            ModClass.I?.KingdomAdminSystem?.OnSuccession(__instance, year);
        }

        [HarmonyPatch(typeof(Kingdom), nameof(Kingdom.removeKing))]
        [HarmonyPostfix]
        private static void AfterRemoveKing(Kingdom __instance)
        {
            if (SmoothLoader.isLoading() || __instance.data == null || __instance.king != null) return;
            ModClass.I?.HistorySystem?.EndOffice(OfficeRole.King, __instance.getID(), Date.getCurrentYear());
        }

        [HarmonyPatch(typeof(City), nameof(City.setLeader))]
        [HarmonyPostfix]
        private static void AfterSetLeader(City __instance, Actor pActor, bool pNew)
        {
            if (!pNew || SmoothLoader.isLoading() || pActor == null || __instance.leader != pActor) return;
            ModClass.I?.HistorySystem?.ChangeOffice(__instance.kingdom, __instance, pActor, OfficeRole.CityLeader, Date.getCurrentYear());
        }

        [HarmonyPatch(typeof(City), nameof(City.removeLeader))]
        [HarmonyPostfix]
        private static void AfterRemoveLeader(City __instance)
        {
            if (SmoothLoader.isLoading() || __instance.data == null || __instance.leader != null) return;
            ModClass.I?.HistorySystem?.EndOffice(OfficeRole.CityLeader, __instance.getID(), Date.getCurrentYear());
        }
    }
}
