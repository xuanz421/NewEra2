#if NE2_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using NewEra2.Books;
using NewEra2.CityResearch;
using NewEra2.Civilization;
using NewEra2.Const;
using NewEra2.Core;
using NewEra2.Gameplay;
using NewEra2.KingdomManagement;
using NewEra2.UI;
using UnityEngine;

namespace NewEra2.Tests
{
    internal static partial class Ne2AcceptanceProbe
    {
        private const string LocalCrafts = "tech_mine_timbering";
        private const string FieldTools = "tech_house_2";
        private const string OreProcessing = "tech_ore_yard";
        private static string _cityTechnologyCzPath;
        private static string _cityTopicsCzPath;
        private static string _cityFoundationCzPath;
        private static string _citySmallTopicsPath;
        private static bool _checkCitySmallWindow;
        private static bool _cityScreenChanged;
        private static int _cityOriginalWidth;
        private static int _cityOriginalHeight;
        private static FullScreenMode _cityOriginalMode;
        private static string[] _cityOriginalNodes;
        private static long _technologyCityId = -1;
        private static long _secondaryCityId = -1;
        private static long _technologyCityOwnerId;
        private static CityResearchOverview _savedCityResearch;
        private static CityBookSnapshot _savedLocalBook;
        private static CityBookSnapshot _savedScatteredBook;

        private static void StepCheckCityResearch()
        {
            City city = ResolveTargetKingdom()?.capital;
            if (city == null || city.isRekt())
            {
                Add("FAIL", "city/fixture", "Established kingdom has no living capital.");
                Next(Stage.SaveWorld);
                return;
            }

            _technologyCityId = city.getID();
            _secondaryCityId = -1;
            _technologyCityOwnerId = city.kingdom.getID();
            Add("INFO", "city/fixture", $"City={_technologyCityId}, kingdom={_technologyCityOwnerId}; controlled prerequisites, project XP, timestamps and annual calls on a live paused world.");
            CheckCitySlots(city);
            CheckFoundations(city);
            CheckLocalBootstrap(city);
            CheckCultureResearchCoverage(city);
            CheckResearchAndDecay(city);
            CheckCityBooks(city);
            CheckImprovements(city);
            AddCivWithAncestors(ModClass.I.Nodes, ModClass.I.CivTreeManager.Get(city.culture).OwnedNodes, CivNodeLibrary.CoreStoneCopperId);
            Next(Stage.OpenCityTechnologyCz);
        }

        private static void CheckLegacyHousing(Kingdom kingdom, KingdomAdminState admin)
        {
            var city = kingdom.capital;
            var state = ModClass.I.CityTechnologySystem.GetState(city);
            var learned = new Dictionary<string, int>(state.Learned);
            const string masonry = "tech_stone_masonry";
            const string blueprint = "dev_house_6_plan";
            const string target = "tech_house_6";
            try
            {
                state.Learned.Remove(masonry);
                admin.LegacyPermissions.Remove("dev_dense_quarters");
                city.recalculateMaxHouses();
                int baseline = city.status.houses_max;
                admin.LegacyPermissions.Add("dev_dense_quarters");
                city.recalculateMaxHouses();
                int legacy = city.status.houses_max;
                bool retained = !state.Learned.ContainsKey(masonry) && legacy == baseline + city.zones.Count;
                state.Learned[masonry] = Date.getCurrentYear();
                city.recalculateMaxHouses();
                bool once = city.status.houses_max == legacy;
                admin.LegacyPermissions.Remove("dev_dense_quarters");
                city.recalculateMaxHouses();
                bool local = city.status.houses_max == legacy;
                Add(retained && once && local ? "PASS" : "FAIL", "city/housing-limit",
                    $"Base={baseline}, zones={city.zones.Count}, legacy={legacy}, local={local}, once={once}");

                kingdom.data.set(Ne2Const.DataKingdomDevSlotNode, blueprint);
                kingdom.data.set(Ne2Const.DataKingdomDevSlotReq, 680f);
                kingdom.data.set(Ne2Const.DataKingdomDevXp, 170f);
                var imported = new KingdomAdminState();
                imported.LoadFrom(kingdom);
                KingdomAdminSystem.MigrateLegacyProject(kingdom, imported);
                imported.LoadFrom(kingdom);
                KingdomAdminSystem.MigrateLegacyProject(kingdom, imported);
                var reloaded = CityResearchState.Load(city);
                reloaded.Accumulation.TryGetValue(target, out float credit);
                kingdom.data.get(Ne2Const.DataKingdomLegacySlotCity, out long recipient, -1L);
                bool valid = HasNoDevelopmentSlot(kingdom) && recipient == city.getID() && !reloaded.Learned.ContainsKey(target)
                    && Approximately(credit, ModClass.I.CityTechnologies.Get(target).BaseCost * 0.25f);
                Add(valid ? "PASS" : "FAIL", "persistence/blueprint-credit", $"Capital={city.getID()}, credit after two loads={credit:0.##}");
            }
            finally
            {
                admin.LegacyPermissions.Add("dev_dense_quarters");
                state.Learned = learned;
                state.Accumulation.Remove(target);
                state.Save(city);
                city.recalculateMaxHouses();
                admin.SaveTo(kingdom);
            }
        }

        private static void CheckCitySlots(City city)
        {
            _secondaryCityId = city.getID();
            var mod = ModClass.I;
            var research = mod.CityTechnologySystem;
            var kingdom = city.kingdom;
            var dev = mod.KingdomAdminManager.Get(kingdom).OwnedDevNodes;
            var civ = mod.CivTreeManager.Get(city.culture).OwnedNodes;
            var originalDev = dev.ToArray();
            var originalCiv = civ.ToArray();
            int population = city.units.Count(actor => actor != null && !actor.isRekt());
            try
            {
                dev.Clear();
                civ.Remove(CivNodeLibrary.CoreScholarshipId);
                int withoutDev = research.GetOverview(city).Projects.Count;
                dev.Add("dev_academy_system");
                int withoutCulture = research.GetOverview(city).Projects.Count;
                dev.Clear();
                civ.Add(CivNodeLibrary.CoreScholarshipId);
                int threshold = CityTechnologySystem.DefaultSecondSlotPopulation;
                int belowThreshold = research.SlotCount(city, threshold - 1);
                int atThreshold = research.SlotCount(city, threshold);
                int observed = research.GetOverview(city, out int overviewPopulation).Projects.Count;
                bool ok = overviewPopulation == population && withoutDev == 1 && withoutCulture == 1 && belowThreshold == 1 && atThreshold == 2
                    && observed == (population >= threshold ? 2 : 1);
                Add(ok ? "PASS" : "FAIL", "city/slot-gates",
                    $"No scholarship={withoutDev}, new kingdom development alone={withoutCulture}, below population threshold={belowThreshold}, at threshold={atThreshold}, live population={population}, overview population={overviewPopulation}, overview slots={observed}");
            }
            finally
            {
                dev.Clear();
                dev.UnionWith(originalDev);
                civ.Clear();
                civ.UnionWith(originalCiv);
            }
        }

