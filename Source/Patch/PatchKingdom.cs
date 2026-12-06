using HarmonyLib;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchKingdom
    {
        [HarmonyPatch(typeof(Kingdom), "Dispose")]
        [HarmonyPrefix]
        private static void OnKingdomDispose(Kingdom __instance)
        {
            ModClass.I?.KingdomAdminManager?.Remove(__instance);
            ModClass.I?.KingdomInstitutions?.Remove(__instance);
        }

        [HarmonyPatch(typeof(Kingdom), nameof(Kingdom.setCapital))]
        [HarmonyPrefix]
        private static void BeforeSetCapital(Kingdom __instance, out City __state)
        {
            __state = __instance?.capital;
        }

        [HarmonyPatch(typeof(Kingdom), nameof(Kingdom.setCapital))]
        [HarmonyPostfix]
        private static void AfterSetCapital(Kingdom __instance, City pCity, City __state)
        {
            if (SmoothLoader.isLoading() || __instance == null || __instance.isRekt() || pCity == null || pCity.isRekt())
                return;

            var inst = ModClass.I?.KingdomInstitutions;
            if (inst == null) return;

            if (__state != null && __state != pCity && !__state.isRekt() && __state.kingdom == __instance)
            {
                inst.OnNormalCapitalRelocated(__instance, __state, pCity);
            }
            else
            {
                inst.TryRestorePendingArchive(__instance, pCity);
            }
        }
    }
}
