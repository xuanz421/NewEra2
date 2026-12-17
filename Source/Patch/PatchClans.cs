using HarmonyLib;
using NewEra2.Clans;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchClans
    {
        [HarmonyPatch(typeof(ClanManager), nameof(ClanManager.newClan))]
        [HarmonyPostfix]
        private static void AfterClanCreated(Actor pFounder, Clan __result)
        {
            if (pFounder == null || pFounder.clan != __result || ModClass.I?.ClanAffairsSystem?.FoundingOfficer == pFounder) return;
            ModClass.I?.HistorySystem?.RecordClanEvent(__result, "clan_created", pFounder);
        }

        [HarmonyPatch(typeof(Clan), nameof(Clan.setChief))]
        [HarmonyPostfix]
        private static void AfterChiefChanged(Clan __instance, Actor pActor)
        {
            var chiefs = __instance.data?.past_chiefs;
            if (pActor == null || chiefs == null || chiefs.Count < 2 || __instance.data.chief_id != pActor.getID()) return;
            var previous = chiefs[chiefs.Count - 2];
            if (previous.id != pActor.getID())
                ModClass.I?.HistorySystem?.RecordClanEvent(__instance, "clan_succession", pActor, previous);
        }

        [HarmonyPatch(typeof(ClanManager), nameof(ClanManager.removeObject))]
        [HarmonyPrefix]
        private static void BeforeClanRemoved(Clan pClan)
        {
            if (pClan?.data == null) return;
            ModClass.I?.HistorySystem?.RecordClanEvent(pClan, "clan_ended", null);
        }

        [HarmonyPatch(typeof(Clan), nameof(Clan.Dispose))]
        [HarmonyPrefix]
        private static void OnClanDispose(Clan __instance)
        {
            ModClass.I?.ClanAffairsManager?.Remove(__instance);
        }

        [HarmonyPatch(typeof(Clan), nameof(Clan.getMaxMembers))]
        [HarmonyPostfix]
        private static void AfterGetMaxMembers(Clan __instance, ref int __result)
        {
            // Keep 0 untouched (0 means unlimited capacity in vanilla Clan.isFull)
            if (__result <= 0 || __instance == null || __instance.isRekt()) return;
            int extra = ModClass.I?.ClanAffairsSystem?.GetExtraMemberCapacity(__instance) ?? 0;
            if (extra > 0)
            {
                __result += extra;
            }
        }

        /// <summary>
        /// Ensures direct living unclanned children join a newly founded Clan even if they already
        /// formed their own nuclear Family prior to a parent's OnTenure ennoblement.
        /// </summary>
        [HarmonyPatch(typeof(ClanManager), nameof(ClanManager.convertFamilyToClan))]
        [HarmonyPostfix]
        private static void AfterConvertFamilyToClan(Actor pFounder, Clan pNewClan)
        {
            ClanAffairsSystem.AdoptDirectUnclannedChildren(pFounder, pNewClan);
        }

        /// <summary>
        /// Vanilla BabyHelper.checkGreatClan only passes Clans from Kings and CityLeaders,
        /// which would cause Chief Officer-founded noble houses and ordinary clan members to go extinct
        /// in one generation. When neither parent is King/CityLeader, allow babies to inherit a parent's
        /// Clan (subject to vanilla !clan.isFull() check in BabyHelper.applyParentsMeta).
        /// </summary>
        [HarmonyPatch(typeof(BabyHelper), nameof(BabyHelper.checkGreatClan))]
        [HarmonyPostfix]
        private static void AfterCheckGreatClan(Actor pParent1, Actor pParent2, ref Clan __result)
        {
            if (__result != null) return;

            Clan c1 = pParent1 != null && !pParent1.isRekt() && pParent1.clan != null && !pParent1.clan.isRekt()
                ? pParent1.clan
                : null;
            Clan c2 = pParent2 != null && !pParent2.isRekt() && pParent2.clan != null && !pParent2.clan.isRekt()
                ? pParent2.clan
                : null;

            if (c1 == null)
            {
                __result = c2;
                return;
            }
            if (c2 == null || c1 == c2)
            {
                __result = c1;
                return;
            }

            float s1 = ScoreParentClanForInheritance(pParent1, c1);
            float s2 = ScoreParentClanForInheritance(pParent2, c2);
            __result = s1 >= s2 ? c1 : c2;
        }

        private static float ScoreParentClanForInheritance(Actor parent, Clan clan)
        {
            var clanSys = ModClass.I?.ClanAffairsSystem;
            float score = 0f;
            if (clanSys != null)
            {
                if (clanSys.IsKingdomChiefOfficer(parent)) score += 1000f;
                score += clanSys.GetClanInfluence(clan);
            }
            if (clan.getChief() == parent) score += 500f;
            return score;
        }
    }
}
