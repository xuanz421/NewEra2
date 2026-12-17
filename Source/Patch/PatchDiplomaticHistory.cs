using HarmonyLib;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchDiplomaticHistory
    {
        [HarmonyPatch(typeof(DiplomacyManager), nameof(DiplomacyManager.startWar))]
        [HarmonyPostfix]
        private static void AfterWarStarted(War __result)
        {
            if (__result != null) ModClass.I?.HistorySystem?.RecordWar(__result, null);
        }

        [HarmonyPatch(typeof(War), nameof(War.endForSides))]
        [HarmonyPostfix]
        private static void AfterWarEnded(War __instance, WarWinner pWinner)
            => ModClass.I?.HistorySystem?.RecordWar(__instance, pWinner);

        [HarmonyPatch(typeof(AllianceManager), nameof(AllianceManager.newAlliance))]
        [HarmonyPostfix]
        private static void AfterAllianceFormed(Alliance __result)
            => ModClass.I?.HistorySystem?.RecordAlliance(__result, false);

        [HarmonyPatch(typeof(AllianceManager), nameof(AllianceManager.dissolveAlliance))]
        [HarmonyPrefix]
        private static void BeforeAllianceDissolved(Alliance pAlliance)
            => ModClass.I?.HistorySystem?.RecordAlliance(pAlliance, true);
    }
}