        private static void CheckFoundations(City city)
        {
            var system = ModClass.I.CityTechnologySystem;
            var state = system.GetState(city);
            int year = Date.getCurrentYear();
            float originalFactor = system.FoundationDecayFactor;
            state.Save(city);
            city.data.get(CityResearchState.DataKey, out string original, string.Empty);
            try
            {
                system.FoundationDecayFactor = 1f;
                state.Foundations.Clear();
                state.Learned[LocalCrafts] = year - 100;
                state.Learned[OreProcessing] = year - 100;
                state.Foundations[LocalCrafts] = new TechnologyFoundation { Strength = 25f, LastPractice = year - 100 };
                state.Foundations[OreProcessing] = new TechnologyFoundation { Strength = 25f, LastPractice = year - 100 };
                system.RecordActivity(city, LocalCrafts);
                system.RecordActivity(city, LocalCrafts);
                system.RecordActivity(city, OreProcessing);
                system.RecordPractice(city, OreProcessing, PracticeSource.Mining);
                system.RecordPractice(city, OreProcessing, PracticeSource.Mining);
                var saved = CityResearchState.Load(city);
                system.UpdateFoundations(saved, year);
                bool direct = saved.Foundations[OreProcessing].Strength == 60f && saved.Foundations[OreProcessing].LastSource == PracticeSource.Mining;
                bool related = saved.Foundations[LocalCrafts].Strength == 22.5f && saved.Foundations[LocalCrafts].LastPractice == year - 100;
                saved.Foundations[LocalCrafts].RelatedActivity = true;
                system.UpdateFoundations(saved, year + 1);
                saved.Foundations[LocalCrafts].RelatedActivity = true;
                system.UpdateFoundations(saved, year + 2);
                bool forgotten = !saved.Learned.ContainsKey(LocalCrafts);
                system.FoundationDecayFactor = 0f;
                float previous = saved.Foundations[LocalCrafts].Strength;
                system.UpdateFoundations(saved, year + 3);
                bool disabled = saved.Foundations[LocalCrafts].Strength == previous;
                saved.Foundations[LocalCrafts].Strength = 0f;
                system.FoundationDecayFactor = 1f;
                system.UpdateFoundations(saved, year + 4);
                bool retainedZero = saved.Foundations.TryGetValue(LocalCrafts, out var empty) && empty.Strength == 0f;
                bool changed = system.SetFoundation(city, LocalCrafts, -10f) && CityResearchState.Load(city).Foundations[LocalCrafts].Strength == 0f
                    && system.SetFoundation(city, LocalCrafts, 110f) && CityResearchState.Load(city).Foundations[LocalCrafts].Strength == 100f
                    && !system.SetFoundation(city, "tech_shelter", 30f) && !system.SetFoundation(city, LocalCrafts, float.NaN);
                Add(direct && related && forgotten && disabled && retainedZero && changed ? "PASS" : "FAIL", "city/foundations",
                    $"Direct={direct}, related={related}, forgotten={forgotten}, zero decay={disabled}, zero retained={retainedZero}, bounds={changed}");
            }
            finally
            {
                system.FoundationDecayFactor = originalFactor;
                city.data.set(CityResearchState.DataKey, original);
                system.Remove(city);
            }
        }

