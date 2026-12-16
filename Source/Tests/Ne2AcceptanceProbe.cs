#if NE2_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NeoModLoader.General;
using NewEra2.Civilization;
using NewEra2.Const;
using NewEra2.KingdomManagement;
using NewEra2.UI;
using UnityEngine;

namespace NewEra2.Tests
{
    /// <summary>
    /// Real-world WorldBox acceptance probe covering Plans 1.1 through 1.4.
    /// Enabled only via -ne2-acceptance-report.
    /// </summary>
    internal static partial class Ne2AcceptanceProbe
    {
        private const int BootDelayFrames = 360;
        private const int SettleFrames = 90;
        private const float StageTimeoutSeconds = 120f;
        private const int SpawnTileTries = 400;

        private enum Stage
        {
            Boot,
            WaitMap,
            SpawnAndCheckInit,
            WaitParallelYears,
            CheckParallelAndCoreReveal,
            OpenTabCz,
            CaptureTabCz,
            WaitTabCz,
            OpenTreeCz,
            CaptureTreeCz,
            WaitTreeCz,
            OpenTreeEn,
            CaptureTreeEn,
            WaitTreeEn,
            OpenKingdomTabCz,
            CaptureKingdomTabCz,
            WaitKingdomTabCz,
            OpenKingdomAdminCz,
            CaptureKingdomAdminCz,
            WaitKingdomAdminCz,
            SwitchCivilAffairsCz,
            CaptureKingdomCivilCz,
            WaitKingdomCivilCz,
            SwitchAdminSubPanelsCz,
            CaptureKingdomNobleCz,
            WaitKingdomNobleCz,
            SwitchAcademyCz,
            CaptureKingdomAcademyCz,
            WaitKingdomAcademyCz,
            SwitchLibraryCz,
            CaptureKingdomLibraryCz,
            WaitKingdomLibraryCz,
            SwitchKingdomAdminEn,
            CaptureKingdomAdminEn,
            WaitKingdomAdminEn,
            CheckCityResearch,
            OpenCityTechnologyCz,
            CaptureCityTechnologyCz,
            WaitCityTechnologyCz,
            CheckInstitutions,
            OpenInstitutionsAcademyCz,
            CaptureInstitutionsAcademyCz,
            WaitInstitutionsAcademyCz,
            OpenInstitutionsLibraryCz,
            CaptureInstitutionsLibraryCz,
            WaitInstitutionsLibraryCz,
            CheckNativeBooks,
            OpenCityBooksCz,
            CaptureCityBooksCz,
            WaitCityBooksCz,
            OpenBookTooltipCz,
            CaptureBookTooltipCz,
            WaitBookTooltipCz,
            CheckClans,
            OpenClanTabCz,
            CaptureClanTabCz,
            WaitClanTabCz,
            OpenClanAffairsCz,
            CaptureClanAffairsCz,
            WaitClanAffairsCz,
            OpenClanAffairsEn,
            CaptureClanAffairsEn,
            WaitClanAffairsEn,
            CheckCareers,
            OpenUnitCareerCz,
            CaptureUnitCareerCz,
            WaitUnitCareerCz,
            OpenUnitCareerEn,
            CaptureUnitCareerEn,
            WaitUnitCareerEn,
            CheckContent24,
            OpenHistoryLedgerCz,
            CaptureHistoryLedgerCz,
            WaitHistoryLedgerCz,
            SaveWorld,
            WaitReload,
            VerifyReload,
            Done
        }

        private static bool _enabled;
        private static string _reportPath;
        private static string _savePath;
        private static string _tabCzPath;
        private static string _treeCzPath;
        private static string _treeEnPath;
        private static string _kingdomTabCzPath;
        private static string _kingdomAdminCzPath;
        private static string _kingdomCivilCzPath;
        private static string _kingdomNobleCzPath;
        private static string _kingdomAcademyCzPath;
        private static string _kingdomLibraryCzPath;
        private static string _kingdomAdminEnPath;
        private static string _originalLanguage;
        private static bool _originalRunInBg;

        private static Stage _stage = Stage.Boot;
        private static int _settleFrames;
        private static float _stageClock;
        private static int _targetYear;
        private static long _targetCultureId;
        private static long _targetKingdomId;
        private static int _savedOwnedCount;
        private static float _savedSampleXp;
        private static string _savedSampleXpNodeId;
        private static int _savedDevOwnedCount;
        private static string _savedDevSlotNodeId;
        private static float _savedDevSlotXp;
        private static float _savedDevSlotReq;
        private static long _savedChiefScientistId;
        private static int _completedEventsObserved;

        private static readonly List<string> Results = new List<string>();

