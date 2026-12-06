using HarmonyLib;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchCultureWindow
    {
        [HarmonyPatch(typeof(CultureWindow), "showTopPartInformation")]
        [HarmonyPostfix]
        private static void OnShowTopPartInformation(CultureWindow __instance)
        {
            UI.CultureCivTab.OnCultureWindowShow(__instance);
        }
    }
}
