#if NE2_TESTS
using System;
using System.Collections.Generic;
using ai.behaviours;
using HarmonyLib;
using NewEra2.CityResearch;
using NewEra2.Civilization;
using NewEra2.Const;
using NewEra2.Core;
using NewEra2.Gameplay;
using NewEra2.KingdomManagement;

namespace NewEra2.Tests
{
    /// <summary>
    /// Deterministic structural verification for Plan 2.4 sealed 318-node registries:
    /// - 109 Civilization nodes (1 root + 16 core + 83 ordinary + 9 specialization)
    /// - 109 Kingdom Development nodes (21 paths: 12 regular [79] + 9 mastery [30])
    /// - 11 Kingdom Management nodes (3 groups: Direction Policy, Appointment Route, Ennoblement Rule)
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
            Assert(mod.KingdomMgtLibrary.Groups.Count == 3, $"Expected 3 mgt groups, got {mod.KingdomMgtLibrary.Groups.Count}.");
            Assert(mod.KingdomMgtLibrary.Nodes.Count == 11, $"Expected 11 mgt nodes, got {mod.KingdomMgtLibrary.Nodes.Count}.");
            Assert(mod.CityTechnologies.Technologies.Count == 89, $"Expected 89 city techs, got {mod.CityTechnologies.Technologies.Count}.");
            Assert(mod.CityTechnologies.RegularResearchCount == 56, "Unexpected regular research denominator.");
            foreach (var tech in mod.CityTechnologies.Technologies)
            {
                if (!tech.IsRegularResearch && !tech.IsInitialGrant) continue;
                foreach (var req in mod.Nodes.Get(tech.Id).Requirements)
                {
                    var upstream = mod.CityTechnologies.Get(req.Id);
                    bool available = req.System == NodeSystemKind.Civilization
                        ? mod.CivNodeLibrary.Get(req.Id).Kind != CivNodeKind.Specialization
                        : upstream != null && (upstream.IsRegularResearch || upstream.IsInitialGrant);
                    Assert(available && !tech.IsInitialGrant, $"Unexpected prerequisite {req.Id} for {tech.Id}.");
                }
            }
            Assert(mod.Nodes.Count == 318, $"Expected 318 total linked nodes, got {mod.Nodes.Count}.");

            AssertVanillaDecision(typeof(KingdomBehCheckKing), nameof(KingdomBehCheckKing.findKingFromRoyalClan));
            AssertVanillaDecision(typeof(SuccessionTool), nameof(SuccessionTool.getKingFromRoyalClan));
            AssertVanillaDecision(typeof(CityBehCheckLeader), nameof(CityBehCheckLeader.tryGetClanLeader));
            AssertVanillaDecision(typeof(BehActorGiveTax), nameof(BehActorGiveTax.payTributeToKing));
            AssertVanillaDecision(typeof(Kingdom), nameof(Kingdom.getTaxRateLocal));
            AssertVanillaDecision(typeof(Kingdom), nameof(Kingdom.getTaxRateTribute));
            AssertVanillaDecision(typeof(City), nameof(City.checkCanMakeWarrior));
            AssertVanillaDecision(typeof(CityBehCheckCitizenTasks), nameof(CityBehCheckCitizenTasks.getPossibleWarriors));

            foreach (string id in new[] { "tech_market_stalls", "tech_relay_service" })
            {
                var legacy = mod.CityTechnologies.Get(id);
                Assert(legacy != null && legacy.IsLegacyOnly && legacy.LocalEffect == 0f
                    && !mod.CityTechnologySystem.IsEligible(null, new CityResearchState(), legacy, 0),
                    $"Legacy technology {id} must remain readable but inactive.");
            }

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

        private static void AssertVanillaDecision(Type type, string name)
        {
            var method = AccessTools.Method(type, name);
            Assert(method != null && Harmony.GetPatchInfo(method)?.Owners.Contains(Ne2Const.HarmonyId) != true,
                $"Expected vanilla control of {type.Name}.{name}.");
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("NewEra2 Content24Validation failed: " + message);
        }
    }
}
#endif