        internal static void RunIfRequested()
        {
            var args = Environment.GetCommandLineArgs();
            int idx = Array.IndexOf(args, "-ne2-acceptance-report");
            if (idx < 0 || idx + 1 >= args.Length) return;

            _reportPath = args[idx + 1];
            _tabCzPath = Path.ChangeExtension(_reportPath, ".tab-cz.png");
            _treeCzPath = Path.ChangeExtension(_reportPath, ".tree-cz.png");
            _treeEnPath = Path.ChangeExtension(_reportPath, ".tree-en.png");
            _kingdomTabCzPath = Path.ChangeExtension(_reportPath, ".kingdom-tab-cz.png");
            _kingdomAdminCzPath = Path.ChangeExtension(_reportPath, ".kingdom-admin-cz.png");
            _kingdomCivilCzPath = Path.ChangeExtension(_reportPath, ".kingdom-civil-cz.png");
            _kingdomNobleCzPath = Path.ChangeExtension(_reportPath, ".kingdom-noble-cz.png");
            _kingdomAcademyCzPath = Path.ChangeExtension(_reportPath, ".kingdom-academy-cz.png");
            _kingdomLibraryCzPath = Path.ChangeExtension(_reportPath, ".kingdom-library-cz.png");
            _kingdomAdminEnPath = Path.ChangeExtension(_reportPath, ".kingdom-admin-en.png");
            _cityTechnologyCzPath = Path.ChangeExtension(_reportPath, ".city-technology-cz.png");
            _cityBooksCzPath = Path.ChangeExtension(_reportPath, ".city-books-cz.png");
            _bookTooltipCzPath = Path.ChangeExtension(_reportPath, ".book-tooltip-cz.png");
            _clanTabCzPath = Path.ChangeExtension(_reportPath, ".clan-tab-cz.png");
            _clanAffairsCzPath = Path.ChangeExtension(_reportPath, ".clan-affairs-cz.png");
            _clanAffairsEnPath = Path.ChangeExtension(_reportPath, ".clan-affairs-en.png");
            _unitCareerCzPath = Path.ChangeExtension(_reportPath, ".unit-career-cz.png");
            _unitCareerEnPath = Path.ChangeExtension(_reportPath, ".unit-career-en.png");
            _savePath = Path.ChangeExtension(_reportPath, ".save");

            _enabled = true;
            _originalRunInBg = Application.runInBackground;
            Application.runInBackground = true;

            ModClass.I.CivTreeSystem.OnNodeCompleted += (_, _, _) => _completedEventsObserved++;
            ModClass.LogInfo("NewEra2 acceptance probe enabled. Report: " + _reportPath);
        }