        private static void CheckLocalBootstrap(City city)
        {
            var mod = ModClass.I;
            var research = mod.CityTechnologySystem;
            var state = research.GetState(city);
            var civ = mod.CivTreeManager.Get(city.culture).OwnedNodes;
            var dev = mod.KingdomAdminManager.Get(city.kingdom).OwnedDevNodes;
            var originalCiv = civ.ToArray();
            var originalDev = dev.ToArray();
            int year = Date.getCurrentYear() - 5;
            try
            {
                civ.Clear();
                dev.Clear();
                state.Learned.Clear();
                state.Slots.Clear();
                state.LastYear = year - 1;
                research.EnsureInitialGrants(city, state, year);
                bool initial = state.Learned.Count == 5 && research.HasPermit(city, "tech_shelter");
                bool blocked = !research.IsEligible(city, state, mod.CityTechnologies.Get("tech_house_1"), year);
                AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreTimberHearthId);
                state.Accumulation.Clear();
                state.Breakthrough.Clear();
                state.Foundations.Clear();
                bool early = research.SetTopic(city, 0, "tech_house_1");
                state.Foundations["tech_house_1"] = new TechnologyFoundation { Strength = 35f, LastPractice = year };
                var candidates = mod.CityTechnologies.Technologies.Where(tech => research.IsEligible(city, state, tech, year)).ToList();
                research.ProcessCityYear(city, year++, () => 1d);
                float share = state.AnnualExperience / candidates.Count;
                var house = mod.CityTechnologies.Get("tech_house_1");
                float expected = Math.Max(0f, Math.Min(house.BaseCost, share * CityTechnologySystem.FocusMultiplier
                    * mod.KingdomInstitutions.GetCityResearchDirectionMultiplier(city, house) - 4f));
                bool parallel = early && candidates.Count > 1 && candidates.All(tech => state.ExperienceFor(tech.Id) > 0f)
                    && state.ExperienceFor("tech_hall_1") == 0f && Approximately(state.ExperienceFor(house.Id), expected)
                    && (state.ProgressFor(house.Id) > 0f) == (expected >= house.BaseCost) && !state.Learned.ContainsKey(house.Id);
                Add(parallel ? "PASS" : "FAIL", "city/parallel-accumulation",
                    $"Eligible={candidates.Count}, accumulating={candidates.Count(tech => state.ExperienceFor(tech.Id) > 0f)}, house={state.ExperienceFor(house.Id):0.##}/{expected:0.##}, gated hall={state.ExperienceFor("tech_hall_1"):0.##}");
                state.Foundations.Clear();
                bool completed = true;
                foreach (string id in new[] { "tech_house_1", "tech_hall_1", "tech_library" })
                {
                    var tech = mod.CityTechnologies.Get(id);
                    if (id == "tech_library")
                    {
                        blocked &= !research.IsEligible(city, state, tech, year);
                        AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreScriptRitesId);
                    }
                    completed &= research.IsEligible(city, state, tech, year);
                    state.Slots.Clear();
                    state.Slots.Add(new CityResearchSlot { TechnologyId = id });
                    state.Accumulation[id] = tech.BaseCost;
                    state.Breakthrough[id] = 0.95f;
                    research.ProcessCityYear(city, year++, () => throw new InvalidOperationException("Completed research must not roll Eureka."));
                    completed &= state.Learned.ContainsKey(id);
                }
                bool orders = Ne2BuildingRules.CanUseOrder(new BuildOrder { id = "order_house_0" }, city)
                    && Ne2BuildingRules.CanUseOrder(new BuildOrder { id = "order_library" }, city);
                bool noLibrary = KingdomAdminSystem.CountLibraries(city) == 0;
                Add(initial && blocked && completed && orders && noLibrary && dev.Count == 0 ? "PASS" : "FAIL", "city/local-bootstrap",
                    $"Initial={initial}, missing cognition blocked={blocked}, completed={completed}, orders={orders}, no library={noLibrary}, dev={dev.Count}");
            }
            finally
            {
                civ.Clear();
                civ.UnionWith(originalCiv);
                dev.Clear();
                dev.UnionWith(originalDev);
            }
        }

        private static void CheckCultureResearchCoverage(City city)
        {
            var mod = ModClass.I;
            var research = mod.CityTechnologySystem;
            var culture = city.culture;
            var other = World.world.cities.list.FirstOrDefault(candidate => candidate != null && !candidate.isRekt()
                && candidate.culture != null && candidate.culture != culture && candidate.kingdom?.culture == candidate.culture);
            if (other == null)
            {
                Add("FAIL", "city/culture-coverage", "Missing second culture fixture.");
                return;
            }
            var originalCulture = other.culture;
            var state = mod.CivTreeManager.Get(culture);
            var originalNodes = state.OwnedNodes.ToArray();
            var local = research.GetState(city);
            var foreign = research.GetState(other);
            var originalLearned = foreign.Learned;
            int year = Date.getCurrentYear();
            try
            {
                local.Learned.Clear();
                foreign.Learned = new Dictionary<string, int>();
                other.setCulture(culture);
                research.EnsureInitialGrants(other, foreign, year);
                var house = mod.CityTechnologies.Get("tech_house_1");
                state.OwnedNodes.Remove(CivNodeLibrary.CoreTimberHearthId);
                bool blocked = !research.IsEligible(other, foreign, house, year);
                state.OwnedNodes.Add(CivNodeLibrary.CoreTimberHearthId);
                bool available = research.IsEligible(other, foreign, house, year);
                float before = CivEraSystem.ComputeCivScore(culture, mod.CivNodeLibrary, state, 0, 0f);
                local.Learned[house.Id] = year;
                foreign.Learned[house.Id] = year;
                foreign.Learned.Remove(LocalCrafts);
                foreign.Learned["tech_spec_stone_vault"] = year;
                foreign.Learned["tech_relay_service"] = year;
                state.OwnedNodes.Add(CivNodeLibrary.SpecDivineForgeId);
                float after = CivEraSystem.ComputeCivScore(culture, mod.CivNodeLibrary, state, 0, 0f);
                Ne2AnnualWorldCache.BeginAnnualBatch();
                float batched = CivEraSystem.ComputeCivScore(culture, mod.CivNodeLibrary, state, 0, 0f);
                bool counted = Approximately(after - before, 220f / mod.CityTechnologies.RegularResearchCount)
                    && Approximately(batched, after);
                Add(blocked && available && counted ? "PASS" : "FAIL", "city/culture-coverage",
                    $"Foreign city blocked/unlocked={blocked}/{available}, single result delta={after - before:0.###}, standalone/batch={after:0.###}/{batched:0.###}");
            }
            finally
            {
                Ne2AnnualWorldCache.EndAnnualBatch();
                other.setCulture(originalCulture);
                foreign.Learned = originalLearned;
                state.OwnedNodes.Clear();
                state.OwnedNodes.UnionWith(originalNodes);
            }
        }

        private static void CheckResearchAndDecay(City city)
        {
            var mod = ModClass.I;
            var research = mod.CityTechnologySystem;
            var state = research.GetState(city);
            var crafts = mod.CityTechnologies.Get(LocalCrafts);
            var field = mod.CityTechnologies.Get(FieldTools);
            var ore = mod.CityTechnologies.Get(OreProcessing);
            var kingdom = city.kingdom;
            var dev = mod.KingdomAdminManager.Get(kingdom).OwnedDevNodes;
            var civ = mod.CivTreeManager.Get(city.culture).OwnedNodes;
            int year = Date.getCurrentYear();
            var originalDev = dev.ToArray();
            var originalCiv = civ.ToArray();
            try
            {
                dev.Clear();
                civ.Clear();
                state.Learned.Clear();
                state.Slots.Clear();
                foreach (string id in new[] { "tech_carpentry_joinery", "tech_stone_weapons", "tech_copper_casting", "tech_copper_weapons", "tech_copper_armor" })
                    state.Learned[id] = year;
                state.Learned["tech_field_ditches"] = year;
                state.Learned["tech_crop_schedule"] = year;
                state.Learned["tech_farm_management"] = year;
                state.Learned["tech_sanitation"] = year;
                state.Learned["tech_mine"] = year;
                state.Learned["tech_house_1"] = year;
                state.Learned["tech_hall_1"] = year;
                state.LastYear = year - 6;
                state.Accumulation.Clear();
                state.Breakthrough.Clear();
                state.Foundations.Clear();
                bool blockedBeforeCulture = !research.IsEligible(city, state, crafts, year);
                const float pausedXp = 3f;
                state.Slots.Add(new CityResearchSlot { TechnologyId = LocalCrafts, Experience = pausedXp });
                state.Save(city);
                research.Remove(city);
                state = research.GetState(city);
                research.ProcessCityYear(city, year - 5);
                var paused = CityResearchState.Load(city);
                bool stored = paused.Accumulation.TryGetValue(LocalCrafts, out float savedXp) && Approximately(savedXp, pausedXp);
                AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreTimberHearthId);
                AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreStoneCopperId);
                state.Learned.Remove("tech_mine");
                bool blockedBeforeLocal = !research.IsEligible(city, state, crafts, year);
                state.Learned["tech_mine"] = year;
                bool focused = research.SetTopic(city, 0, LocalCrafts);
                state.Accumulation[LocalCrafts] = crafts.BaseCost - 0.01f;
                state.Foundations[LocalCrafts] = new TechnologyFoundation { LastPractice = year - 4, Strength = 35f };
                int rolls = 0;
                research.ProcessCityYear(city, year - 4, () => { rolls++; return 1d; });
                var first = research.GetOverview(city).Projects[0];
                Add(stored && focused && first.Locked ? "PASS" : "FAIL", "city/legacy-slot-transfer",
                    $"Legacy XP={savedXp}, focused={first.Locked}");
                bool advanced = first.Experience >= first.RequiredExperience && first.Breakthrough > 0f && !state.Learned.ContainsKey(LocalCrafts);
                research.Remove(city);
                state = research.GetState(city);
                research.ProcessCityYear(city, year - 4, () => { rolls++; return 0d; });
                bool once = rolls == 1 && Approximately(state.ProgressFor(LocalCrafts), first.Breakthrough);
                civ.Remove(CivNodeLibrary.CoreStoneCopperId);
                research.ProcessCityYear(city, year - 3);
                var suspended = research.GetOverview(city).Projects[0];
                bool retained = suspended.Paused && suspended.Locked && Approximately(suspended.Breakthrough, first.Breakthrough);
                civ.Add(CivNodeLibrary.CoreStoneCopperId);
                bool automatic = research.SetTopic(city, 0, null);
                var replacement = city.units.First(actor => actor != null && actor.isAlive() && actor.isAdult() && actor.getName() != first.Researcher);
                float originalIntelligence = replacement.stats["intelligence"];
                bool resumed;
                try
                {
                    replacement.stats["intelligence"] = 100f;
                    research.ProcessCityYear(city, year - 2, () => 1d);
                    var resumedProject = research.GetOverview(city).Projects[0];
                    resumed = resumedProject.TechnologyId == LocalCrafts && resumedProject.Researcher == replacement.getName()
                        && Approximately(resumedProject.Breakthrough, first.Breakthrough + CityTechnologySystem.BreakthroughRate(replacement));
                }
                finally
                {
                    replacement.stats["intelligence"] = originalIntelligence;
                }
                Add(advanced && once && retained && automatic && resumed ? "PASS" : "FAIL", "city/yearly-research",
                    $"Full without mastery={advanced}, rolls={rolls}, progress={first.Breakthrough:0.###}, suspended={retained}, resumed={resumed}");
                research.ProcessCityYear(city, year - 1, () => 0d);
                bool inspired = mod.HistorySystem.Entries.Any(entry => entry.NodeId == LocalCrafts && entry.EntityId == city.getID()
                    && entry.Year == year - 1 && entry.Eureka && entry.ResearcherId > 0L);
                Add(inspired ? "PASS" : "FAIL", "city/eureka", $"Recorded researcher and Eureka={inspired}");
                float gainMult = mod.KingdomInstitutions.GetTechGainMultiplier(kingdom);
                float tagMult = mod.CivTreeSystem.GetTagMultiplier(city.culture, crafts.Tags);
                bool completed = state.Learned.TryGetValue(LocalCrafts, out int learnedYear) && learnedYear == year - 1
                    && Approximately(research.GetNumericalEffect(city, LocalCrafts), crafts.LocalEffect * gainMult * tagMult);
                AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreFarmingWaterId);
                AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreBronzeArmsId);
                bool fieldUnlocked = research.IsEligible(city, state, field, year);
                civ.Remove(CivNodeLibrary.CoreIronForgingId);
                bool ironGate = !research.IsEligible(city, state, ore, year);
                AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreIronForgingId);
                bool oreUnlocked = research.IsEligible(city, state, ore, year);
                Add(blockedBeforeCulture && blockedBeforeLocal && completed && fieldUnlocked && ironGate && oreUnlocked ? "PASS" : "FAIL",
                    "city/layered-research", $"Missing cognition blocks={blockedBeforeCulture}; missing city knowledge blocks={blockedBeforeLocal}; completion={completed}; housing unlocked={fieldUnlocked}; IronForging blocks/unlocks={ironGate}/{oreUnlocked}");

                state.Learned[OreProcessing] = year;
                civ.Remove(CivNodeLibrary.CoreIronForgingId);
                research.PrepareCultureFeedback(year);
                float feedback = research.GetCultureFeedback(kingdom.culture, CivNodeLibrary.CoreIronForgingId);
                float unrelated = research.GetCultureFeedback(kingdom.culture, CivNodeLibrary.CoreImperiumId);
                state.Learned.Remove(OreProcessing);
                research.PrepareCultureFeedback(year);
                float expiredFeedback = research.GetCultureFeedback(kingdom.culture, CivNodeLibrary.CoreIronForgingId);
                Add(Approximately(feedback, 2f) && Approximately(unrelated, 1f) && Approximately(expiredFeedback, 1f) ? "PASS" : "FAIL",
                    "city/culture-feedback", $"Unowned prerequisite={feedback:0.##}x, unrelated node={unrelated:0.##}x, expired research={expiredFeedback:0.##}x");
                state.Learned.Remove(OreProcessing);
                AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreIronForgingId);
                state.Foundations[LocalCrafts] = new TechnologyFoundation { LastPractice = year - crafts.DecayYears, Strength = 20f };
                state.Learned[OreProcessing] = year - ore.DecayYears;
                state.Foundations[OreProcessing] = new TechnologyFoundation { LastPractice = year - ore.DecayYears, Strength = 20f };
                research.RecordPractice(city, OreProcessing, PracticeSource.Mining);
                research.RecordPractice(city, OreProcessing, PracticeSource.Mining);
                civ.Remove(CivNodeLibrary.CoreStoneCopperId);
                state.LastYear = year - 1;
                research.ProcessCityYear(city, year);
                bool removed = !state.Learned.ContainsKey(LocalCrafts) && Approximately(research.GetNumericalEffect(city, LocalCrafts), 0f);
                bool practiced = state.Learned.ContainsKey(OreProcessing) && state.Foundations[OreProcessing].Strength == 60f;
                civ.Add(CivNodeLibrary.CoreStoneCopperId);
                state.Slots[0] = new CityResearchSlot { TechnologyId = LocalCrafts, Locked = true };
                state.Accumulation[LocalCrafts] = crafts.BaseCost;
                state.Breakthrough[LocalCrafts] = 0.3f;
                Add(practiced && removed ? "PASS" : "FAIL", "city/decay",
                    $"Practice preserved mastery={practiced}, unused mastery removed={removed}");
                state.Learned[OreProcessing] = year;
                state.Save(city);
            }
            finally
            {
                dev.Clear();
                dev.UnionWith(originalDev);
                civ.Clear();
                civ.UnionWith(originalCiv);
                research.PrepareCultureFeedback(year);
            }
        }

        internal static void AddCivWithAncestors(NodeLibrary nodes, HashSet<string> civ, string civNodeId)
        {
            var root = nodes?.Get(civNodeId);
            if (root == null) return;
            var stack = new Stack<NodeDefinition>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                if (cur.System == NodeSystemKind.Civilization && civ.Add(cur.Id))
                {
                    foreach (var req in cur.Requirements) stack.Push(req);
                }
                else
                {
                    foreach (var req in cur.Requirements)
                        if (req.System == NodeSystemKind.Civilization && !civ.Contains(req.Id)) stack.Push(req);
                }
            }
        }

        private static void CheckCityBooks(City capital)
        {
            var record = new CityBookRecord();
            for (int i = 0; i < 6; i++) record.Volumes.Add(new BookVolumeSnapshot("volume" + i, i, 1));
            int rolls = 0;
            var lost = record.RemoveVolumes(volume => rolls++ % 2 == 0);
            bool ordered = rolls == 6 && lost.Select(volume => volume.OriginCityId).SequenceEqual(new long[] { 0, 2, 4 })
                && record.Volumes.Select(volume => volume.OriginCityId).SequenceEqual(new long[] { 1, 3, 5 });
            Add(ordered ? "PASS" : "FAIL", "city/book-partial-loss", $"Rolls={rolls}, lost and surviving volumes retain source order={ordered}");

            var mod = ModClass.I;
            var books = mod.CityBooks;
            var technology = mod.CityTechnologies.Get(LocalCrafts);
            int year = Date.getCurrentYear();
            if (!EnsureFixtureLibrary(capital))
            {
                Add("INFO", "city/book-fixture", "No legal capital library placement on this map. Writing, book transfer and scattering were not exercised.");
                return;
            }

            for (int elapsed = 1; elapsed < technology.WriteBookYears; elapsed++) books.ProcessYear(capital, year + elapsed);
            bool writingDelayed = !books.HasVolume(capital, BookSection.Local, LocalCrafts);
            books.ProcessYear(capital, year + technology.WriteBookYears);
            bool bootstrapBook = books.HasVolume(capital, BookSection.Local, "tech_library");
            Add(bootstrapBook ? "PASS" : "FAIL", "city/bootstrap-book", $"Local library technology volume={bootstrapBook}");
            var local = FindBook(capital, BookSection.Local, LocalCrafts);
            bool completed = local != null && local.Kind == BookKind.Technology && local.Source == BookSource.LocalWriting
                && local.Volumes.Count == 1 && local.Volumes[0].OriginCityId == capital.getID()
                && local.Volumes[0].OriginKingdomId == capital.kingdom.getID()
                && books.HasResearchReference(capital, LocalCrafts);
            bool archiveOnly = Approximately(mod.CityTechnologySystem.GetNumericalEffect(capital, LocalCrafts), 0f);
            Add(writingDelayed && completed && archiveOnly ? "PASS" : "FAIL", "city/book-writing",
                $"Hidden until write timer settles={writingDelayed}; authored local book={completed}; archived knowledge grants no effect={archiveOnly}");
            if (local == null) return;

            var author = capital.units.FirstOrDefault(actor => actor != null && !actor.isRekt() && actor.language != null
                && World.world.books.getPossibleBookType(actor) != null);
            var native = author == null ? null : World.world.books.generateNewBook(author);
            if (native == null)
            {
                Add("INFO", "city/vanilla-book-isolation", "No eligible native author produced a book in the controlled city.");
            }
            else
            {
                string vanillaId = NativeCityBooks.VanillaBookId(native.id);
                bool isolated = books.HasVolume(capital, BookSection.Vanilla, vanillaId)
                    && !books.HasVolume(capital, BookSection.Vanilla, LocalCrafts)
                    && !books.HasVolume(capital, BookSection.Local, vanillaId)
                    && !books.HasVolume(capital, BookSection.Scattered, vanillaId)
                    && !books.TryDeleteBook(capital, BookSection.Vanilla, vanillaId)
                    && World.world.books.get(native.id) == native;
                Add(isolated ? "PASS" : "FAIL", "city/vanilla-book-isolation", $"Native book={vanillaId}; read-only vanilla shelf isolated from technology book={isolated}");
            }

            const float strength = 0.4f;
            float gainMult = mod.KingdomInstitutions.GetTechGainMultiplier(capital.kingdom);
            float tagMult = mod.CivTreeSystem.GetTagMultiplier(capital.culture, technology.Tags);
            bool distributed = books.TryDistribute(capital, capital, local.Id, strength);
            bool sourceIntact = books.HasVolume(capital, BookSection.Local, LocalCrafts);
            bool weakened = Approximately(mod.CityTechnologySystem.GetNumericalEffect(capital, LocalCrafts), strength * technology.LocalEffect * gainMult * tagMult);
            var state = mod.CityTechnologySystem.GetState(capital);
            state.Learned[LocalCrafts] = year;
            bool maxEffect = Approximately(mod.CityTechnologySystem.GetNumericalEffect(capital, LocalCrafts), technology.LocalEffect * gainMult * tagMult);
            state.Learned.Remove(LocalCrafts);
            var losses = new List<CityBookLoss>();
            Action<CityBookLoss> captureLoss = losses.Add;
            books.BookLoss += captureLoss;
            try
            {
                bool zero = !books.ApplyScattering(capital, BookSection.Scattered, local.Id, 0f);
                bool scatteredLoss = books.ApplyScattering(capital, BookSection.Scattered, local.Id, 1f)
                    && Approximately(mod.CityTechnologySystem.GetNumericalEffect(capital, LocalCrafts), 0f);
                bool restored = books.TryDistribute(capital, capital, local.Id, strength);
                bool deleted = books.TryDeleteBook(capital, BookSection.Scattered, local.Id);
                bool events = losses.Count == 2 && losses[0].Reason == BookLossReason.Scattering && losses[1].Reason == BookLossReason.WholeBookDeletion
                    && losses.All(loss => loss.City == capital && loss.Section == BookSection.Scattered && loss.BookId == local.Id
                        && loss.BookDestroyed && loss.Volumes.Count == 1 && loss.Volumes[0].Id == LocalCrafts);
                bool redistributes = books.TryDistribute(capital, capital, local.Id, strength);
                Add(distributed && sourceIntact && weakened && maxEffect && zero && scatteredLoss && restored && deleted && events && redistributes
                    && books.HasVolume(capital, BookSection.Local, LocalCrafts) ? "PASS" : "FAIL", "city/book-scattering",
                    $"Distribution={distributed}, weakened effect={weakened}, local effect takes max={maxEffect}, zero loss={zero}, total loss removes effect={scatteredLoss}, deletion={deleted}, events={events}, distribution restored={redistributes}");
            }
            finally { books.BookLoss -= captureLoss; }

            CheckCityTransfer(capital, local, year);
        }

        private static void CheckResearchReferences(City city, CityBookSnapshot archive, int year)
        {
            var mod = ModClass.I;
            var books = mod.CityBooks;
            var research = mod.CityTechnologySystem;
            var state = research.GetState(city);
            var civ = mod.CivTreeManager.Get(city.culture).OwnedNodes;
            var originalCiv = civ.ToArray();
            state.Save(city);
            city.data.get(CityResearchState.DataKey, out string original, string.Empty);
            city.data.get(CityResearchState.ResourceKey, out float resources, 0f);
            try
            {
                AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreFarmingWaterId);
                AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreStoneCopperId);
                state.LastYear = year - 4;
                state.Slots.Clear();
                state.Slots.Add(new CityResearchSlot { TechnologyId = FieldTools, Locked = true });
                state.Accumulation.Clear();
                state.Breakthrough.Clear();
                state.Foundations.Clear();
                state.Accumulation[FieldTools] = mod.CityTechnologies.Get(FieldTools).BaseCost;
                state.Breakthrough[FieldTools] = 0.05f;
                var researcher = city.units.Where(actor => actor != null && !actor.isRekt() && actor.isAlive() && actor.isAdult())
                    .OrderByDescending(actor => actor.intelligence).First();
                float rate = CityTechnologySystem.BreakthroughRate(researcher);
                var before = research.GetOverview(city).Projects[0];
                bool archiveOnly = archive.Source == BookSource.CapitalCopy && !before.Paused && !before.ReferenceActive
                    && !books.HasResearchReference(city, FieldTools);
                bool zero = books.TryDistribute(city, city, archive.Id, 0f) && !books.HasResearchReference(city, FieldTools);
                bool received = books.TryDistribute(city, city, archive.Id, 0.4f) && !books.HasResearchReference(city, "tech_house_3");
                var active = research.GetOverview(city).Projects[0];
                int rolls = 0;
                research.ProcessCityYear(city, year - 3, () => { rolls++; return 1d; });
                float accelerated = state.ProgressFor(FieldTools);
                bool faster = active.ReferenceActive && active.RemainingYears < before.RemainingYears
                    && active.EurekaChance == before.EurekaChance && Approximately(active.Breakthrough, before.Breakthrough)
                    && Approximately(accelerated, before.Breakthrough + 2f * rate);
                research.Remove(city);
                state = research.GetState(city);
                research.ProcessCityYear(city, year - 3, () => { rolls++; return 0d; });
                var reloaded = research.GetOverview(city).Projects[0];
                bool once = rolls == 1 && reloaded.ReferenceActive && reloaded.RemainingYears == active.RemainingYears - 1
                    && Approximately(reloaded.Breakthrough, accelerated);
                bool withdrawn = books.TryDeleteBook(city, BookSection.Scattered, archive.Id);
                var after = research.GetOverview(city).Projects[0];
                research.ProcessCityYear(city, year - 2, () => { rolls++; return 1d; });
                bool resumed = withdrawn && !after.ReferenceActive && Approximately(after.Breakthrough, accelerated)
                    && rolls == 2 && Approximately(state.ProgressFor(FieldTools), accelerated + rate);
                Add(archiveOnly && zero && received && faster && once && resumed ? "PASS" : "FAIL", "city/reference-transfer",
                    $"Archive excluded={archiveOnly}, zero excluded={zero}, exact volume={received}, accelerated={faster}, years={before.RemainingYears}/{active.RemainingYears}, reload once={once}, withdrawal={resumed}");

                state.Slots[0] = new CityResearchSlot { TechnologyId = LocalCrafts, Locked = true };
                state.Accumulation.Clear();
                bool waiting = !research.GetOverview(city).Projects[0].ReferenceActive;
                state.Accumulation[LocalCrafts] = mod.CityTechnologies.Get(LocalCrafts).BaseCost;
                bool both = books.HasVolume(city, BookSection.Local, LocalCrafts) && books.GetScatteredStrength(city, LocalCrafts) > 0f;
                research.ProcessCityYear(city, year - 1, () => { rolls++; return 1d; });
                bool single = Approximately(state.ProgressFor(LocalCrafts), 2f * rate);
                state.Breakthrough[LocalCrafts] = 1f - 1.5f * rate;
                research.ProcessCityYear(city, year, () => { rolls++; return 1d; });
                bool finished = state.Learned.ContainsKey(LocalCrafts) && !state.Breakthrough.ContainsKey(LocalCrafts) && rolls == 3;
                Add(waiting && both && single && finished ? "PASS" : "FAIL", "city/reference-stacking",
                    $"Inactive before threshold={waiting}, both sources={both}, single bonus={single}, completion without extra roll={finished}");
            }
            finally
            {
                books.TryDeleteBook(city, BookSection.Scattered, archive.Id);
                civ.Clear();
                civ.UnionWith(originalCiv);
                city.data.set(CityResearchState.DataKey, original);
                city.data.set(CityResearchState.ResourceKey, resources);
                research.Remove(city);
            }
        }

        private static void CheckImprovements(City city)
        {
            const string farm = "tech_farm_management";
            const string grain = "tech_grain_stores";
            const string fish = "tech_fishery_management";
            var mod = ModClass.I;
            var research = mod.CityTechnologySystem;
            var state = research.GetState(city);
            var nodes = mod.CivTreeManager.Get(city.culture).OwnedNodes;
            var originalNodes = nodes.ToArray();
            state.Save(city);
            city.data.get(CityResearchState.DataKey, out string original, string.Empty);
            city.data.get(CityResearchState.ResourceKey, out float resources, 0f);
            int year = Math.Max(0, Date.getCurrentYear() - 3);
            try
            {
                state.Learned.Clear();
                state.Foundations.Clear();
                state.Accumulation.Clear();
                state.Breakthrough.Clear();
                state.Slots.Clear();
                state.LastYear = year - 1;
                state.CompletedResearch = null;
                foreach (string id in new[] { farm, grain, fish, "tech_house_1", "tech_hall_1", "tech_field_ditches", "tech_crop_schedule", "tech_shelter" })
                    state.Learned[id] = year;
                state.Save(city);
                research.Remove(city);
                state = research.GetState(city);
                bool gated = state.CompletedResearch.Count == 7 && !research.SetImprovement(city, 0, farm, new[] { grain });
                state.Learned["tech_mine"] = year;
                state.CompletedResearch.Add("tech_mine");
                state.CompletedResearch.Add("tech_mine");
                bool valid = state.CompletedResearch.Count == 8 && !research.SetImprovement(city, 0, farm, new[] { grain, grain })
                    && !research.SetImprovement(city, 0, farm, new[] { LocalCrafts }) && !research.SetImprovement(city, 0, farm, new[] { farm });
                bool started = research.SetImprovement(city, 0, farm, new[] { grain, fish }) && !research.SetImprovement(city, 1, farm, new[] { fish });
                research.ProcessCityYear(city, year, () => 1d, () => 1d);
                float progress = state.ImprovementProjects[farm].Progress;
                bool distinct = progress > 0f && state.ProgressFor(farm) == 0f && research.GetOverview(city).Projects[0].IsImprovement;
                state.Learned.Remove(grain);
                research.ProcessCityYear(city, ++year, () => 1d, () => 1d);
                bool paused = !state.Slots.Any(slot => slot?.IsImprovement == true) && state.ImprovementProjects[farm].Progress == progress;
                state.Learned[grain] = year;
                bool resumed = research.SetImprovement(city, 0, farm, new[] { fish, grain }) && state.ImprovementProjects[farm].Progress == progress;
                Add(gated && valid && started && distinct && paused && resumed ? "PASS" : "FAIL", "city/improvement-eligibility",
                    $"Legacy count and threshold={gated}, valid sources={valid}, exclusive main={started}, separate progress={distinct}, paused={paused}, resumed={resumed}");
                state.ImprovementProjects[farm].Progress = 0.99f;
                int inherited = 0;
                state.Slots.RemoveRange(1, state.Slots.Count - 1);
                nodes.Remove(CivNodeLibrary.CoreScholarshipId);
                float baseline = research.GetNumericalEffect(city, farm);
                research.ProcessCityYear(city, ++year, () => 1d, () => ++inherited == 1 ? 0d : 1d);
                var result = state.Improvements[farm];
                float enhanced = research.GetNumericalEffect(city, farm);
                bool exact = Approximately(result.Bonus, 0.065f) && result.Shares.SequenceEqual(new[] { 0.3f, 0.7f })
                    && Approximately(enhanced, baseline * 1.65f) && state.CompletedResearch.Count == 8;
                research.Remove(city);
                state = research.GetState(city);
                research.ProcessCityYear(city, year, () => 0d, () => throw new InvalidOperationException("Duplicate year rerolled the improvement."));
                bool reload = Approximately(state.Improvements[farm].Bonus, result.Bonus) && state.Improvements[farm].Year == year;
                research.RecordPractice(city, farm, PracticeSource.Production);
                bool practice = state.Foundations[fish].Practiced && state.Foundations[grain].Practiced;
                state.Learned.Remove(fish);
                bool stopped = Approximately(research.GetNumericalEffect(city, farm), baseline);
                state.Learned[fish] = year;
                bool restored = Approximately(research.GetNumericalEffect(city, farm), baseline * 1.65f);
                Add(exact && reload && practice && stopped && restored ? "PASS" : "FAIL", "city/improvement-effects",
                    $"Base={baseline:0.####}, enhanced={enhanced:0.####}, raw bonus={result.Bonus:0.####}, shares={string.Join(",", result.Shares)}, completed={state.CompletedResearch.Count}, inherited={exact}, reloaded={reload}, practice={practice}, inactive={stopped}, restored={restored}");
                state.Slots.Clear();
                state.Accumulation.Clear();
                research.ProcessCityYear(city, ++year, () => 1d, () => 0d);
                bool auto = state.Slots[0]?.IsImprovement == true && state.Slots[0].TechnologyId == farm && !state.Slots[0].Locked;
                state.ImprovementProjects[farm].Progress = 0.99f;
                research.ProcessCityYear(city, ++year, () => 1d, () => 1d);
                bool retained = state.Improvements[farm].Year == result.Year;
                research.SetImprovement(city, 0, farm, new[] { grain });
                state.ImprovementProjects[farm].Progress = 0.99f;
                research.ProcessCityYear(city, ++year, () => 1d, () => 0.5d);
                bool replaced = state.Improvements.Count == 1 && Approximately(state.Improvements[farm].Bonus, 0.025f);
                Add(auto && retained && replaced && CityTechnologySystem.ImprovementChance(20) == 0.25d ? "PASS" : "FAIL", "city/improvement-replacement",
                    $"Auto draw={auto}, kept stronger version={retained}, manual replacement={replaced}");
                CheckImprovementWriting(city);
                var fixture = Newtonsoft.Json.JsonConvert.DeserializeObject<CityResearchState>(original);
                fixture.CompletedResearch.UnionWith(state.CompletedResearch);
                fixture.Learned[grain] = year;
                fixture.Improvements[farm] = state.Improvements[farm];
                original = Newtonsoft.Json.JsonConvert.SerializeObject(fixture);
            }
            finally
            {
                nodes.Clear();
                nodes.UnionWith(originalNodes);
                city.data.set(CityResearchState.DataKey, original);
                city.data.set(CityResearchState.ResourceKey, resources);
                research.Remove(city);
            }
        }

        private static void CheckCityTransfer(City capital, CityBookSnapshot sourceBook, int year)
        {
            Kingdom allied = capital.kingdom;
            var other = World.world.kingdoms.FirstOrDefault(kingdom => kingdom != null && kingdom != allied && !kingdom.isRekt()
                && kingdom.isCiv() && kingdom.capital != null && !kingdom.capital.isRekt());
            var template = other?.capital.units.FirstOrDefault(actor => actor != null && !actor.isRekt() && actor.culture != null);
            var site = template == null ? null : FindSpaciousSettlementTile();
            if (site == null)
            {
                Add("INFO", "city/book-transfer", "A second living kingdom with a valid settlement site was unavailable.");
                return;
            }

            var founder = World.world.units.spawnNewUnit(template.asset.id, site, false, true, 6f, null, false, true);
            if (founder == null)
            {
                Add("INFO", "city/book-transfer", "The native spawner could not create a second-city founder.");
                return;
            }
            founder.setSubspecies(template.subspecies);
            founder.joinKingdom(other);
            founder.setCulture(template.culture);
            if (template.language != null) founder.joinLanguage(template.language);
            var city = World.world.cities.buildNewCity(founder, site.zone);
            if (city == null)
            {
                Add("INFO", "city/book-transfer", "The native city builder rejected the controlled settlement site.");
                return;
            }
            founder.joinCity(city);
            city.setCulture(template.culture);
            World.world.cities.checkLists();
            if (!EnsureFixtureLibrary(city))
            {
                Add("INFO", "city/book-transfer", "No legal library site for the second settlement.");
                return;
            }

            _secondaryCityId = city.getID();
            var mod = ModClass.I;
            var books = mod.CityBooks;
            var state = mod.CityTechnologySystem.GetState(city);
            state.Learned[FieldTools] = year;
            state.Save(city);
            books.QueueTechnology(city, FieldTools, mod.CityTechnologies.Get(FieldTools).CodexGroupId, 1);
            books.ProcessYear(city, year + 1);
            var local = FindBook(city, BookSection.Local, FieldTools);
            bool isolated = !books.TryDistribute(capital, city, sourceBook.Id, 0.5f)
                && !books.HasVolume(city, BookSection.Scattered, LocalCrafts);
            city.joinAnotherKingdom(allied);
            bool shared = city.kingdom == allied && books.TryDistribute(capital, city, sourceBook.Id, 0.5f)
                && books.HasVolume(city, BookSection.Scattered, LocalCrafts);
            bool copied = local != null && books.TryCopyToCapital(city, capital, local.Id)
                && FindBook(capital, BookSection.Local, FieldTools)?.Volumes.Any(volume => volume.OriginCityId == city.getID()
                    && volume.OriginKingdomId == other.getID()) == true;
            city.joinAnotherKingdom(other);
            bool cleared = city.kingdom == other && !books.HasVolume(city, BookSection.Scattered, LocalCrafts);
            bool retained = books.HasVolume(city, BookSection.Local, FieldTools) && mod.CityTechnologySystem.HasPermit(city, FieldTools);
            city.joinAnotherKingdom(allied);
            bool noResurrection = city.kingdom == allied && !books.HasVolume(city, BookSection.Scattered, LocalCrafts);
            city.joinAnotherKingdom(other);
            Add(isolated && shared && copied && cleared && retained && noResurrection ? "PASS" : "FAIL", "city/book-transfer",
                $"City={city.getID()}; cross-kingdom blocked={isolated}; same kingdom scattered={shared}, capital copy retains provenance={copied}; native transfer clears distribution={cleared}, local permit and book retained={retained}, rejoining does not restore distribution={noResurrection}");
            if (copied) CheckResearchReferences(capital, FindBook(capital, BookSection.Local, FieldTools), year);
        }

        private static WorldTile FindSpaciousSettlementTile()
        {
            foreach (var tile in World.world.tiles_list)
            {
                if (tile == null || tile.world_edge || tile.zone.hasCity() || !tile.Type.can_build_on || tile.hasBuilding())
                    continue;
                bool spacious = true;
                for (int dx = -3; dx <= 3 && spacious; dx++)
                {
                    for (int dy = -3; dy <= 3; dy++)
                    {
                        var nb = World.world.GetTile(tile.x + dx, tile.y + dy);
                        if (nb == null || nb.world_edge || !nb.Type.can_build_on || nb.hasBuilding()
                            || nb.zone.hasCity() || !nb.isSameIsland(tile))
                        {
                            spacious = false;
                            break;
                        }
                    }
                }
                if (spacious) return tile;
            }
            return World.world.tiles_list.FirstOrDefault(tile => tile != null && !tile.world_edge
                && !tile.zone.hasCity() && tile.Type.can_build_on && !tile.hasBuilding());
        }

        private static bool EnsureFixtureLibrary(City city)
        {
            if (KingdomAdminSystem.CountLibraries(city) > 0) return true;
            var center = city.getTile();
            var actorAsset = city.getActorAsset();
            var asset = actorAsset == null ? null : AssetManager.buildings.getSimple("library_" + actorAsset.architecture_id);
            if (center == null || asset == null) return false;

            foreach (var tile in World.world.tiles_list.Where(tile => tile != null && !tile.world_edge && tile.Type.can_build_on
                && (tile.zone.city == null || tile.zone.city == city) && tile.isSameIsland(center)))
            {
                int left = tile.x - asset.fundament.left;
                int bottom = tile.y - asset.fundament.bottom;
                var footprint = from x in Enumerable.Range(left, asset.fundament.width)
                                from y in Enumerable.Range(bottom, asset.fundament.height)
                                select World.world.GetTile(x, y);
                var parts = footprint.ToArray();
                if (parts.Any(part => part == null || !part.Type.can_build_on || part.hasBuilding()
                    || (part.zone.city != null && part.zone.city != city) || !part.isSameIsland(center))) continue;
                foreach (var zone in parts.Select(part => part.zone).Distinct().Where(zone => zone.city == null)) city.addZone(zone);
                if (!World.world.buildings.canBuildFrom(tile, asset, city)) continue;
                var library = World.world.buildings.addBuilding(asset, tile);
                if (library == null || library.city != city) return false;
                library.completeConstruction();
                if (city.under_construction_building == library) city.under_construction_building = null;
                World.world.buildings.checkContainer();
                World.world.cities.updateDirtyBuildings();
                return KingdomAdminSystem.CountLibraries(city) > 0;
            }

            return false;
        }

        private static bool Approximately(float a, float b) => Math.Abs(a - b) < 0.001f;

        private static CityBookSnapshot FindBook(City city, BookSection section, string volumeId)
            => ModClass.I.CityBooks.GetBooks(city, section).FirstOrDefault(book => book.Volumes.Any(volume => volume.Id == volumeId));

        private static void StepOpenCityTechnologyCz()
        {
            var city = World.world.cities.get(_technologyCityId);
            if (_settleFrames == 0)
            {
                LocalizedTextManager.instance.setLanguage("cz");
                World.world.console?.Hide();
                ScrollWindow.hideAllEvent(pWithAnimation: false);
                SelectedMetas.selected_city = city;
                ScrollWindow.showWindow("city", pSkipAnimation: true);
            }

            if (++_settleFrames < SettleFrames) return;
            var window = ScrollWindow.get("city");
            var panel = CityTechnologyPanel.Find(window);
            if (panel == null)
            {
                Add("FAIL", "ui/city-technology-cz", "Opening the native city window did not install the technology panel.");
                Next(Stage.SaveWorld);
                return;
            }

            var researchState = ModClass.I.CityTechnologySystem.GetState(city);
            string beforePanel = Newtonsoft.Json.JsonConvert.SerializeObject(researchState.Foundations);
            window.tabs.showTab(CityTechnologyPanel.TabName);
            panel.Refresh();
            bool unchanged = beforePanel == Newtonsoft.Json.JsonConvert.SerializeObject(researchState.Foundations);
            if (!panel.isActiveAndEnabled || window.GetComponent<CityWindow>()?.meta_object != city)
            {
                Add("FAIL", "ui/city-technology-cz", "The selected city's technology tab is not active.");
                Next(Stage.SaveWorld);
                return;
            }

            var controls = panel.transform.Find("Foundation/Controls");
            var edit = panel.transform.Find("Foundation/FoundationBanner/Edit").GetComponent<UnityEngine.UI.Button>();
            var selector = panel.transform.Find("Foundation/Selector");
            var strength = selector.Find("Strength").GetComponent<UnityEngine.UI.Text>();
            var technology = selector.Find("Technology").GetComponent<UnityEngine.UI.Text>();
            string originalName = technology.text;
            bool collapsed = !controls.gameObject.activeSelf && !string.IsNullOrEmpty(originalName) && strength.text.EndsWith("/100");
            edit.onClick.Invoke();
            selector.Find(">").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            bool isolated = !controls.gameObject.activeSelf && technology.text != originalName;
            selector.Find("<").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            unchanged &= beforePanel == Newtonsoft.Json.JsonConvert.SerializeObject(researchState.Foundations);
            edit.onClick.Invoke();
            var increase = controls?.Find("+10")?.GetComponent<UnityEngine.UI.Button>();
            var decrease = controls?.Find("-10")?.GetComponent<UnityEngine.UI.Button>();
            var reset = controls?.Find("Reset")?.GetComponent<UnityEngine.UI.Button>();
            bool visible = increase != null && decrease != null && reset != null && controls.gameObject.activeInHierarchy;
            bool adjusted = false;
            if (visible)
            {
                reset.onClick.Invoke();
                increase.onClick.Invoke();
                var edited = CityResearchState.Load(city);
                bool shown = strength.text == "70/100" && technology.text == originalName;
                decrease.onClick.Invoke();
                var restored = CityResearchState.Load(city);
                adjusted = shown && strength.text == "60/100" && edited.Foundations.Any(pair => pair.Value.Strength == 70f && restored.Foundations[pair.Key].Strength == 60f);
            }
            edit.onClick.Invoke();
            Add(collapsed && isolated && visible && adjusted && unchanged ? "PASS" : "FAIL", "ui/foundation-controls",
                $"Collapsed={collapsed}, switching closes controls={isolated}, visible={visible}, read-only preview={unchanged}, adjusted and restored={adjusted}");
            Next(Stage.CaptureCityTechnologyCz);
        }

        private static void StepOpenCityTopics()
        {
            var panel = CityTechnologyPanel.Find(ScrollWindow.get("city"));
            var slot = panel.transform.Find("Research/ResearchProjects/ResearchSlot");
            var picker = slot.Find("TopicPicker");
            var toggle = slot.Find("Top/Choose").GetComponent<UnityEngine.UI.Button>();
            var city = World.world.cities.get(_technologyCityId);
            var research = ModClass.I.CityTechnologySystem;
            bool compact = !picker.gameObject.activeSelf && slot.Find("ResearchProgress").gameObject.activeInHierarchy;
            var usage = panel.transform.Find("Research/ResearchBanner/Right").GetComponent<UnityEngine.UI.Text>();
            var projects = research.GetOverview(city).Projects;
            int occupied = projects.Count(project => !string.IsNullOrEmpty(project.TechnologyId));
            bool counted = usage.text.EndsWith($"{occupied}/{projects.Count}") && slot.Find("Top/SlotNumber").GetComponent<UnityEngine.UI.Text>().text == "1";
            toggle.onClick.Invoke();
            var release = picker.Find("Release").GetComponent<UnityEngine.UI.Button>();
            bool opened = release.gameObject.activeInHierarchy;
            toggle.onClick.Invoke();
            bool preserved = !picker.gameObject.activeSelf && research.GetOverview(city).Projects[0].Locked;
            toggle.onClick.Invoke();
            release.onClick.Invoke();
            bool idle = !picker.gameObject.activeSelf && !slot.Find("ResearchProgress").gameObject.activeSelf
                && !slot.Find("Top/Icon").gameObject.activeSelf && !slot.Find("Top/SlotTag").gameObject.activeSelf
                && usage.text.EndsWith($"{occupied - 1}/{projects.Count}") && research.GetOverview(city).Projects[0].TechnologyId == null;
            toggle.onClick.Invoke();
            bool choosing = picker.gameObject.activeInHierarchy && !release.gameObject.activeSelf;
            Add(compact && counted && opened && preserved && idle && choosing ? "PASS" : "FAIL", "ui/city-topic-toggle",
                $"Compact={compact}, counted={counted}, opened={opened}, cancel retained focus={preserved}, automatic={idle}, choosing={choosing}");
            Next(Stage.CaptureCityTopicsCz);
        }

        private static void StepCheckCityTopicSelection()
        {
            var panel = CityTechnologyPanel.Find(ScrollWindow.get("city"));
            var slot = panel.transform.Find("Research/ResearchProjects/ResearchSlot");
            var picker = slot.Find("TopicPicker");
            var city = World.world.cities.get(_technologyCityId);
            var research = ModClass.I.CityTechnologySystem;
            int index = research.AvailableTopics(city, 0).FindIndex(topic => topic.Id == LocalCrafts);
            var choice = picker.Find("Topic_" + index);
            bool visible = choice != null && choice.gameObject.activeInHierarchy && choice.GetComponent<RectTransform>().rect.height >= 18f;
            bool ready = visible && choice.Find("Arrow").gameObject.activeInHierarchy && choice.Find("Amount").GetComponent<UnityEngine.UI.Text>().color
                == picker.Find("Instruction/Bonus").GetComponent<UnityEngine.UI.Text>().color;
            var improvement = picker.Find("Improvement_0");
            bool assigned = improvement != null && improvement.gameObject.activeInHierarchy;
            if (assigned)
            {
                improvement.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                var selected = research.GetOverview(city).Projects[0];
                assigned = selected.IsImprovement && selected.Locked && !selected.ReferenceActive && !picker.gameObject.activeSelf;
                slot.Find("Top/Choose").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                picker.Find("Release").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                slot.Find("Top/Choose").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            }
            Add(assigned ? "PASS" : "FAIL", "ui/improvement-selection", $"Selected local improvement from the topic list={assigned}");
            if (visible) choice.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            var project = research.GetOverview(city).Projects[0];
            bool restored = project.Locked && project.TechnologyId == LocalCrafts && Approximately(project.Breakthrough, 0.3f)
                && !picker.gameObject.activeSelf && slot.Find("ResearchProgress").gameObject.activeInHierarchy;
            Add(visible && ready && restored ? "PASS" : "FAIL", "ui/city-topic-select", $"Visible={visible}, ready highlighted={ready}, project and progress restored={restored}");
            panel.transform.Find("Foundation/FoundationBanner/Edit").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Next(Stage.CaptureCityFoundationCz);
        }

        private static void StepResizeCityWindow()
        {
            var window = ScrollWindow.get("city");
            var panel = CityTechnologyPanel.Find(window);
            if (_settleFrames == 0)
            {
                var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(window.transform_viewport, panel.transform.Find("Foundation"));
                var viewport = window.transform_viewport.rect;
                bool visible = bounds.min.y >= viewport.yMin && bounds.max.y <= viewport.yMax;
                Add(visible ? "PASS" : "FAIL", "ui/city-foundation-visible", $"Foundation={bounds.min.y:0.#}..{bounds.max.y:0.#}, viewport={viewport.yMin:0.#}..{viewport.yMax:0.#}");
                _cityOriginalWidth = Screen.width;
                _cityOriginalHeight = Screen.height;
                _cityOriginalMode = Screen.fullScreenMode;
                _cityScreenChanged = true;
                Screen.SetResolution(960, 640, FullScreenMode.Windowed);
                LocalizedTextManager.instance.setLanguage("en");
            }
            if (++_settleFrames < SettleFrames || Screen.width != 960 || Screen.height != 640) return;
            var mod = ModClass.I;
            var city = World.world.cities.get(_technologyCityId);
            var nodes = mod.CivTreeManager.Get(city.culture).OwnedNodes;
            _cityOriginalNodes = nodes.ToArray();
            AddCivWithAncestors(mod.Nodes, nodes, CivNodeLibrary.CoreWalledPolisId);
            AddCivWithAncestors(mod.Nodes, nodes, CivNodeLibrary.CoreAgronomyMedId);
            AddCivWithAncestors(mod.Nodes, nodes, CivNodeLibrary.CoreScriptRitesId);
            panel.Refresh();
            var projects = panel.transform.Find("Research/ResearchProjects");
            var second = projects.GetChild(1);
            window.scrollRect.verticalNormalizedPosition = 1f;
            second.Find("Top/Choose").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Next(Stage.CaptureCitySmallTopics);
        }

        private static void StepRestoreCityWindow()
        {
            if (_settleFrames == 0)
            {
                var window = ScrollWindow.get("city");
                var panel = CityTechnologyPanel.Find(window);
                var slot = panel.transform.Find("Research/ResearchProjects").GetChild(1);
                var picker = slot.Find("TopicPicker");
                var choices = picker.GetComponentsInChildren<UnityEngine.UI.Button>().Where(button => button.name.StartsWith("Topic_", StringComparison.Ordinal)).ToArray();
                var viewport = window.transform_viewport;
                var top = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, slot.Find("Top"));
                var first = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, choices.First().transform);
                bool visible = top.max.y <= viewport.rect.yMax && first.min.y >= viewport.rect.yMin;
                bool separated = choices.All(button =>
                {
                    var name = RectTransformUtility.CalculateRelativeRectTransformBounds(button.transform, button.transform.Find("Label"));
                    var amount = RectTransformUtility.CalculateRelativeRectTransformBounds(button.transform, button.transform.Find("Amount"));
                    return name.size.x > 0f && amount.size.x > 0f && name.max.x < amount.min.x;
                });
                Add(visible && separated && choices.Length > 1 ? "PASS" : "FAIL", "ui/city-second-slot",
                    $"Screen={Screen.width}x{Screen.height}, choices={choices.Length}, visible={visible}, separated={separated}, scroll={window.scrollRect.verticalNormalizedPosition:0.###}");
                var city = World.world.cities.get(_technologyCityId);
                var nodes = ModClass.I.CivTreeManager.Get(city.culture).OwnedNodes;
                nodes.Clear();
                nodes.UnionWith(_cityOriginalNodes);
                slot.Find("Top/Choose").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
                LocalizedTextManager.instance.setLanguage("cz");
                Screen.SetResolution(_cityOriginalWidth, _cityOriginalHeight, _cityOriginalMode);
            }
            if (++_settleFrames < SettleFrames || Screen.width != _cityOriginalWidth || Screen.height != _cityOriginalHeight || Screen.fullScreenMode != _cityOriginalMode) return;
            _cityScreenChanged = false;
            Add("PASS", "ui/city-window-restored", $"Screen={Screen.width}x{Screen.height}, mode={Screen.fullScreenMode}");
            Next(Stage.CheckInstitutions);
        }

        private static void RememberCityResearch()
        {
            if (_technologyCityId < 0) return;
            var city = World.world.cities.get(_technologyCityId);
            _savedCityResearch = ModClass.I.CityTechnologySystem.GetOverview(city);
            _savedLocalBook = FindBook(city, BookSection.Local, LocalCrafts);
            _savedScatteredBook = FindBook(city, BookSection.Scattered, LocalCrafts);
        }

        private static void VerifyCityResearchReload()
        {
            if (_technologyCityId < 0 || _savedCityResearch == null)
            {
                Add("FAIL", "persistence/city-research-reload", "No city research snapshot was captured before saving.");
                return;
            }

            var city = World.world.cities.get(_technologyCityId);
            var research = ModClass.I.CityTechnologySystem.GetOverview(city);
            var afterLocal = FindBook(city, BookSection.Local, LocalCrafts);
            var afterScattered = FindBook(city, BookSection.Scattered, LocalCrafts);
            var cityState = ModClass.I.CityTechnologySystem.GetState(city);
            const string farm = "tech_farm_management";
            var improvement = CityTechnologySystem.ActiveImprovement(cityState, farm);
            var mod = ModClass.I;
            float expected = 0.125f * mod.KingdomInstitutions.GetTechGainMultiplier(city.kingdom)
                * mod.CivTreeSystem.GetTagMultiplier(city.culture, mod.CityTechnologies.Get(farm).Tags);
            bool preserved = improvement != null && improvement.Supporting.SequenceEqual(new[] { "tech_grain_stores" })
                && improvement.Shares.SequenceEqual(new[] { 0.5f }) && Approximately(improvement.Bonus, 0.025f)
                && Approximately(mod.CityTechnologySystem.GetNumericalEffect(city, farm), expected);
            Add(preserved ? "PASS" : "FAIL", "persistence/improvement-reload", $"Source, share and final effect retained={preserved}, expected={expected:0.####}");
            bool owner = city != null && !city.isRekt() && city.kingdom?.getID() == _technologyCityOwnerId;
            bool projects = research.Projects.Count == _savedCityResearch.Projects.Count && research.Projects.Zip(_savedCityResearch.Projects,
                (a, b) => a.TechnologyId == b.TechnologyId && Approximately(a.Experience, b.Experience)
                    && Approximately(a.RequiredExperience, b.RequiredExperience) && Approximately(a.Breakthrough, b.Breakthrough)
                    && a.Locked == b.Locked && a.Paused == b.Paused && a.ReferenceActive == b.ReferenceActive
                    && (!a.ReferenceActive || a.RemainingYears == b.RemainingYears)).All(match => match);
            bool technologies = research.Technologies.Count == _savedCityResearch.Technologies.Count && research.Technologies.Zip(_savedCityResearch.Technologies,
                (a, b) => a.TechnologyId == b.TechnologyId && a.IsLocal == b.IsLocal && a.IsScattered == b.IsScattered).All(match => match);
            bool experience = Approximately(research.AnnualExperience, _savedCityResearch.AnnualExperience);
            bool local = MatchesBook(afterLocal, _savedLocalBook);
            bool scattered = MatchesBook(afterScattered, _savedScatteredBook);
            Add(owner && projects && technologies && experience ? "PASS" : "FAIL", "persistence/city-research-reload",
                $"City={_technologyCityId}, owner retained={owner}, projects={projects}, technologies={technologies}, annual XP={experience}");
            bool booksTested = _savedLocalBook != null || _savedScatteredBook != null;
            Add(local && scattered ? booksTested ? "PASS" : "INFO" : "FAIL", "persistence/city-books-reload",
                $"Local={afterLocal?.Id ?? "none"} ({local}), scattered={afterScattered?.Id ?? "none"} ({scattered}), pre-save book present={booksTested}");
        }

        private static bool MatchesBook(CityBookSnapshot after, CityBookSnapshot before)
        {
            if (before == null || after == null) return after == before;
            return after.Id == before.Id && after.Kind == before.Kind && after.GroupId == before.GroupId
                && after.Source == before.Source && after.SourceCityId == before.SourceCityId
                && after.SourceKingdomId == before.SourceKingdomId && Approximately(after.Strength, before.Strength)
                && after.Volumes.Count == before.Volumes.Count && after.Volumes.Zip(before.Volumes,
                    (a, b) => a.Id == b.Id && a.OriginCityId == b.OriginCityId && a.OriginKingdomId == b.OriginKingdomId).All(match => match);
        }
    }
}
#endif
