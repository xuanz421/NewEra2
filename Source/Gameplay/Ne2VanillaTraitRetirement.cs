using System;
using System.Collections.Generic;
using HarmonyLib;

namespace NewEra2.Gameplay
{
    /// <summary>
    /// Retires the 19 acquired vanilla CultureTraits relocated into New Era 2.0's Kingdom Development
    /// and City Technology progression, while keeping innate structural traits such as "roads" intact.
    /// </summary>
    public static class Ne2VanillaTraitRetirement
    {
        public static readonly string[] RetiredTraitIds =
        {
            "ancestors_knowledge", "training_potential", "fast_learners", "expertise_exchange",
            "reading_lovers", "attentive_readers", "join_or_die", "true_roots",
            "weaponsmith_mastery", "armorsmith_mastery",
            "craft_flame_weapon", "craft_ice_weapon",
            "craft_evil_staff", "craft_white_staff", "craft_necro_staff",
            "craft_druid_staff", "craft_doctor_staff",
            "craft_shotgun", "craft_blaster"
        };

        private static readonly HashSet<string> RetiredSet = new HashSet<string>(RetiredTraitIds, StringComparer.Ordinal);

        public static bool IsRetired(string traitId) => !string.IsNullOrEmpty(traitId) && RetiredSet.Contains(traitId);

        public static void RetireAcquiredCultureTraits()
        {
            var library = AssetManager.culture_traits;
            if (library == null) return;

            var retiredAssets = new HashSet<CultureTrait>();
            for (int i = 0; i < RetiredTraitIds.Length; i++)
            {
                string id = RetiredTraitIds[i];
                var trait = library.getSimple(id);
                if (trait == null) continue;
                retiredAssets.Add(trait);
                library.list.Remove(trait);
                library.dict.Remove(id);
                library._pot_allowed_to_be_given_randomly?.RemoveAll(candidate => candidate == trait);
                for (int r = 0; r < library.list.Count; r++)
                {
                    var remaining = library.list[r];
                    remaining.opposite_list?.Remove(id);
                    remaining.opposite_traits?.Remove(trait);
                }
            }
            library._array = null;

            if (AssetManager.actor_library?.list != null)
            {
                foreach (var actorAsset in AssetManager.actor_library.list)
                    actorAsset?.default_culture_traits?.RemoveAll(IsRetired);
            }
            if (AssetManager.biome_library?.list != null)
            {
                foreach (var biome in AssetManager.biome_library.list)
                    biome?.spawn_trait_culture?.RemoveAll(IsRetired);
            }
            if (AssetManager.achievements?.list != null)
            {
                foreach (var achievement in AssetManager.achievements.list)
                {
                    if (achievement?.unlock_assets == null) continue;
                    achievement.unlock_assets.RemoveAll(asset => asset is CultureTrait trait && retiredAssets.Contains(trait));
                    if (achievement.unlock_assets.Count == 0)
                        achievement.unlocks_something = false;
                }
            }
        }
    }
}

namespace NewEra2.Patch
{
    [HarmonyPatch(typeof(Culture), nameof(Culture.loadData))]
    internal static class PatchCultureStripRetiredTraits
    {
        private static void Prefix(CultureData pData)
        {
            pData?.saved_traits?.RemoveAll(Gameplay.Ne2VanillaTraitRetirement.IsRetired);
        }
    }
}