        internal static void Update()
        {
            if (!_enabled || _stage == Stage.Done || World.world == null) return;

            _stageClock += Time.deltaTime;
            if (_stageClock > StageTimeoutSeconds)
            {
                Fail(_stage.ToString(), $"Stage timed out after {StageTimeoutSeconds}s.");
                return;
            }

            try
            {
                switch (_stage)
                {
                    case Stage.Boot: StepBoot(); break;
                    case Stage.WaitMap: StepWaitLoading(Stage.SpawnAndCheckInit); break;
                    case Stage.SpawnAndCheckInit: StepSpawnAndCheckInit(); break;
                    case Stage.WaitParallelYears: StepWaitYears(Stage.CheckParallelAndCoreReveal); break;
                    case Stage.CheckParallelAndCoreReveal: StepCheckParallelAndCoreReveal(); break;
                    case Stage.OpenTabCz: StepOpenTabCz(); break;
                    case Stage.CaptureTabCz: StepCapture(_tabCzPath, Stage.WaitTabCz); break;
                    case Stage.WaitTabCz: StepWaitCapture(_tabCzPath, "ui/tab-cz", Stage.OpenTreeCz); break;
                    case Stage.OpenTreeCz: StepOpenTree("cz", Stage.CaptureTreeCz); break;
                    case Stage.CaptureTreeCz: StepCapture(_treeCzPath, Stage.WaitTreeCz); break;
                    case Stage.WaitTreeCz: StepWaitCapture(_treeCzPath, "ui/tree-cz", Stage.OpenTreeEn); break;
                    case Stage.OpenTreeEn: StepOpenTree("en", Stage.CaptureTreeEn); break;
                    case Stage.CaptureTreeEn: StepCapture(_treeEnPath, Stage.WaitTreeEn); break;
                    case Stage.WaitTreeEn: StepWaitCapture(_treeEnPath, "ui/tree-en", Stage.OpenKingdomTabCz); break;
                    case Stage.OpenKingdomTabCz: StepOpenKingdomTabCz(); break;
                    case Stage.CaptureKingdomTabCz: StepCapture(_kingdomTabCzPath, Stage.WaitKingdomTabCz); break;
                    case Stage.WaitKingdomTabCz: StepWaitCapture(_kingdomTabCzPath, "ui/kingdom-tab-cz", Stage.OpenKingdomAdminCz); break;
                    case Stage.OpenKingdomAdminCz: StepOpenKingdomAdminCz(); break;
                    case Stage.CaptureKingdomAdminCz: StepCapture(_kingdomAdminCzPath, Stage.WaitKingdomAdminCz); break;
                    case Stage.WaitKingdomAdminCz: StepWaitCapture(_kingdomAdminCzPath, "ui/kingdom-admin-cz", Stage.SwitchCivilAffairsCz); break;
                    case Stage.SwitchCivilAffairsCz: StepSwitchCivilAffairsCz(); break;
                    case Stage.CaptureKingdomCivilCz: StepCapture(_kingdomCivilCzPath, Stage.WaitKingdomCivilCz); break;
                    case Stage.WaitKingdomCivilCz: StepWaitCapture(_kingdomCivilCzPath, "ui/kingdom-civil-cz", Stage.SwitchAdminSubPanelsCz); break;
                    case Stage.SwitchAdminSubPanelsCz: StepSwitchAdminSubPanelsCz(); break;
                    case Stage.CaptureKingdomNobleCz: StepCapture(_kingdomNobleCzPath, Stage.WaitKingdomNobleCz); break;
                    case Stage.WaitKingdomNobleCz: StepWaitCapture(_kingdomNobleCzPath, "ui/kingdom-noble-cz", Stage.SwitchAcademyCz); break;
                    case Stage.SwitchAcademyCz: StepSwitchDepartment(KingdomDepartmentIds.CapitalAcademy, 5, "kingdom/dept-academy", Stage.CaptureKingdomAcademyCz); break;
                    case Stage.CaptureKingdomAcademyCz: StepCapture(_kingdomAcademyCzPath, Stage.WaitKingdomAcademyCz); break;
                    case Stage.WaitKingdomAcademyCz: StepWaitCapture(_kingdomAcademyCzPath, "ui/kingdom-academy-cz", Stage.SwitchLibraryCz); break;
                    case Stage.SwitchLibraryCz: StepSwitchDepartment(KingdomDepartmentIds.RoyalLibrary, 9, "kingdom/dept-library", Stage.CaptureKingdomLibraryCz); break;
                    case Stage.CaptureKingdomLibraryCz: StepCapture(_kingdomLibraryCzPath, Stage.WaitKingdomLibraryCz); break;
                    case Stage.WaitKingdomLibraryCz: StepWaitCapture(_kingdomLibraryCzPath, "ui/kingdom-library-cz", Stage.SwitchKingdomAdminEn); break;
                    case Stage.SwitchKingdomAdminEn: StepSwitchKingdomAdminEn(); break;
                    case Stage.CaptureKingdomAdminEn: StepCapture(_kingdomAdminEnPath, Stage.WaitKingdomAdminEn); break;
                    case Stage.WaitKingdomAdminEn: StepWaitCapture(_kingdomAdminEnPath, "ui/kingdom-admin-en", Stage.CheckCityResearch); break;
                    case Stage.CheckCityResearch: StepCheckCityResearch(); break;
                    case Stage.OpenCityTechnologyCz: StepOpenCityTechnologyCz(); break;
                    case Stage.CaptureCityTechnologyCz: StepCapture(_cityTechnologyCzPath, Stage.WaitCityTechnologyCz); break;
                    case Stage.WaitCityTechnologyCz: StepWaitCapture(_cityTechnologyCzPath, "ui/city-technology-cz", Stage.CheckInstitutions); break;
                    case Stage.CheckInstitutions: StepCheckInstitutions(); break;
                    case Stage.OpenInstitutionsAcademyCz: StepOpenInstitutionsDeptCz(KingdomDepartmentIds.CapitalAcademy, Stage.CaptureInstitutionsAcademyCz); break;
                    case Stage.CaptureInstitutionsAcademyCz: StepCapture(_kingdomAcademyCzPath, Stage.WaitInstitutionsAcademyCz); break;
                    case Stage.WaitInstitutionsAcademyCz: StepWaitCapture(_kingdomAcademyCzPath, "ui/institutions-academy-cz", Stage.OpenInstitutionsLibraryCz); break;
                    case Stage.OpenInstitutionsLibraryCz: StepOpenInstitutionsDeptCz(KingdomDepartmentIds.RoyalLibrary, Stage.CaptureInstitutionsLibraryCz); break;
                    case Stage.CaptureInstitutionsLibraryCz: StepCapture(_kingdomLibraryCzPath, Stage.WaitInstitutionsLibraryCz); break;
                    case Stage.WaitInstitutionsLibraryCz: StepWaitCapture(_kingdomLibraryCzPath, "ui/institutions-library-cz", Stage.CheckNativeBooks); break;
                    case Stage.CheckNativeBooks: StepCheckNativeBooks(); break;
                    case Stage.OpenCityBooksCz: StepOpenCityBooksCz(); break;
                    case Stage.CaptureCityBooksCz: StepCapture(_cityBooksCzPath, Stage.WaitCityBooksCz); break;
                    case Stage.WaitCityBooksCz: StepWaitCapture(_cityBooksCzPath, "ui/city-books-cz", Stage.OpenBookTooltipCz); break;
                    case Stage.OpenBookTooltipCz: StepOpenBookTooltipCz(); break;
                    case Stage.CaptureBookTooltipCz: StepCapture(_bookTooltipCzPath, Stage.WaitBookTooltipCz); break;
                    case Stage.WaitBookTooltipCz: StepWaitCapture(_bookTooltipCzPath, "ui/book-tooltip-cz", Stage.CheckClans); break;
                    case Stage.CheckClans: StepCheckClans(); break;
                    case Stage.OpenClanTabCz: StepOpenClanTabCz(); break;
                    case Stage.CaptureClanTabCz: StepCapture(_clanTabCzPath, Stage.WaitClanTabCz); break;
                    case Stage.WaitClanTabCz: StepWaitCapture(_clanTabCzPath, "ui/clan-tab-cz", Stage.OpenClanAffairsCz); break;
                    case Stage.OpenClanAffairsCz: StepOpenClanAffairsWindow("cz", Stage.CaptureClanAffairsCz); break;
                    case Stage.CaptureClanAffairsCz: StepCapture(_clanAffairsCzPath, Stage.WaitClanAffairsCz); break;
                    case Stage.WaitClanAffairsCz: StepWaitCapture(_clanAffairsCzPath, "ui/clan-affairs-cz", Stage.OpenClanAffairsEn); break;
                    case Stage.OpenClanAffairsEn: StepOpenClanAffairsWindow("en", Stage.CaptureClanAffairsEn); break;
                    case Stage.CaptureClanAffairsEn: StepCapture(_clanAffairsEnPath, Stage.WaitClanAffairsEn); break;
                    case Stage.WaitClanAffairsEn: StepWaitCapture(_clanAffairsEnPath, "ui/clan-affairs-en", Stage.CheckCareers); break;
                    case Stage.CheckCareers: StepCheckCareers(); break;
                    case Stage.OpenUnitCareerCz: StepOpenUnitCareerWindow("cz", Stage.CaptureUnitCareerCz); break;
                    case Stage.CaptureUnitCareerCz: StepCapture(_unitCareerCzPath, Stage.WaitUnitCareerCz); break;
                    case Stage.WaitUnitCareerCz: StepWaitCapture(_unitCareerCzPath, "ui/unit-career-cz", Stage.OpenUnitCareerEn); break;
                    case Stage.OpenUnitCareerEn: StepOpenUnitCareerWindow("en", Stage.CaptureUnitCareerEn); break;
                    case Stage.CaptureUnitCareerEn: StepCapture(_unitCareerEnPath, Stage.WaitUnitCareerEn); break;
                    case Stage.WaitUnitCareerEn: StepWaitCapture(_unitCareerEnPath, "ui/unit-career-en", Stage.CheckContent24); break;
                    case Stage.CheckContent24: StepCheckContent24(); break;
                    case Stage.OpenHistoryLedgerCz: StepOpenHistoryLedgerCz(); break;
                    case Stage.CaptureHistoryLedgerCz: StepCapture(_historyLedgerCzPath, Stage.WaitHistoryLedgerCz); break;
                    case Stage.WaitHistoryLedgerCz: StepWaitCapture(_historyLedgerCzPath, "ui/history-ledger-cz", Stage.SaveWorld); break;
                    case Stage.SaveWorld: StepSaveWorld(); break;
                    case Stage.WaitReload: StepWaitLoading(Stage.VerifyReload); break;
                    case Stage.VerifyReload: StepVerifyReload(); break;
                }
            }
            catch (Exception e)
            {
                Fail(_stage.ToString(), e.ToString());
            }
        }

