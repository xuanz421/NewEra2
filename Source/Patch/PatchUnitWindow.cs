using HarmonyLib;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchUnitWindow
    {
        [HarmonyPatch(typeof(UnitWindow), nameof(UnitWindow.showMainInfo))]
        [HarmonyPostfix]
        private static void AfterShowMainInfo(UnitWindow __instance)
        {
            UI.UnitCareerTab.Ensure(__instance);
        }
    }
}
