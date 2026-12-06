#if NE2_TESTS
using System;
using System.Collections.Generic;
using NewEra2.Civilization;
using NewEra2.Core;

namespace NewEra2.Tests
{
    /// <summary>
    /// Deterministic structural and state-machine self-test suite for Plan 1.1 Civilization Tree.
    /// Runs in Debug builds without requiring a live map scene.
    /// </summary>
    public static class CivTreeValidation
    {
        public static void RunAll(CivNodeLibrary library)
        {
            VerifyUniqueRootAndFogBoundaries(library.Graph);
            VerifyCoreMilestoneUnlockExpansion(library.Graph);
            VerifyStateSerializationRoundTrip();
            VerifyCorePopulationMonotonicity();
        }

        private static void VerifyUniqueRootAndFogBoundaries(CivTreeGraph graph)
        {
            Assert(graph.RootId == CivNodeLibrary.RootNodeId, "RootId mismatch.");
            // Bottom-up growth invariant: in top-left anchored coordinates (negative Y downward),
            // higher nodes have strictly larger (less negative) Y than lower nodes.
            float rootY = graph.Layouts[CivNodeLibrary.RootNodeId].Position.y;
            float bronzeY = graph.Layouts[CivNodeLibrary.CoreBronzeId].Position.y;
            float silverY = graph.Layouts[CivNodeLibrary.CoreSilverId].Position.y;
            float goldY = graph.Layouts[CivNodeLibrary.CoreGoldId].Position.y;
            Assert(rootY < bronzeY && bronzeY < silverY && silverY < goldY,
                $"Bottom-up layout violated: rootY={rootY}, bronzeY={bronzeY}, silverY={silverY}, goldY={goldY}");

            var owned = new HashSet<string> { CivNodeLibrary.RootNodeId };
            var vis = graph.EvaluateVisibility(owned);

            Assert(vis[CivNodeLibrary.RootNodeId] == CivNodeVisibility.Completed, "Root must be Completed.");
            Assert(vis["civ_foraging_camps"] == CivNodeVisibility.Unlockable, "Direct root child must be Unlockable.");
            Assert(vis["civ_stone_knapping"] == CivNodeVisibility.Unlockable, "Direct root child must be Unlockable.");
            Assert(vis["civ_kiln_firing"] == CivNodeVisibility.Silhouette, "Downstream pioneer node must be Silhouette.");
            Assert(vis[CivNodeLibrary.CoreBronzeId] == CivNodeVisibility.Silhouette, "Next Core boundary must be Silhouette.");

            // Everything beyond uncompleted Bronze Core must stay strictly Hidden.
            Assert(vis["civ_irrigation_works"] == CivNodeVisibility.Hidden, "Node past uncompleted Core must be Hidden.");
            Assert(vis["civ_iron_prospecting"] == CivNodeVisibility.Hidden, "Node past uncompleted Core must be Hidden.");
            Assert(vis[CivNodeLibrary.CoreSilverId] == CivNodeVisibility.Hidden, "Silver Core must stay Hidden before Bronze Core completes.");
            Assert(vis[CivNodeLibrary.CoreGoldId] == CivNodeVisibility.Hidden, "Gold Core must stay Hidden before Silver Core completes.");
        }

        private static void VerifyCoreMilestoneUnlockExpansion(CivTreeGraph graph)
        {
            var owned = new HashSet<string>
            {
                CivNodeLibrary.RootNodeId,
                "civ_foraging_camps", "civ_land_clearing", "civ_early_farming",
                "civ_stone_knapping", "civ_kiln_firing", "civ_ore_smelting", "civ_bronze_alloying",
                "civ_oral_tradition", "civ_proto_language",
                CivNodeLibrary.CoreBronzeId
            };

            var vis = graph.EvaluateVisibility(owned);

            Assert(vis[CivNodeLibrary.CoreBronzeId] == CivNodeVisibility.Completed, "Bronze Core must be Completed.");
            Assert(vis["civ_irrigation_works"] == CivNodeVisibility.Unlockable, "Bronze child with all prereqs met must be Unlockable.");
            Assert(vis["civ_iron_prospecting"] == CivNodeVisibility.Unlockable, "Bronze child must be Unlockable.");
            Assert(vis["civ_iron_forging"] == CivNodeVisibility.Silhouette, "Mid-tier Silver-bound node must be Silhouette.");
            Assert(vis[CivNodeLibrary.CoreSilverId] == CivNodeVisibility.Silhouette, "Silver Core boundary must now be Silhouette.");

            // Everything beyond uncompleted Silver Core must remain Hidden.
            Assert(vis["civ_crop_rotation"] == CivNodeVisibility.Hidden, "Gold-bound node must stay Hidden before Silver Core completes.");
            Assert(vis[CivNodeLibrary.CoreGoldId] == CivNodeVisibility.Hidden, "Gold Core must stay Hidden before Silver Core completes.");
        }

        private static void VerifyStateSerializationRoundTrip()
        {
            var ownedIn = new HashSet<string> { "civ_root_spark", "civ_foraging_camps", "civ_stone_knapping" };
            string ownedRaw = CivTreeState.SerializeOwned(ownedIn);
            var ownedOut = new HashSet<string>();
            CivTreeState.DeserializeOwned(ownedRaw, ownedOut);
            Assert(ownedOut.SetEquals(ownedIn), "Owned serialization round-trip failed.");

            var xpIn = new Dictionary<string, float>
            {
                ["civ_land_clearing"] = 12.5f,
                ["civ_kiln_firing"] = 48.25f
            };
            string xpRaw = CivTreeState.SerializeXp(xpIn);
            var xpOut = new Dictionary<string, float>();
            CivTreeState.DeserializeXp(xpRaw, xpOut);
            Assert(xpOut.Count == 2 && Math.Abs(xpOut["civ_land_clearing"] - 12.5f) < 0.01f
                && Math.Abs(xpOut["civ_kiln_firing"] - 48.25f) < 0.01f, "XP serialization round-trip failed.");
        }

        private static void VerifyCorePopulationMonotonicity()
        {
            int prev = 0;
            for (int pop = 1; pop <= 500; pop++)
            {
                int core = Ne2CorePopulation.GetCoreCount(pop);
                Assert(core >= prev && core <= pop, $"Core population monotonicity violated at pop={pop}: {core} < {prev}.");
                prev = core;
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("NewEra2 CivTreeValidation failed: " + message);
        }
    }
}
#endif