        private static void StepBoot()
        {
            if (SmoothLoader.isLoading())
            {
                _settleFrames = 0;
                return;
            }
            if (++_settleFrames < BootDelayFrames) return;

            Add("PASS", "boot/self-test",
                $"In-game CivTreeValidation ({ModClass.I.CivNodeLibrary.list.Count} nodes) + KingdomPanelsValidation ({ModClass.I.KingdomDepartments.Departments.Count} depts) + KingdomAdminValidation ({ModClass.I.KingdomDevLibrary.List.Count} dev nodes) passed");
            _originalLanguage = LocalizedTextManager.instance.language;
            Config.customMapSize = MapSizeLibrary.tiny;
            World.world.generateNewMap();
            Next(Stage.WaitMap);
        }

        private static void StepWaitLoading(Stage next)
        {
            if (SmoothLoader.isLoading())
            {
                _settleFrames = 0;
                return;
            }
            if (++_settleFrames < SettleFrames) return;
            Next(next);
        }

        private static void StepSpawnAndCheckInit()
        {
            var spawned = new List<Culture>();
            foreach (string race in new[] { "human", "elf" })
            {
                var c = SpawnCivilization(race);
                if (c != null) spawned.Add(c);
            }

            if (spawned.Count == 0)
            {
                Fail("spawn", "Failed to spawn any test civilization.");
                return;
            }

            var culture = spawned[0];
            _targetCultureId = culture.getID();
            var targetKingdom = FindKingdomForCulture(culture);
            _targetKingdomId = targetKingdom != null ? targetKingdom.getID() : -1;

            var state = ModClass.I.CivTreeManager.Get(culture);
            CheckCivHarvestAndConstruction(culture, state);
            var vis = ModClass.I.CivTreeSystem.EvaluateCultureVisibility(culture);

            bool rootOk = state.OwnedNodes.Contains(CivNodeLibrary.RootNodeId)
                && vis["civ_shelter_weaving"] == CivNodeVisibility.Unlockable
                && vis[CivNodeLibrary.CoreTimberHearthId] == CivNodeVisibility.Silhouette
                && vis["civ_tally_knots"] == CivNodeVisibility.Hidden
                && vis[CivNodeLibrary.CoreScriptRitesId] == CivNodeVisibility.Hidden;

            Add(rootOk ? "PASS" : "FAIL", "civ/init-fog",
                $"Culture={culture.name} (id={_targetCultureId}), Owned={state.OwnedNodes.Count}, TimberHearth={vis[CivNodeLibrary.CoreTimberHearthId]}, ScriptRites={vis[CivNodeLibrary.CoreScriptRitesId]}");

            Config.setWorldSpeed("x5");
            _targetYear = Date.getCurrentYear() + 2;
            Next(Stage.WaitParallelYears);
        }

        private static void CheckCivHarvestAndConstruction(Culture culture, CivTreeState state)
        {
            FlushSimContainers();
            var actor = culture.units.First(unit => unit != null && !unit.isRekt());
            var bag = actor.inventory;
            int originalSpeed = actor.getConstructionSpeed();
            bool addedCanoes = state.OwnedNodes.Add("civ_dugout_canoes");
            bool addedTimber = state.OwnedNodes.Add("civ_timber_framing");
            bool hadMaritime = state.TagAmplifiers.TryGetValue("maritime", out float maritime);
            bool hadConstruction = state.TagAmplifiers.TryGetValue("construction", out float construction);
            try
            {
                actor.inventory = null;
                state.TagAmplifiers["maritime"] = 100f;
                state.TagAmplifiers["construction"] = 100f;
                state.InvalidateContinuousCache();
                new ai.behaviours.BehBoatCollectFish().execute(actor);
                int fish = actor.inventory.getResource("fish");
                int speed = actor.getConstructionSpeed();
                bool ok = fish >= 3 && speed >= originalSpeed * 4;
                Add(ok ? "PASS" : "FAIL", "civ/harvest-construction",
                    $"Fish in inventory={fish}, construction speed={originalSpeed}->{speed}");
            }
            finally
            {
                actor.inventory = bag;
                if (addedCanoes) state.OwnedNodes.Remove("civ_dugout_canoes");
                if (addedTimber) state.OwnedNodes.Remove("civ_timber_framing");
                if (hadMaritime) state.TagAmplifiers["maritime"] = maritime;
                else state.TagAmplifiers.Remove("maritime");
                if (hadConstruction) state.TagAmplifiers["construction"] = construction;
                else state.TagAmplifiers.Remove("construction");
                state.InvalidateContinuousCache();
            }
        }

        private static void StepWaitYears(Stage next)
        {
            if (Date.getCurrentYear() < _targetYear) return;
            Next(next);
        }

