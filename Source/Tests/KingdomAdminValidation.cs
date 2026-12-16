#if NE2_TESTS
using System;
using System.Collections.Generic;
using NewEra2.Civilization;
using NewEra2.KingdomManagement;

namespace NewEra2.Tests
{
    /// <summary>
    /// Deterministic structural and rule self-tests for Kingdom Development (109 nodes, 21 paths)
    /// and Kingdom Management (8 groups, 32 nodes).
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
            Assert(lib != null && lib.Tags.List.Count >= 18, $"Expected >= 18 tags, got {lib?.Tags.List.Count}.");
            Assert(lib.Paths.List.Count == 21, $"Expected 21 dev paths (12 regular + 9 mastery), got {lib.Paths.List.Count}.");
            Assert(lib.List.Count == 109, $"Expected 109 sealed dev nodes, got {lib.List.Count}.");
            Assert(lib.RegularResearchableCount == 72, $"Expected 72 regular researchable dev nodes, got {lib.RegularResearchableCount}.");

            var house6 = lib.Get("dev_house_6_plan");
            Assert(house6 != null && house6.required_civ_node_ids.Count == 2
                && house6.required_civ_node_ids.Contains(CivNodeLibrary.CoreImperiumId)
                && house6.required_civ_node_ids.Contains(CivNodeLibrary.CoreSteelCraftId),
                "dev_house_6_plan must require both civ_core_imperium and civ_core_steel_craft.");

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
            var devOwned = new HashSet<string>
            {
                "dev_tent_plan", "dev_camp_well_plan", "dev_farmland_plan",
                "dev_fishing_craft", "dev_wood_wpn_plan", "dev_hide_bone_plan"
            };

            int beforeCore = pool.Build(null, lib, civOwned, devOwned, KingdomDirectionPolicy.Balanced, WartimeMobilizationMode.None);
            Assert(beforeCore == 0, $"Researchable dev nodes must stay gated before first civ_core_*, got {beforeCore}.");

            civOwned.Add(CivNodeLibrary.CoreTimberHearthId);
            int afterTimber = pool.Build(null, lib, civOwned, devOwned, KingdomDirectionPolicy.Balanced, WartimeMobilizationMode.None);
            Assert(afterTimber == 3, $"Expected 3 eligible dev nodes after civ_core_timber_hearth (house_1, chieftain_rule, clan_totem), got {afterTimber}.");
            var drawn = pool.Draw(new Random(42));
            Assert(drawn != null && drawn.acquisition == KingdomDevAcquisition.Research, "Drawn node must be a researchable dev node.");
        }

        private static void VerifyCostAndIncomeFormulas(KingdomDevLibrary lib)
        {
            var early = lib.Get("dev_house_1_plan");
            var mid = lib.Get("dev_civil_office");
            var mastery = lib.Get("dev_spec_weaponsmith");
            float c0 = KingdomDevCost.Compute(early, 0);
            float c10 = KingdomDevCost.Compute(early, 10);
            float cm = KingdomDevCost.Compute(mid, 5);
            float cDisc = KingdomDevCost.Compute(mid, 5, 0.95f);
            float cSpec = KingdomDevCost.Compute(mastery, 10);
            Assert(c0 > 0f && c10 > c0 && cm > c0 && cDisc < cm && cSpec > cm,
                $"Unexpected KingdomDevCost scaling: c0={c0}, c10={c10}, cm={cm}, cDisc={cDisc}, cSpec={cSpec}");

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

            var researchNode = lib.Get("dev_scholarship");
            var livelihoodNode = lib.Get("dev_seed_selection");
            Assert(KingdomAdminSystem.GetPolicyNodeWeightMultiplier(KingdomDirectionPolicy.Science, researchNode) > 1.2f,
                "Science policy must boost Knowledge-tagged node.");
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
