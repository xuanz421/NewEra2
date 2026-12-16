#if NE2_TESTS
using System;
using System.Collections.Generic;
using NewEra2.CityResearch;
using NewEra2.Civilization;
using NewEra2.Core;
using NewEra2.Gameplay;
using NewEra2.KingdomManagement;

namespace NewEra2.Tests
{
    /// <summary>
    /// Deterministic structural verification for Plan 2.4 sealed 339-node registries:
    /// - 109 Civilization nodes (1 root + 16 core + 83 ordinary + 9 specialization)
    /// - 109 Kingdom Development nodes (21 paths: 12 regular [79] + 9 mastery [30])
    /// - 32 Kingdom Management nodes (8 groups: 4 Civil Affairs + 4 Noble Politics)
    /// - 89 City Technology nodes (5 initial + 49 permits across 6 codices + 35 craft/numerical)
    /// - 19 acquired vanilla CultureTraits retired while keeping "roads" intact
    /// </summary>
    public static class Content24Validation
    {
        public static void RunAll(ModClass mod)
        {
            Assert(mod != null, "ModClass cannot be null.");
            Assert(mod.CivNodeLibrary.list.Count == 109, $"Expected 109 civ nodes, got {mod.CivNodeLibrary.list.Count}.");
            Assert(mod.KingdomDevLibrary.List.Count == 109, $"Expected 109 dev nodes, got {mod.KingdomDevLibrary.List.Count}.");
            Assert(mod.KingdomDevLibrary.Paths.List.Count == 21, $"Expected 21 dev paths, got {mod.KingdomDevLibrary.Paths.List.Count}.");
            Assert(mod.KingdomMgtLibrary.Groups.Count == 8, $"Expected 8 mgt groups, got {mod.KingdomMgtLibrary.Groups.Count}.");
            Assert(mod.KingdomMgtLibrary.Nodes.Count == 32, $"Expected 32 mgt nodes, got {mod.KingdomMgtLibrary.Nodes.Count}.");
            Assert(mod.CityTechnologies.Technologies.Count == 89, $"Expected 89 city techs, got {mod.CityTechnologies.Technologies.Count}.");
            Assert(mod.Nodes.Count == 339, $"Expected 339 total linked nodes, got {mod.Nodes.Count}.");

            int initialTechs = 0, permitTechs = 0, craftTechs = 0;
            var codexSet = new HashSet<string>(StringComparer.Ordinal);
            foreach (var t in mod.CityTechnologies.Technologies)
            {
                if (t.IsInitialGrant) initialTechs++;
                else if (t.IsPermit)
                {
                    permitTechs++;
                    if (!string.IsNullOrEmpty(t.CodexGroupId)) codexSet.Add(t.CodexGroupId);
                }
                else craftTechs++;
            }
            Assert(initialTechs == 5 && permitTechs == 49 && craftTechs == 35,
                $"Unexpected tech breakdown: initial={initialTechs}, permit={permitTechs}, craft={craftTechs}.");
            Assert(codexSet.Count == 6, $"Expected 6 codex groups, got {codexSet.Count}.");

            // Verify 19 acquired vanilla CultureTraits retired and "roads" preserved
            if (AssetManager.culture_traits != null)
            {
                foreach (string retired in Ne2VanillaTraitRetirement.RetiredTraitIds)
                    Assert(AssetManager.culture_traits.getSimple(retired) == null, $"Retired culture trait '{retired}' still present.");
                Assert(AssetManager.culture_traits.getSimple("roads") != null, "Innate culture trait 'roads' must remain present.");
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("NewEra2 Content24Validation failed: " + message);
        }
    }
}
#endif
