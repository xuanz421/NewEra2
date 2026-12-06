using HarmonyLib;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchClanWindow
    {
        [HarmonyPatch(typeof(ClanWindow), "showTopPartInformation")]
        [HarmonyPostfix]
        private static void OnShowTopPartInformation(ClanWindow __instance)
        {
            UI.ClanAffairsTab.Ensure(__instance);
        }
    }
}
