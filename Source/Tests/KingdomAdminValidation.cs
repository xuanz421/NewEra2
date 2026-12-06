#if NE2_TESTS
using System;
using System.Collections.Generic;
using NewEra2.Civilization;
using NewEra2.KingdomManagement;

namespace NewEra2.Tests
{
    /// <summary>
    /// Deterministic structural and rule self-tests for Plan 1.3
    /// (1.0-format Tag/Path/Node schema + single-slot two-round pool + Civil Affairs + Noble Politics).
    /// </summary>
    public static class KingdomAdminValidation
    {
        public static void RunAll(KingdomDevLibrary devLibrary)
        {
            VerifyTagPathNodeSchema(devLibrary);
            VerifySteppedPrerequisiteAndTwoRoundPool(devLibrary);
            VerifyCostAndIncomeFormulas(devLibrary);
            VerifyTagPolicyAndNobleModifiers(devLibrary);
            VerifyLongSetRoundTrip();
        }

        private static void VerifyTagPathNodeSchema(KingdomDevLibrary lib)
        {
            Assert(lib != null && lib.Tags.List.Count == 18, $"Expected 18 native-aligned tags, got {lib?.Tags.List.Count}.");
            Assert(lib.Paths.List.Count >= 12, $"Expected >= 12 paths, got {lib.Paths.List.Count}.");
            Assert(lib.List.Count >= 20, $"Expected >= 20 dev nodes, got {lib.List.Count}.");

            foreach (var node in lib.List)
            {
                Assert(node.tags != null && node.tags.Length > 0, $"Node {node.id} must link at least one tag.");
                Assert(node.path != null, $"Node {node.id} must link a valid path.");
                Assert(node.requirements != null && node.requirements.Length == node.requirement_ids.Count,
                    $"Node {node.id} requirement link mismatch.");
            }
        }

        private static void VerifySteppedPrerequisiteAndTwoRoundPool(KingdomDevLibrary lib)
        {
            var pool = new KingdomDevPool();
            var civOwned = new HashSet<string> { CivNodeLibrary.RootNodeId };
            var devOwned = new HashSet<string>();

            int count = pool.Build(null, lib, civOwned, devOwned, KingdomDirectionPolicy.Balanced, WartimeMobilizationMode.None);
            Assert(count == 5, $"Expected 5 Pioneer eligible nodes, got {count}.");
            var drawn = pool.Draw(new Random(42));
            Assert(drawn != null && drawn.tier == KingdomDevTier.Pioneer, "Drawn node must be a Pioneer node.");

            foreach (var n in lib.List)
            {
                if (n.tier == KingdomDevTier.Pioneer) devOwned.Add(n.id);
            }
            int gatedCount = pool.Build(null, lib, civOwned, devOwned, KingdomDirectionPolicy.Balanced, WartimeMobilizationMode.None);
            Assert(gatedCount == 0, $"Bronze dev nodes must stay gated before Bronze Civ Core, got {gatedCount}.");

            civOwned.Add(CivNodeLibrary.CoreBronzeId);
            int bronzeCount = pool.Build(null, lib, civOwned, devOwned, KingdomDirectionPolicy.Science, WartimeMobilizationMode.None);
            Assert(bronzeCount == 5, $"Expected 5 Bronze eligible nodes after Bronze Civ Core, got {bronzeCount}.");
            var drawnBronze = pool.Draw(new Random(7));
            Assert(drawnBronze != null && drawnBronze.tier == KingdomDevTier.Bronze, "Drawn node must be a Bronze node.");
        }

        private static void VerifyCostAndIncomeFormulas(KingdomDevLibrary lib)
        {
            var pioneer = lib.Get("kdev_res_pioneer");
            var bronze = lib.Get("kdev_res_bronze");
            float c0 = KingdomDevCost.Compute(pioneer, 0);
            float c10 = KingdomDevCost.Compute(pioneer, 10);
            float cb = KingdomDevCost.Compute(bronze, 5);
            // kdev_res_bronze has Knowledge (0.0) + Research (0.30) -> tag multiplier 1.30x on Bronze 300
            Assert(c0 == 100f && c10 > c0 && cb > 380f, $"Unexpected KingdomDevCost scaling: c0={c0}, c10={c10}, cb={cb}");

            float incSmall = KingdomAdminSystem.ComputeResearchIncome(10, 4f);
            float incLarge = KingdomAdminSystem.ComputeResearchIncome(80, 12f);
            Assert(incSmall > 0f && incLarge > incSmall, $"Research income monotonicity violated: {incSmall} vs {incLarge}");
        }

        private static void VerifyTagPolicyAndNobleModifiers(KingdomDevLibrary lib)
        {
            Assert(KingdomAdminSystem.GetAppointmentEfficiencyMultiplier(AppointmentRoute.MeritExam)
                > KingdomAdminSystem.GetAppointmentEfficiencyMultiplier(AppointmentRoute.ClanRecommendation),
                "MeritExam efficiency must exceed ClanRecommendation.");
            Assert(KingdomAdminSystem.GetAppointmentEfficiencyMultiplier(AppointmentRoute.ClanRecommendation)
                > KingdomAdminSystem.GetAppointmentEfficiencyMultiplier(AppointmentRoute.RoyalFirst),
                "ClanRecommendation efficiency must exceed RoyalFirst.");

            Assert(KingdomAdminSystem.GetAppointmentLoyaltyModifier(AppointmentRoute.RoyalFirst)
                > KingdomAdminSystem.GetAppointmentLoyaltyModifier(AppointmentRoute.ClanRecommendation),
                "RoyalFirst loyalty must exceed ClanRecommendation.");
            Assert(KingdomAdminSystem.GetAppointmentLoyaltyModifier(AppointmentRoute.ClanRecommendation)
                > KingdomAdminSystem.GetAppointmentLoyaltyModifier(AppointmentRoute.MeritExam),
                "ClanRecommendation loyalty must exceed MeritExam.");

            var researchNode = lib.Get("kdev_res_bronze");
            var livelihoodNode = lib.Get("kdev_liv_pioneer");
            Assert(KingdomAdminSystem.GetPolicyNodeWeightMultiplier(KingdomDirectionPolicy.Science, researchNode) > 1.2f,
                "Science policy must boost Research-tagged node.");
            Assert(KingdomAdminSystem.GetMobilizationNodeWeightMultiplier(WartimeMobilizationMode.TotalWar, livelihoodNode) < 0.85f,
                "TotalWar mobilization must penalize Lifestyle-tagged node.");
        }

        private static void VerifyLongSetRoundTrip()
        {
            var input = new HashSet<long> { 12L, 45L, 999L };
            string raw = KingdomAdminState.SerializeLongSet(input);
            var output = new HashSet<long>();
            KingdomAdminState.DeserializeLongSet(raw, output);
            Assert(output.SetEquals(input), "EnnobledChiefIds serialization round-trip failed.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("NewEra2 KingdomAdminValidation failed: " + message);
        }
    }
}
#endif
