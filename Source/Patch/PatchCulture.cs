using HarmonyLib;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchCulture
    {
        [HarmonyPatch(typeof(Culture), "Dispose")]
        [HarmonyPostfix]
        private static void OnCultureDispose(Culture __instance)
        {
            ModClass.I?.CivTreeManager?.Remove(__instance);
        }

        [HarmonyPatch(typeof(Culture), nameof(Culture.loadData))]
        [HarmonyPrefix]
        private static void OnCultureLoadData(Culture __instance)
        {
            ModClass.I?.CivTreeManager?.Remove(__instance);
        }

        [HarmonyPatch(typeof(Culture), "recalcBaseStats")]
        [HarmonyPostfix]
        private static void OnCultureRecalcBaseStats(Culture __instance)
        {
            ModClass.I?.CivTreeSystem?.ApplyCultureBaseStats(__instance);
        }

        [HarmonyPatch(typeof(Culture), nameof(Culture.cloneAndEvolveOnomastics))]
        [HarmonyPostfix]
        private static void OnCultureCloneAndEvolve(Culture __instance, Culture pFrom)
        {
            ModClass.I?.CivTreeSystem?.HandleCultureDivide(__instance, pFrom);
        }
    }
}