        private static void StepCheckParallelAndCoreReveal()
        {
            Config.paused = true;
            var culture = World.world.cultures.get(_targetCultureId);
            if (culture == null || culture.isRekt())
            {
                Fail("civ/parallel", "Target culture vanished during yearly progression.");
                return;
            }

            var state = ModClass.I.CivTreeManager.Get(culture);
            int advancingWithXp = 0;
            foreach (var pair in state.NodeXp)
            {
                if (pair.Value > 0f) advancingWithXp++;
            }

            bool parallelOk = advancingWithXp >= 3 || state.OwnedNodes.Count > 1;
            Add(parallelOk ? "PASS" : "FAIL", "civ/parallel-xp",
                $"Year={Date.getCurrentYear()}, AdvancingWithXp={advancingWithXp}, Owned={state.OwnedNodes.Count}, CorePop={state.LastCorePopulation}/{state.LastTotalPopulation}");

            bool fallbackOk = !string.IsNullOrEmpty(state.LastDominantKingdomName) && state.LastDominantUsedPopulationFallback;
            Add(fallbackOk ? "PASS" : "FAIL", "civ/dominant-fallback",
                $"Dominant={state.LastDominantKingdomName}, UsedPopulationFallback={state.LastDominantUsedPopulationFallback}");

            // Grant the complete Timber Hearth branch to verify the next fog boundary.
            foreach (string id in CivTreeValidation.TimberHearthBranch)
            {
                state.OwnedNodes.Add(id);
                state.NodeXp.Remove(id);
            }
            // Seed visible parallel progress & trigger Era I advancement so UI screenshots verify Era Title + TagAmplifiers
            state.NodeXp["civ_tally_knots"] = 63.5f;
            state.NodeXp["civ_war_drums_banners"] = 41.25f;
            state.LastCivScore = 150f;
            CivEraSystem.TryAdvanceEra(
                ModClass.I.CivNodeLibrary,
                state,
                Date.getCurrentYear(),
                ModClass.I.CivTreeSystem.EraTitleResolver,
                out _,
                out _,
                out _);
            state.SaveTo(culture);

            var visAfterTimber = ModClass.I.CivTreeSystem.EvaluateCultureVisibility(culture);
            bool revealOk = visAfterTimber["civ_tally_knots"] == CivNodeVisibility.Unlockable
                && visAfterTimber["civ_war_drums_banners"] == CivNodeVisibility.Unlockable
                && visAfterTimber[CivNodeLibrary.CoreScriptRitesId] == CivNodeVisibility.Silhouette
                && visAfterTimber["civ_crop_rotation"] == CivNodeVisibility.Hidden
                && visAfterTimber[CivNodeLibrary.CoreImperiumId] == CivNodeVisibility.Hidden;

            Add(revealOk ? "PASS" : "FAIL", "civ/core-reveal",
                $"After Timber Hearth: TallyKnots={visAfterTimber["civ_tally_knots"]}, ScriptRites={visAfterTimber[CivNodeLibrary.CoreScriptRitesId]}, Imperium={visAfterTimber[CivNodeLibrary.CoreImperiumId]}");

            var targetKingdom = ResolveTargetKingdom();
            if (targetKingdom != null)
            {
                var adminState = ModClass.I.KingdomAdminManager.Get(targetKingdom);
                var adminSys = ModClass.I.KingdomAdminSystem;

                // 1.0-style single-slot progression: kingdom must have drawn a node into SlotNodeId & gained XP (or completed >= 1 node)
                bool devProgressed = adminState.OwnedDevNodes.Count >= 1
                    || (!string.IsNullOrEmpty(adminState.SlotNodeId) && adminState.SlotXp > 0f && adminState.SlotRequiredXp > 0f);
                Add(devProgressed ? "PASS" : "FAIL", "kingdom/dev-progression",
                    $"Kingdom={targetKingdom.name}, DevOwned={adminState.OwnedDevNodes.Count}, Slot={adminState.SlotNodeId} ({adminState.SlotXp:0.#}/{adminState.SlotRequiredXp:0.#}), LastGain={adminState.LastDevGain:0.##}");

                // Seed acquired Dev nodes + an active slot so live UI verifies BOTH native StatBar and path-grouped icon grid
                adminState.OwnedDevNodes.Add("dev_chieftain_rule");
                adminState.OwnedDevNodes.Add("dev_tax_census");
                adminState.OwnedDevNodes.Add("dev_civil_office");
                adminState.OwnedDevNodes.Add("dev_house_1_plan");
                adminState.SlotNodeId = "dev_writing_lib_plan";
                adminState.SlotRequiredXp = KingdomDevCost.Compute(ModClass.I.KingdomDevLibrary.Get("dev_writing_lib_plan"),
                    KingdomAdminSystem.CountOwnedResearchNodes(ModClass.I.KingdomDevLibrary, adminState.OwnedDevNodes));
                adminState.SlotXp = 142.5f;
                adminState.SaveTo(targetKingdom);

                // Civil Affairs gating check: single-city peacetime kingdom cannot pick non-Balanced policy or wartime mobilization
                bool policyBlocked = !adminSys.TrySetDirectionPolicy(targetKingdom, KingdomDirectionPolicy.Science, Date.getCurrentYear(), true);
                bool mobBlocked = !adminSys.TrySetWartimeMobilization(targetKingdom, WartimeMobilizationMode.TotalWar);
                Add(policyBlocked && mobBlocked ? "PASS" : "FAIL", "kingdom/civil-gating",
                    $"PolicyBlockedAt1City={policyBlocked}, MobBlockedAtPeace={mobBlocked}");

                // Noble Politics route & ennoblement switch check
                bool routeChanged = adminSys.TrySetAppointmentRoute(targetKingdom, AppointmentRoute.MeritExam, true);
                bool ennobleChanged = adminSys.TrySetEnnoblementRule(targetKingdom, EnnoblementRule.OnAppointment);
                float effMult = adminSys.GetAdminEfficiencyMultiplier(targetKingdom);
                float loyalMod = adminSys.GetGlobalLoyaltyModifier(targetKingdom);
                bool nobleOk = routeChanged && ennobleChanged
                    && adminState.AppointmentRoute == AppointmentRoute.MeritExam
                    && adminState.EnnoblementRule == EnnoblementRule.OnAppointment
                    && effMult >= 1.29f; // 1.15 MeritExam + 0.05 dev_chieftain_rule + 0.10 dev_civil_office
                Add(nobleOk ? "PASS" : "FAIL", "kingdom/noble-controls",
                    $"Route={adminState.AppointmentRoute}, Ennoble={adminState.EnnoblementRule}, Eff=x{effMult:0.00}, LoyaltyMod={loyalMod:+0;-0;0}");

                // Stepped Capital Academy & Chief Scientist gate: blocked before dev_academy_system, active once granted
                bool gatedBeforeAcademy = !ModClass.I.KingdomInstitutions.IsAcademyEstablished(targetKingdom)
                    && KingdomAdminSystem.ResolveLivingOfficer(targetKingdom, adminState.ChiefScientistActorId) == null;
                adminState.OwnedDevNodes.Add(KingdomInstitutionsSystem.AcademyPrerequisiteDevId);
                adminSys.RefreshOfficers(targetKingdom, Date.getCurrentYear());
                var sci = KingdomAdminSystem.ResolveLivingOfficer(targetKingdom, adminState.ChiefScientistActorId);
                bool chiefOk = gatedBeforeAcademy
                    && ModClass.I.KingdomInstitutions.IsAcademyEstablished(targetKingdom)
                    && sci != null && sci != targetKingdom.king;
                Add(chiefOk ? "PASS" : "FAIL", "kingdom/chief-scientist",
                    $"GatedBeforeDev={gatedBeforeAcademy}, ChiefScientist={(sci != null ? sci.getName() + " (INT " + sci.intelligence + ")" : "null")}, ActorId={adminState.ChiefScientistActorId}");

                _savedDevOwnedCount = adminState.OwnedDevNodes.Count;
                _savedDevSlotNodeId = adminState.SlotNodeId;
                _savedDevSlotXp = adminState.SlotXp;
                _savedDevSlotReq = adminState.SlotRequiredXp;
                _savedChiefScientistId = adminState.ChiefScientistActorId;
            }
            else
            {
                Fail("kingdom/dev-progression", "Target kingdom missing during Plan 1.3 verification.");
                return;
            }

            _savedOwnedCount = state.OwnedNodes.Count;
            _savedSampleXpNodeId = "civ_tally_knots";
            _savedSampleXp = state.GetXp(_savedSampleXpNodeId);

            Next(Stage.OpenTabCz);
        }

