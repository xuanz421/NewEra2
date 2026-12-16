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
        internal static readonly string[] TimberHearthBranch =
        {
            "civ_shelter_weaving", "civ_hearth_ash_floor", "civ_timber_framing",
            "civ_campfire_lore", "civ_totem_taboo", "civ_kinship_council",
            "civ_palisade_ditch", CivNodeLibrary.CoreTimberHearthId
        };

        public static void RunAll(CivNodeLibrary library)
        {
            VerifyUniqueRootAndFogBoundaries(library.Graph);
            VerifyCoreMilestoneUnlockExpansion(library.Graph);
            VerifyStateSerializationRoundTrip();
            VerifyCorePopulationMonotonicity();
            VerifySpecializationCompletionOrder(library);
        }

        private static void VerifyUniqueRootAndFogBoundaries(CivTreeGraph graph)
        {
            Assert(graph.RootId == CivNodeLibrary.RootNodeId, "RootId mismatch.");
            // Bottom-up growth invariant: in top-left anchored coordinates (negative Y downward),
            // higher nodes have strictly larger (less negative) Y than lower nodes.
            float rootY = graph.Layouts[CivNodeLibrary.RootNodeId].Position.y;
            float timberY = graph.Layouts[CivNodeLibrary.CoreTimberHearthId].Position.y;
            float scriptY = graph.Layouts[CivNodeLibrary.CoreScriptRitesId].Position.y;
            float imperiumY = graph.Layouts[CivNodeLibrary.CoreImperiumId].Position.y;
            Assert(rootY < timberY && timberY < scriptY && scriptY < imperiumY,
                $"Bottom-up layout violated: rootY={rootY}, timberY={timberY}, scriptY={scriptY}, imperiumY={imperiumY}");

            var owned = new HashSet<string> { CivNodeLibrary.RootNodeId };
            var vis = graph.EvaluateVisibility(owned);

            Assert(vis[CivNodeLibrary.RootNodeId] == CivNodeVisibility.Completed, "Root must be Completed.");
            Assert(vis["civ_shelter_weaving"] == CivNodeVisibility.Unlockable, "Direct root child must be Unlockable.");
            Assert(vis["civ_flint_knapping"] == CivNodeVisibility.Unlockable, "Direct root child must be Unlockable.");
            Assert(vis["civ_kiln_pottery"] == CivNodeVisibility.Silhouette, "Downstream pioneer node must be Silhouette.");
            Assert(vis[CivNodeLibrary.CoreTimberHearthId] == CivNodeVisibility.Silhouette, "Next Core boundary must be Silhouette.");

            // Everything beyond uncompleted Timber Hearth Core must stay strictly Hidden.
            Assert(vis["civ_tally_knots"] == CivNodeVisibility.Hidden, "Node past uncompleted Core must be Hidden.");
            Assert(vis["civ_war_drums_banners"] == CivNodeVisibility.Hidden, "Node past uncompleted Core must be Hidden.");
            Assert(vis[CivNodeLibrary.CoreScriptRitesId] == CivNodeVisibility.Hidden, "Script Rites Core must stay Hidden before Timber Hearth Core completes.");
            Assert(vis[CivNodeLibrary.CoreImperiumId] == CivNodeVisibility.Hidden, "Imperium Core must stay Hidden before Script Rites Core completes.");
        }

        private static void VerifyCoreMilestoneUnlockExpansion(CivTreeGraph graph)
        {
            var owned = new HashSet<string>(TimberHearthBranch) { CivNodeLibrary.RootNodeId };
            var vis = graph.EvaluateVisibility(owned);

            Assert(vis[CivNodeLibrary.CoreTimberHearthId] == CivNodeVisibility.Completed, "Timber Hearth Core must be Completed.");
            Assert(vis["civ_tally_knots"] == CivNodeVisibility.Unlockable, "Timber Hearth child with all prereqs met must be Unlockable.");
            Assert(vis["civ_war_drums_banners"] == CivNodeVisibility.Unlockable, "Timber Hearth child must be Unlockable.");
            Assert(vis["civ_oracle_pictographs"] == CivNodeVisibility.Silhouette, "Mid-tier Script Rites-bound node must be Silhouette.");
            Assert(vis[CivNodeLibrary.CoreScriptRitesId] == CivNodeVisibility.Silhouette, "Script Rites Core boundary must now be Silhouette.");

            // Everything beyond uncompleted Script Rites Core must remain Hidden.
            Assert(vis["civ_crop_rotation"] == CivNodeVisibility.Hidden, "Imperium-bound node must stay Hidden before Script Rites Core completes.");
            Assert(vis[CivNodeLibrary.CoreImperiumId] == CivNodeVisibility.Hidden, "Imperium Core must stay Hidden before Script Rites Core completes.");
        }

        private static void VerifyStateSerializationRoundTrip()
        {
            var ownedIn = new HashSet<string> { "civ_root_spark", "civ_shelter_weaving", "civ_flint_knapping" };
            string ownedRaw = CivTreeState.SerializeOwned(ownedIn);
            var ownedOut = new HashSet<string>();
            CivTreeState.DeserializeOwned(ownedRaw, ownedOut);
            Assert(ownedOut.SetEquals(ownedIn), "Owned serialization round-trip failed.");

            var xpIn = new Dictionary<string, float>
            {
                ["civ_hearth_ash_floor"] = 12.5f,
                ["civ_kiln_pottery"] = 48.25f
            };
            string xpRaw = CivTreeState.SerializeXp(xpIn);
            var xpOut = new Dictionary<string, float>();
            CivTreeState.DeserializeXp(xpRaw, xpOut);
            Assert(xpOut.Count == 2 && Math.Abs(xpOut["civ_hearth_ash_floor"] - 12.5f) < 0.01f
                && Math.Abs(xpOut["civ_kiln_pottery"] - 48.25f) < 0.01f, "XP serialization round-trip failed.");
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

        private static void VerifySpecializationCompletionOrder(CivNodeLibrary library)
        {
            var lineage = library.Get(CivNodeLibrary.SpecLineageCanonId);
            var arcane = library.Get(CivNodeLibrary.SpecArcaneStavesId);
            var state = new CivTreeState { EraLevel = CivEraSystem.RequiredSpecEraLevel };
            state.TagAmplifiers[NodeTagLibrary.Knowledge] = 0.08f;
            state.TagAmplifiers[NodeTagLibrary.Inheritance] = 0.05f;
            state.TagAmplifiers[NodeTagLibrary.Hygiene] = 0.02f;
            state.NodeXp[lineage.id] = 1600f;
            state.NodeXp[arcane.id] = arcane.BaseCost;

            var candidates = new List<CivNodeAsset> { lineage, arcane };
            var completed = new List<CivNodeAsset>();
            Assert(CivEraSystem.EvaluateSpecializationGate(library, state, lineage).IsEligible,
                "Both specialization candidates should qualify before the first completion.");
            CivEraSystem.CommitSpecializations(library, state, candidates, completed);
            Assert(completed.Count == 1 && completed[0] == arcane && state.OwnedNodes.Contains(arcane.id),
                "The specialization with the greater total tag weight must complete first.");
            Assert(!state.OwnedNodes.Contains(lineage.id) && state.GetXp(lineage.id) == 1600f,
                "A specialization blocked by the stricter tag gate must retain its XP.");

            state.OwnedNodes.Clear();
            state.TagAmplifiers.Remove(NodeTagLibrary.Hygiene);
            state.TagAmplifiers[NodeTagLibrary.Knowledge] = 0.20f;
            state.NodeXp[arcane.id] = arcane.BaseCost;
            state.NodeXp[lineage.id] = lineage.BaseCost;
            candidates.Reverse();
            completed.Clear();
            CivEraSystem.CommitSpecializations(library, state, candidates, completed);
            Assert(completed.Count == 1 && completed[0] == arcane && state.GetXp(lineage.id) == lineage.BaseCost,
                "Ties must use node ID order and the runner-up must meet the new XP cost.");

            state.OwnedNodes.Clear();
            state.NodeXp[arcane.id] = arcane.BaseCost;
            state.NodeXp[lineage.id] = 1600f;
            completed.Clear();
            CivEraSystem.CommitSpecializations(library, state, candidates, completed);
            Assert(completed.Count == 2 && completed[0] == arcane && completed[1] == lineage
                && state.GetXp(arcane.id) == 0f && state.GetXp(lineage.id) == 0f,
                "Multiple specializations may complete in the same year if each meets its recalculated threshold and cost.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("NewEra2 CivTreeValidation failed: " + message);
        }
    }
}
#endif
