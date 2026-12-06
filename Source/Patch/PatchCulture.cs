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
    }
}