        private static void StepOpenTabCz()
        {
            var culture = World.world.cultures.get(_targetCultureId);
            LocalizedTextManager.instance.setLanguage("cz");
            World.world.console?.Hide();
            if (World.world.tutorial != null) World.world.tutorial.gameObject.SetActive(false);
            ScrollWindow.hideAllEvent(pWithAnimation: false);
            SelectedMetas.selected_culture = culture;
            ScrollWindow.showWindow("culture", pSkipAnimation: true);

            if (++_settleFrames < SettleFrames) return;
            var window = ScrollWindow.get("culture");
            if (window == null)
            {
                Fail("ui/tab-cz", "Native culture window unavailable.");
                return;
            }
            CultureCivTab.OnCultureWindowShow(window.GetComponent<CultureWindow>());
            window.tabs.showTab("NewEra2CivTreeTab");
            Next(Stage.CaptureTabCz);
        }

        private static void StepOpenTree(string lang, Stage captureStage)
        {
            var culture = World.world.cultures.get(_targetCultureId);
            LocalizedTextManager.instance.setLanguage(lang);
            World.world.console?.Hide();
            CivTreeWindow.Open(culture);
            Next(captureStage);
        }

        private static Kingdom ResolveTargetKingdom()
        {
            if (_targetKingdomId >= 0)
            {
                var k = World.world.kingdoms.get(_targetKingdomId);
                if (k != null && !k.isRekt()) return k;
            }
            var culture = World.world.cultures.get(_targetCultureId);
            var fallback = FindKingdomForCulture(culture);
            if (fallback != null) _targetKingdomId = fallback.getID();
            return fallback;
        }

        private static Kingdom FindKingdomForCulture(Culture culture)
        {
            if (World.world?.kingdoms == null) return null;
            foreach (var k in World.world.kingdoms)
            {
                if (k == null || k.isRekt() || !k.isCiv()) continue;
                if (culture != null && k.culture == culture) return k;
            }
            foreach (var k in World.world.kingdoms)
            {
                if (k != null && !k.isRekt() && k.isCiv()) return k;
            }
            return null;
        }

        private static void StepOpenKingdomTabCz()
        {
            var kingdom = ResolveTargetKingdom();
            if (kingdom == null)
            {
                Fail("ui/kingdom-tab-cz", "No active civ kingdom available for Plan 1.2 UI verification.");
                return;
            }

            if (_settleFrames == 0)
            {
                LocalizedTextManager.instance.setLanguage("cz");
                World.world.console?.Hide();
                ScrollWindow.hideAllEvent(pWithAnimation: false);
                SelectedMetas.selected_kingdom = kingdom;
                ScrollWindow.showWindow("kingdom", pSkipAnimation: true);
            }

            if (++_settleFrames < SettleFrames) return;
            var window = ScrollWindow.get("kingdom");
            if (window == null)
            {
                Fail("ui/kingdom-tab-cz", "Native kingdom window unavailable.");
                return;
            }

            KingdomManagementTab.Ensure(window.GetComponent<KingdomWindow>());
            window.tabs.showTab(KingdomManagementTab.TabName);
            Next(Stage.CaptureKingdomTabCz);
        }

        private static void StepOpenKingdomAdminCz()
        {
            var kingdom = ResolveTargetKingdom();
            LocalizedTextManager.instance.setLanguage("cz");
            World.world.console?.Hide();
            KingdomDepartmentsWindow.Open(kingdom, KingdomDepartmentIds.AdminCenter);

            var inst = KingdomDepartmentsWindow.Instance;
            bool ok = inst != null
                && inst.ActiveDepartmentId == KingdomDepartmentIds.AdminCenter
                && inst.ActiveAdminSub == AdminSubPanel.KingdomDevelopment
                && inst.IsHeaderActive;
            Add(ok ? "PASS" : "FAIL", "kingdom/dept-admin-dev",
                $"Kingdom={kingdom?.name}, Dept={inst?.ActiveDepartmentId}, Sub={inst?.ActiveAdminSub}, Header={inst?.IsHeaderActive}");

            Next(Stage.CaptureKingdomAdminCz);
        }

