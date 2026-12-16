using ai.behaviours;
using HarmonyLib;
using NewEra2.Gameplay;

namespace NewEra2.Patch
{
    [HarmonyPatch(typeof(PlotManager), nameof(PlotManager.tryStartPlot))]
    internal static class PatchKnowledgePlotGates
    {
        private static bool Prefix(Actor pActor, PlotAsset pPlotAsset)
        {
            if (pPlotAsset == null || pActor == null) return true;
            if (pPlotAsset.id == "new_book")
                return Ne2KnowledgeRules.CanWriteAnyBook(pActor);

            if ((pPlotAsset.id == "culture_divide" || pPlotAsset.id == "language_split")
                && pActor.kingdom != null && !pActor.kingdom.isRekt()
                && ModClass.I?.KingdomAdminSystem?.HasDevelopment(pActor.kingdom, "dev_true_roots") == true)
            {
                // Significantly suppress domestic cultural/linguistic fragmentation when dev_true_roots is held
                if (Randy.randomChance(0.85f)) return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(BookManager), nameof(BookManager.generateNewBook))]
    internal static class PatchBookWriteFeedback
    {
        private static bool Prefix(Actor pActor, ref Book __result)
        {
            if (pActor == null || Ne2KnowledgeRules.CanWriteAnyBook(pActor)) return true;
            __result = null;
            return false;
        }

        private static void Postfix(Actor pActor, Book __result)
        {
            Ne2KnowledgeRules.OnBookWritten(pActor, __result);
        }
    }

    [HarmonyPatch(typeof(BehFinishReading), "checkBookValueBonuses")]
    internal static class PatchReadingBonuses
    {
        private static bool Prefix(Actor pActor, Book pBook)
        {
            if (pActor == null || pBook == null) return true;
            var admin = ModClass.I?.KingdomAdminSystem;
            var kingdom = pActor.kingdom;
            bool hasLovers = admin != null && kingdom != null && admin.HasDevelopment(kingdom, "dev_reading_lovers");
            bool hasAttentive = admin != null && kingdom != null && admin.HasDevelopment(kingdom, "dev_attentive_read");

            int happiness = pBook.getHappiness();
            int experience = pBook.getExperience();
            if (hasLovers && happiness < 0) happiness = -happiness;
            if (hasAttentive) experience *= 2;

            pActor.changeHappiness("just_read_book", happiness);
            pActor.addExperience(experience);
            pActor.addMana(pBook.getMana());
            Ne2KnowledgeRules.OnBookRead(pActor);
            return false;
        }
    }

    [HarmonyPatch(typeof(Actor), nameof(Actor.addExperience))]
    internal static class PatchFastLearners
    {
        private static void Prefix(Actor __instance, ref int pValue)
        {
            if (pValue <= 0 || __instance?.kingdom == null) return;
            if (ModClass.I?.KingdomAdminSystem?.HasDevelopment(__instance.kingdom, "dev_fast_learners") == true)
                pValue *= 2;
        }
    }

    [HarmonyPatch(typeof(Actor), nameof(Actor.levelUp))]
    internal static class PatchTrainingPotential
    {
        private static bool Prefix(Actor __instance)
        {
            if (__instance?.kingdom == null
                || ModClass.I?.KingdomAdminSystem?.HasDevelopment(__instance.kingdom, "dev_training_pot") != true)
                return true;

            int expToLevel = __instance.getExpToLevelup();
            int maxLevel = __instance.getMaxPossibleLevel();
            __instance.data.experience = 0;
            __instance.data.level = __instance.data.level + 2 > maxLevel ? maxLevel : __instance.data.level + 2;
            if (__instance.data.level >= maxLevel)
                __instance.data.experience = expToLevel;
            __instance.setStatsDirty();
            EffectsLibrary.showMetaEventEffect("fx_experience_gain", __instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(BehFinishTalk), "tryToSpreadCulture")]
    internal static class PatchExpertiseExchange
    {
        private static void Postfix(Actor pActor, Actor pTarget)
        {
            var admin = ModClass.I?.KingdomAdminSystem;
            if (admin == null || pActor == null || pTarget == null) return;
            if ((pActor.kingdom != null && admin.HasDevelopment(pActor.kingdom, "dev_expertise_talk"))
                || (pTarget.kingdom != null && admin.HasDevelopment(pTarget.kingdom, "dev_expertise_talk")))
            {
                pActor.addExperience(10);
                pTarget.addExperience(10);
            }
        }
    }

    [HarmonyPatch(typeof(BabyHelper), nameof(BabyHelper.applyParentsMeta))]
    internal static class PatchAncestorsKnowledge
    {
        private static void Postfix(Actor pParent1, Actor pParent2, Actor pBaby)
        {
            ApplyParent(pParent1, pBaby);
            ApplyParent(pParent2, pBaby);
        }

        private static void ApplyParent(Actor parent, Actor baby)
        {
            if (parent == null || baby == null || parent.kingdom == null) return;
            if (ModClass.I?.KingdomAdminSystem?.HasDevelopment(parent.kingdom, "dev_spec_ancestors_know") != true) return;
            string attr = BabyHelper.getBestAtribute(parent);
            if (!string.IsNullOrEmpty(attr))
            {
                baby.data[attr] = (float)(int)parent.data[attr] * 0.5f + 1f;
            }
        }
    }

    [HarmonyPatch(typeof(Culture), nameof(Culture.hasTrueRoots))]
    internal static class PatchCultureTrueRoots
    {
        private static void Postfix(Culture __instance, ref bool __result)
        {
            if (__result || __instance == null || World.world?.kingdoms == null) return;
            var admin = ModClass.I?.KingdomAdminSystem;
            if (admin == null) return;
            foreach (var k in World.world.kingdoms)
            {
                if (k != null && !k.isRekt() && k.culture == __instance && admin.HasDevelopment(k, "dev_true_roots"))
                {
                    __result = true;
                    return;
                }
            }
        }
    }
}
