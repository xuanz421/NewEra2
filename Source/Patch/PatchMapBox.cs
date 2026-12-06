using HarmonyLib;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchMapBox
    {
        [HarmonyPatch(typeof(MapBox), "startTheGame")]
        [HarmonyPostfix]
        private static void OnStartTheGame()
        {
            ModClass.I?.OnWorldStart();
        }

        [HarmonyPatch(typeof(MapBox), "clearWorld")]
        [HarmonyPostfix]
        private static void OnClearWorld()
        {
            ModClass.I?.OnWorldClear();
        }
    }
}