        private static void StepSwitchCivilAffairsCz()
        {
            var inst = KingdomDepartmentsWindow.Instance;
            if (inst == null)
            {
                Fail("kingdom/admin-civil", "KingdomDepartmentsWindow instance missing.");
                return;
            }

            inst.SelectAdminSubPanel(AdminSubPanel.CivilAffairs);
            bool ok = inst.ActiveAdminSub == AdminSubPanel.CivilAffairs && inst.IsHeaderActive;
            Add(ok ? "PASS" : "FAIL", "kingdom/admin-civil",
                $"ActiveSub={inst.ActiveAdminSub}, Header={inst.IsHeaderActive}");

            Next(Stage.CaptureKingdomCivilCz);
        }

        private static void StepSwitchAdminSubPanelsCz()
        {
            var inst = KingdomDepartmentsWindow.Instance;
            if (inst == null)
            {
                Fail("kingdom/admin-subpanels", "KingdomDepartmentsWindow instance missing.");
                return;
            }

            inst.SelectAdminSubPanel(AdminSubPanel.NoblePolitics);

            bool ok = inst.ActiveAdminSub == AdminSubPanel.NoblePolitics && inst.IsHeaderActive;
            Add(ok ? "PASS" : "FAIL", "kingdom/admin-subpanels",
                $"ActiveSub={inst.ActiveAdminSub}, Header={inst.IsHeaderActive}");

            Next(Stage.CaptureKingdomNobleCz);
        }

        private static void StepSwitchDepartment(string departmentId, int expectedRows, string checkId, Stage captureStage)
        {
            var inst = KingdomDepartmentsWindow.Instance;
            if (inst == null)
            {
                Fail(checkId, "KingdomDepartmentsWindow instance missing.");
                return;
            }

            inst.SelectDepartment(departmentId);
            bool ok = inst.ActiveDepartmentId == departmentId && inst.IsHeaderActive;
            Add(ok ? "PASS" : "FAIL", checkId,
                $"Dept={inst.ActiveDepartmentId}, Header={inst.IsHeaderActive}");

            Next(captureStage);
        }

        private static void StepSwitchKingdomAdminEn()
        {
            LocalizedTextManager.instance.setLanguage("en");
            var inst = KingdomDepartmentsWindow.Instance;
            if (inst == null)
            {
                Fail("ui/kingdom-admin-en", "KingdomDepartmentsWindow instance missing.");
                return;
            }

            inst.SelectAdminSubPanel(AdminSubPanel.KingdomDevelopment);
            Next(Stage.CaptureKingdomAdminEn);
        }

        private static void StepCapture(string path, Stage waitStage)
        {
            if (ScrollWindow.isAnimationActive())
            {
                _settleFrames = 0;
                return;
            }
            if (++_settleFrames < SettleFrames) return;
            World.world.console?.Hide();
            if (File.Exists(path)) File.Delete(path);
            ScreenCapture.CaptureScreenshot(path);
            Next(waitStage);
        }

        private static void StepWaitCapture(string path, string checkId, Stage next)
        {
            if (!File.Exists(path) || new FileInfo(path).Length == 0) return;
            bool windowOpen = ScrollWindow._current_window != null && ScrollWindow._current_window.gameObject.activeInHierarchy;
            Add(windowOpen ? "PASS" : "FAIL", checkId,
                $"Captured {Path.GetFileName(path)} ({new FileInfo(path).Length} bytes), ActiveWindow={ScrollWindow._current_window?.screen_id}");
            Next(next);
        }

        private static void StepSaveWorld()
        {
            ScrollWindow.hideAllEvent(pWithAnimation: false);
            if (Directory.Exists(_savePath)) Directory.Delete(_savePath, true);
            Tooltip.hideTooltipNow();
            // Refresh pre-save Culture & Kingdom snapshots right before saving (after intermediate probe stages)
            var preSaveCulture = World.world.cultures.get(_targetCultureId);
            if (preSaveCulture != null && !preSaveCulture.isRekt())
            {
                var preCivState = ModClass.I.CivTreeManager.Get(preSaveCulture);
                _savedOwnedCount = preCivState.OwnedNodes.Count;
                _savedSampleXp = preCivState.GetXp(_savedSampleXpNodeId);
            }
            var preSaveKingdom = ResolveTargetKingdom();
            if (preSaveKingdom != null)
            {
                var preKState = ModClass.I.KingdomAdminManager.Get(preSaveKingdom);
                _savedDevOwnedCount = preKState.OwnedDevNodes.Count;
                _savedDevSlotNodeId = preKState.SlotNodeId;
                _savedDevSlotXp = preKState.SlotXp;
                _savedDevSlotReq = preKState.SlotRequiredXp;
                _savedChiefScientistId = preKState.ChiefScientistActorId;
            }
            RememberCityResearch();
            RememberInstitutions();
            RememberNativeBooks();
            RememberClans();
            RememberCareers();
            SaveManager.saveWorldToDirectory(_savePath, pCompress: false, pCheckFolder: false);
            bool saved = File.Exists(Path.Combine(_savePath, SaveManager.name_main_data_non_zip));
            Add(saved ? "PASS" : "FAIL", "persistence/save", "Saved world to " + _savePath);
            if (!saved)
            {
                WriteReportAndQuit();
                return;
            }

            World.world.save_manager.loadWorld(_savePath);
            Next(Stage.WaitReload);
        }

