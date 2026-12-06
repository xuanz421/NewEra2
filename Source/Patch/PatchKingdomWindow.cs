using HarmonyLib;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchKingdomWindow
    {
        [HarmonyPatch(typeof(KingdomWindow), nameof(KingdomWindow.showTopPartInformation))]
        [HarmonyPostfix]
        private static void OnShowTopPartInformation(KingdomWindow __instance)
        {
            UI.KingdomManagementTab.Ensure(__instance);
        }
    }
}
