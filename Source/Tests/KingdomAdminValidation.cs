#if NE2_TESTS
using System;
using System.Collections.Generic;
using NewEra2.Civilization;
using NewEra2.KingdomManagement;

namespace NewEra2.Tests
{
    /// <summary>
    /// Deterministic structural and rule self-tests for Kingdom Development (109 nodes, 21 paths)
    /// and Kingdom Management (3 groups, 11 nodes).
    /// </summary>
    public static class KingdomAdminValidation
    {
        public static void RunAll(KingdomDevLibrary devLibrary)
        {
            VerifyTagPathNodeSchema(devLibrary);
            VerifyResearchIncome();
            VerifyAppointmentModifiers();
            VerifyLongSetRoundTrip();
        }

        private static void VerifyTagPathNodeSchema(KingdomDevLibrary lib)
        {
            Assert(lib != null && lib.Tags.List.Count >= 18, $"Expected >= 18 tags, got {lib?.Tags.List.Count}.");
            Assert(lib.Paths.List.Count == 21, $"Expected 21 dev paths (12 regular + 9 mastery), got {lib.Paths.List.Count}.");
            Assert(lib.List.Count == 109, $"Expected 109 sealed dev nodes, got {lib.List.Count}.");
            Assert(lib.RegularResearchableCount == 71, $"Expected 71 regular researchable dev nodes, got {lib.RegularResearchableCount}.");
            var muster = lib.Get("dev_muster_roll");
            Assert(muster?.acquisition == KingdomDevAcquisition.LegacyOnly
                && !muster.IsUnlocked(null, new HashSet<string> { CivNodeLibrary.CoreBronzeArmsId }, new HashSet<string> { "dev_barracks_plan" }),
                "Legacy Muster Roll must not unlock.");
            Assert(lib.Get("dev_civil_office").requirement_ids.Contains("dev_tax_census"),
                "Tax Census must remain a prerequisite for Civil Office.");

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

        private static void VerifyResearchIncome()
        {
            float incSmall = KingdomAdminSystem.ComputeResearchIncome(10, 4f);
            float incLarge = KingdomAdminSystem.ComputeResearchIncome(80, 12f);
            Assert(incSmall > 0f && incLarge > incSmall, $"Research income monotonicity violated: {incSmall} vs {incLarge}");
        }

        private static void VerifyAppointmentModifiers()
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