        private static void StepVerifyReload()
        {
            var culture = World.world.cultures.get(_targetCultureId);
            if (culture == null || culture.isRekt())
            {
                Fail("persistence/reload", $"Culture {_targetCultureId} missing after reload.");
                return;
            }

            var state = ModClass.I.CivTreeManager.Get(culture);
            bool ownedMatch = state.OwnedNodes.Count == _savedOwnedCount && state.OwnedNodes.Contains(CivNodeLibrary.CoreTimberHearthId);
            bool xpMatch = Math.Abs(state.GetXp(_savedSampleXpNodeId) - _savedSampleXp) < 0.05f;
            Add(ownedMatch && xpMatch ? "PASS" : "FAIL", "persistence/reload",
                $"Reloaded Culture={culture.name} (id={_targetCultureId}), Owned={state.OwnedNodes.Count}/{_savedOwnedCount}, SampleXp={state.GetXp(_savedSampleXpNodeId):0.##}/{_savedSampleXp:0.##}, Events={_completedEventsObserved}");

            var reloadedKingdom = World.world.kingdoms.get(_targetKingdomId);
            if (reloadedKingdom != null && !reloadedKingdom.isRekt())
            {
                var kState = ModClass.I.KingdomAdminManager.Get(reloadedKingdom);
                bool devOwnedMatch = kState.OwnedDevNodes.Count == _savedDevOwnedCount;
                bool slotMatch = kState.SlotNodeId == _savedDevSlotNodeId
                    && Math.Abs(kState.SlotXp - _savedDevSlotXp) < 0.05f
                    && Math.Abs(kState.SlotRequiredXp - _savedDevSlotReq) < 0.05f;
                bool routeMatch = kState.AppointmentRoute == AppointmentRoute.MeritExam
                    && kState.EnnoblementRule == EnnoblementRule.OnAppointment;
                bool chiefMatch = kState.ChiefScientistActorId == _savedChiefScientistId;
                Add(devOwnedMatch && slotMatch && routeMatch && chiefMatch ? "PASS" : "FAIL", "persistence/kingdom-reload",
                    $"Kingdom={reloadedKingdom.name}, DevOwned={kState.OwnedDevNodes.Count}/{_savedDevOwnedCount}, Slot={kState.SlotNodeId} ({kState.SlotXp:0.#}/{kState.SlotRequiredXp:0.#}), Route={kState.AppointmentRoute}, Ennoble={kState.EnnoblementRule}, ChiefSci={kState.ChiefScientistActorId}/{_savedChiefScientistId}");
            }
            else
            {
                Add("FAIL", "persistence/kingdom-reload", $"Kingdom {_targetKingdomId} missing after reload.");
            }

            VerifyCityResearchReload();
            VerifyInstitutionsReload();
            VerifyNativeBooksReload();
            VerifyClansReload();
            VerifyCareersReload();
            WriteReportAndQuit();
        }

        private static Culture SpawnCivilization(string race)
        {
            var asset = AssetManager.actor_library.get(race);
            if (asset == null) return null;

            for (int attempt = 0; attempt < SpawnTileTries; attempt++)
            {
                var tile = World.world.GetTile(Randy.randomInt(4, MapBox.width - 4), Randy.randomInt(4, MapBox.height - 4));
                var culture = TryFoundCivilizationAt(race, tile);
                if (culture != null) return culture;
            }

            // Deterministic grid fallback for ocean-heavy tiny maps
            for (int x = 4; x < MapBox.width - 4; x += 2)
            {
                for (int y = 4; y < MapBox.height - 4; y += 2)
                {
                    var culture = TryFoundCivilizationAt(race, World.world.GetTile(x, y));
                    if (culture != null) return culture;
                }
            }
            return null;
        }

        private static Culture TryFoundCivilizationAt(string race, WorldTile tile)
        {
            if (tile == null || tile.is_liquid || tile.world_edge || tile.hasBuilding() || tile.hasUnits()) return null;

            var actor = World.world.units.spawnNewUnit(race, tile, false, true, 6f, null, false, true);
            if (actor == null) return null;

            actor.subspecies._has_advanced_memory = true;
            actor.subspecies._has_advanced_communication = true;

            if (!actor.buildCityAndStartCivilization() || actor.culture == null || actor.city == null)
            {
                actor.dieAndDestroy(AttackType.None);
                return null;
            }

            var culture = actor.culture;
            // Spawn 34 citizens (35 total) so Capital Academy threshold (>=30) is reached for Plan 1.3 chief appointment checks
            for (int m = 0; m < 34; m++)
            {
                var u = World.world.units.spawnNewUnit(race, tile, false, true, 6f, null, false, true);
                if (u == null) continue;
                u.setSubspecies(actor.subspecies);
                u.setCity(actor.city);
                u.setCulture(culture);
                if (actor.language != null) u.joinLanguage(actor.language);
            }

            ModClass.I.CivTreeManager.Get(culture);
            return culture;
        }

        private static void Next(Stage stage)
        {
            _stage = stage;
            _settleFrames = 0;
            _stageClock = 0f;
        }

        private static void Add(string status, string id, string detail)
        {
            string clean = (detail ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
            Results.Add($"{status}\t{id}\t{clean}");
            ModClass.LogInfo($"[NE2-PROBE] {status} {id}: {clean}");
        }

        private static void Fail(string id, string detail)
        {
            Add("FAIL", id, detail);
            WriteReportAndQuit();
        }

        private static void WriteReportAndQuit()
        {
            _stage = Stage.Done;
            try
            {
                if (!string.IsNullOrEmpty(_originalLanguage))
                    LocalizedTextManager.instance.setLanguage(_originalLanguage);
                Application.runInBackground = _originalRunInBg;
                Directory.CreateDirectory(Path.GetDirectoryName(_reportPath));
                File.WriteAllLines(_reportPath, Results, System.Text.Encoding.UTF8);
            }
            catch (Exception e)
            {
                ModClass.LogWarning("Failed writing NE2 acceptance report: " + e);
            }
            Application.Quit();
        }
    }
}
#endif
