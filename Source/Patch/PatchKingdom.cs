using HarmonyLib;
using NewEra2.Const;
using NewEra2.History;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchKingdom
    {
        [HarmonyPatch(typeof(Kingdom), "Dispose")]
        [HarmonyPrefix]
        private static void OnKingdomDispose(Kingdom __instance)
        {
            if (!SmoothLoader.isLoading() && __instance.data != null)
            {
                var history = ModClass.I?.HistorySystem;
                int year = Date.getCurrentYear();
                history?.EndOffice(OfficeRole.King, __instance.getID(), year);
                history?.EndOffice(OfficeRole.ChiefScientist, __instance.getID(), year);
                history?.EndOffice(OfficeRole.ChiefCulturalOfficer, __instance.getID(), year);
            }
            ModClass.I?.KingdomAdminManager?.Remove(__instance);
            ModClass.I?.KingdomInstitutions?.Remove(__instance);
        }

        [HarmonyPatch(typeof(Kingdom), nameof(Kingdom.setCapital))]
        [HarmonyPrefix]
        private static void BeforeSetCapital(Kingdom __instance, out City __state)
        {
            __state = __instance?.capital;
        }

        [HarmonyPatch(typeof(Kingdom), nameof(Kingdom.clearCapital))]
        [HarmonyPrefix]
        private static void RememberCapital(Kingdom __instance)
        {
            var city = __instance.capital;
            if (SmoothLoader.isLoading() || city?.data == null || __instance.data == null || !__instance.isCiv()) return;
            __instance.data.set(Ne2Const.DataLostCapitalId, city.getID());
            __instance.data.set(Ne2Const.DataLostCapitalName, city.name ?? string.Empty);
        }

        [HarmonyPatch(typeof(Kingdom), nameof(Kingdom.setCapital))]
        [HarmonyPostfix]
        private static void AfterSetCapital(Kingdom __instance, City pCity, City __state)
        {
            if (SmoothLoader.isLoading() || __instance == null || __instance.isRekt() || pCity == null || pCity.isRekt())
                return;

            var inst = ModClass.I?.KingdomInstitutions;
            if (__instance.capital == pCity && pCity.kingdom == __instance && pCity.isAlive())
            {
                __instance.data.get(Ne2Const.DataLostCapitalId, out long formerId, -1L);
                if (formerId >= 0)
                {
                    __instance.data.get(Ne2Const.DataLostCapitalName, out string formerName, string.Empty);
                    __instance.data.set(Ne2Const.DataLostCapitalId, -1L);
                    __instance.data.set(Ne2Const.DataLostCapitalName, string.Empty);
                    if (__state == null && formerId != pCity.getID())
                        ModClass.I?.HistorySystem?.RecordCapitalMove(__instance, formerId, formerName, pCity, true);
                }
            }

            if (__state != null && __state != pCity && !__state.isRekt() && __state.kingdom == __instance)
            {
                ModClass.I?.HistorySystem?.RecordCapitalMove(__instance, __state.getID(), __state.name, pCity, false);
                inst?.OnNormalCapitalRelocated(__instance, __state, pCity);
            }
            else
            {
                inst?.TryRestorePendingArchive(__instance, pCity);
            }
        }
    }
}
