#if NE2_TESTS
using System;
using System.Linq;
using NewEra2.Clans;
using NewEra2.KingdomManagement;
using NewEra2.UI;
using UnityEngine;

namespace NewEra2.Tests
{
    internal static partial class Ne2AcceptanceProbe
    {
        private static string _clanTabCzPath;
        private static string _clanAffairsCzPath;
        private static string _clanAffairsEnPath;

        private static long _targetClanId = -1L;
        private static int _savedClanSchoolLevel;
        private static int _savedClanHallLevel;
        private static int _savedClanMaxMembers;
        private static float _savedClanTreasury;
        private static string _savedClanFocusId = string.Empty;
        private static string _savedClanPriorityId = string.Empty;

        private static void StepCheckClans()
        {
            var kingdom = ResolveTargetKingdom();
            var capital = kingdom?.capital;
            var clanSys = ModClass.I?.ClanAffairsSystem;
            var adminSys = ModClass.I?.KingdomAdminSystem;
            if (kingdom == null || capital == null || capital.isRekt() || clanSys == null || adminSys == null)
            {
                Add("FAIL", "clans22/fixture", "Target kingdom, capital, or ClanAffairsSystem missing.");
                Next(Stage.SaveWorld);
                return;
            }

            var adminState = ModClass.I.KingdomAdminManager.Get(kingdom);
            var savedRoute = adminState.AppointmentRoute;
            bool savedRouteManual = adminState.ManualAppointmentLocked;
            var savedEnnoble = adminState.EnnoblementRule;
            bool savedEnnobleManual = adminState.ManualEnnoblementLocked;
            long savedDecKingId = adminState.LastDecisionKingId;
            long savedSciId = adminState.ChiefScientistActorId;
            int savedSciYr = adminState.ChiefScientistAppointedYear;
            long savedCulId = adminState.ChiefCulturalOfficerActorId;
            int savedCulYr = adminState.ChiefCulturalOfficerAppointedYear;

            try
            {
                int year = Date.getCurrentYear() + 50;
                CheckDivineDozenAndExpansion(capital, clanSys);
                CheckEnnoblementAndFamilyLinkage(kingdom, capital, adminSys, adminState, clanSys, year);
                CheckAffairsSchoolAndInfluence(kingdom, capital, adminState, clanSys, year + 20);
                CheckDepletionSuspendAndDowngrade(kingdom, capital, clanSys, year + 40);
                CheckUnitAutonomousDecisions(kingdom, capital, adminSys, adminState, clanSys, year + 60);
            }
            finally
            {
                adminState.AppointmentRoute = savedRoute;
                adminState.ManualAppointmentLocked = savedRouteManual;
                adminState.EnnoblementRule = savedEnnoble;
                adminState.ManualEnnoblementLocked = savedEnnobleManual;
                adminState.LastDecisionKingId = savedDecKingId;
                adminState.ChiefScientistActorId = savedSciId;
                adminState.ChiefScientistAppointedYear = savedSciYr;
                adminState.ChiefCulturalOfficerActorId = savedCulId;
                adminState.ChiefCulturalOfficerAppointedYear = savedCulYr;
                adminState.SaveTo(kingdom);
            }

            Next(Stage.OpenClanTabCz);
        }

        private static void CheckDivineDozenAndExpansion(City capital, ClanAffairsSystem clanSys)
        {
            var sampleFounder = SpawnAdultCommoner(capital, 12, 10, 10);
            var testClan = World.world.clans.newClan(sampleFounder, pAddDefaultTraits: true);
            testClan.addTrait("divine_dozen", pRemoveOpposites: true);
            FlushSimContainers();
            testClan.forceRecalcBaseStats();

            int baseMax = testClan.getMaxMembers();
            var state = clanSys.Manager.Get(testClan);
            var hallEntry = state.GetOrCreateAffair(ClanAffairLibrary.ClanHallId);
            hallEntry.Level = 2;
            hallEntry.SuspendedByDeficit = false;
            hallEntry.ManualPaused = false;
            state.SaveTo(testClan);
            testClan.forceRecalcBaseStats();

            int expandedMax = testClan.getMaxMembers();
            string maxText = testClan.getTextMaxMembers();

            bool ok = baseMax == ClanAffairsSystem.DivineDozenBaseLimit
                && expandedMax == ClanAffairsSystem.DivineDozenBaseLimit + 8
                && maxText.EndsWith("/" + expandedMax, StringComparison.Ordinal);

            Add(ok ? "PASS" : "FAIL", "clans22/divine-dozen-and-expansion",
                $"BaseMax={baseMax}, ExpandedMax={expandedMax}, Text={maxText}");
        }

        private static void CheckEnnoblementAndFamilyLinkage(
            Kingdom kingdom,
            City capital,
            KingdomAdminSystem adminSys,
            KingdomAdminState adminState,
            ClanAffairsSystem clanSys,
            int baseYear)
        {
            // 1. EnnoblementRule.None blocks new clan creation
            var officerNone = SpawnAdultCommoner(capital, 18, 12, 12);
            adminState.EnnoblementRule = EnnoblementRule.None;
            adminState.ChiefScientistActorId = officerNone.getID();
            adminState.ChiefScientistAppointedYear = baseYear;
            adminSys.RefreshOfficers(kingdom, baseYear);
            bool noneBlocked = !officerNone.hasClan();

            // 2. EnnoblementRule.OnAppointment immediately founds a new clan & sets chief
            var officerAppoint = SpawnAdultCommoner(capital, 19, 12, 12);
            adminState.EnnoblementRule = EnnoblementRule.OnAppointment;
            adminState.ChiefScientistActorId = officerAppoint.getID();
            adminState.ChiefScientistAppointedYear = baseYear + 1;
            adminSys.RefreshOfficers(kingdom, baseYear + 1);
            bool onAppointFounded = officerAppoint.hasClan() && officerAppoint.clan.getChief() == officerAppoint;

            // 3. EnnoblementRule.OnTenure waits 10 years AND adopts direct adult child who moved to a separate nuclear Family
            var officerTenure = SpawnAdultCommoner(capital, 20, 14, 14);
            var spouse = SpawnAdultCommoner(capital, 10, 10, 10);
            var separateFamilyChild = BabyMaker.makeBaby(officerTenure, spouse, ActorSex.None, false, 0, capital.getTile(), pAddToFamily: true);
            separateFamilyChild.data.age_overgrowth = 20;
            // Move child into their own separate nuclear Family (simulating marriage before parent's 10-year tenure completes)
            var childPartner = SpawnAdultCommoner(capital, 10, 10, 10);
            World.world.families.newFamily(separateFamilyChild, capital.getTile(), childPartner);
            separateFamilyChild.setClan(null);
            FlushSimContainers();

            adminState.EnnoblementRule = EnnoblementRule.OnTenure;
            adminState.ChiefScientistActorId = officerTenure.getID();
            adminState.ChiefScientistAppointedYear = baseYear + 2;
            adminSys.RefreshOfficers(kingdom, baseYear + 7); // +5 years (< 10)
            bool blockedBeforeTenure = !officerTenure.hasClan();

            adminSys.RefreshOfficers(kingdom, baseYear + 12); // +10 years (>= 10)
            bool foundedAtTenure = officerTenure.hasClan() && officerTenure.clan.getChief() == officerTenure;
            bool separateFamilyChildAdopted = foundedAtTenure && separateFamilyChild.clan == officerTenure.clan;

            // 4. Non-King / non-CityLeader Chief-founded clan member passes Clan to newborn via BabyHelper.checkGreatClan
            var commonerSpouse = SpawnAdultCommoner(capital, 10, 10, 10);
            commonerSpouse.setClan(null);
            var newborn = BabyMaker.makeBaby(officerAppoint, commonerSpouse, ActorSex.None, false, 0, capital.getTile(), pAddToFamily: true);
            bool newbornInheritedClan = !officerAppoint.isKing()
                && !officerAppoint.isCityLeader()
                && newborn != null
                && newborn.clan == officerAppoint.clan;

            bool ok = noneBlocked && onAppointFounded && blockedBeforeTenure && foundedAtTenure
                && separateFamilyChildAdopted && newbornInheritedClan;
            Add(ok ? "PASS" : "FAIL", "clans22/chief-ennoblement-and-family",
                $"NoneBlocked={noneBlocked}, OnAppoint={onAppointFounded}, TenureGate={blockedBeforeTenure}->{foundedAtTenure}, SeparateFamilyChild={separateFamilyChildAdopted}, NewbornInherited={newbornInheritedClan}");
        }

        private static void CheckAffairsSchoolAndInfluence(
            Kingdom kingdom,
            City capital,
            KingdomAdminState adminState,
            ClanAffairsSystem clanSys,
            int baseYear)
        {
            var founderHigh = SpawnAdultCommoner(capital, 13, 12, 12);
            var clanHigh = World.world.clans.newClan(founderHigh, pAddDefaultTraits: true);
            clanHigh.setChief(founderHigh);

            var founderLow = SpawnAdultCommoner(capital, 15, 12, 12);
            var clanLow = World.world.clans.newClan(founderLow, pAddDefaultTraits: true);
            clanLow.setChief(founderLow);

            // Spawn young student in clanHigh to verify Private School cultivation
            var student = SpawnAdultCommoner(capital, 8, 8, 8);
            student.setClan(clanHigh);
            FlushSimContainers();
            int expBefore = student.data.experience;
            float baseStatsBefore = student.data["intelligence"] + student.data["stewardship"] + student.data["diplomacy"] + student.data["warfare"];

            var highState = clanSys.Manager.Get(clanHigh);
            highState.Treasury = 420f;
            clanSys.TrySetPriorityAffair(clanHigh, ClanAffairLibrary.PrivateSchoolId, byPlayer: true);
            highState.GetOrCreateAffair(ClanAffairLibrary.PrivateSchoolId).Level = 1;
            highState.GetOrCreateAffair(ClanAffairLibrary.ClanInfluenceId).Level = 3;

            // Tier 2 focus gate check before upgrading school to Lv.2
            bool diplomacyGatedAtLv1 = !clanSys.TrySetTutoringFocus(clanHigh, ClanTutoringFocusLibrary.DiplomacyId);

            // Process 4 prosperous years -> Private School upgrades from Lv.1 to Lv.2+ and tutors student
            for (int y = 0; y < 4; y++)
            {
                clanSys.ProcessClan(clanHigh, baseYear + y);
            }

            int schoolLvAfter = clanSys.GetEffectiveSchoolLevel(clanHigh);
            bool diplomacyUnlockedAtLv2 = schoolLvAfter >= 2 && clanSys.TrySetTutoringFocus(clanHigh, ClanTutoringFocusLibrary.DiplomacyId);
            clanSys.TrySetTutoringFocus(clanHigh, ClanTutoringFocusLibrary.ScholarshipId);

            // Run 6 more years to guarantee cultivation experience & stat rolls while maintaining full upkeep
            highState.Treasury += 320f;
            for (int y = 4; y < 10; y++)
            {
                clanSys.ProcessClan(clanHigh, baseYear + y);
            }

            bool studentCultivated = student.data.experience > expBefore
                && (student.data["intelligence"] + student.data["stewardship"] + student.data["diplomacy"] + student.data["warfare"]) >= baseStatsBefore;

            float infHigh = clanSys.GetClanInfluence(clanHigh);
            float infLow = clanSys.GetClanInfluence(clanLow);

            // Boost a commoner genius above both clan founders to contrast ClanRecommendation vs MeritExam
            var commonerGenius = SpawnAdultCommoner(capital, 30, 20, 20);
            commonerGenius.setClan(null);
            FlushSimContainers();

            var pickedByClanRec = KingdomAdminSystem.SelectChiefCandidate(
                kingdom, AppointmentRoute.ClanRecommendation, KingdomChiefRole.ChiefScientist, -1L, clanSys);
            var pickedByMerit = KingdomAdminSystem.SelectChiefCandidate(
                kingdom, AppointmentRoute.MeritExam, KingdomChiefRole.ChiefScientist, -1L, clanSys);

            // Under ClanRecommendation, high-influence clan beats low-influence clan and commoner genius;
            // Under MeritExam, the highest-competency candidate (commonerGenius) wins without clan privilege!
            bool recPrefersHighInfluenceClan = pickedByClanRec != null && pickedByClanRec.hasClan()
                && clanSys.GetClanInfluence(pickedByClanRec.clan) >= infLow;
            bool meritPicksGenius = pickedByMerit == commonerGenius;

            _targetClanId = clanHigh.getID();

            bool ok = diplomacyGatedAtLv1 && diplomacyUnlockedAtLv2 && studentCultivated
                && infHigh > infLow + 25f && recPrefersHighInfluenceClan && meritPicksGenius;
            Add(ok ? "PASS" : "FAIL", "clans22/affairs-school-and-influence",
                $"SchoolLv={schoolLvAfter}, FocusGate={diplomacyGatedAtLv1}->{diplomacyUnlockedAtLv2}, Cultivated={studentCultivated}, Inf={infHigh:0.0}/{infLow:0.0}, RecClan={recPrefersHighInfluenceClan}, MeritCommoner={meritPicksGenius}");
        }

        private static void CheckDepletionSuspendAndDowngrade(
            Kingdom kingdom,
            City capital,
            ClanAffairsSystem clanSys,
            int baseYear)
        {
            var founder = SpawnAdultCommoner(capital, 11, 11, 11);
            var depleteClan = World.world.clans.newClan(founder, pAddDefaultTraits: true);
            depleteClan.addTrait("divine_dozen", pRemoveOpposites: true);
            depleteClan.setChief(founder);
            FlushSimContainers();

            var state = clanSys.Manager.Get(depleteClan);
            var hall = state.GetOrCreateAffair(ClanAffairLibrary.ClanHallId);
            hall.Level = 2;
            hall.SuspendedByDeficit = false;
            hall.DeficitYears = 0;
            depleteClan.forceRecalcBaseStats();
            int capActive = depleteClan.getMaxMembers();

            // Detach founder from city temporarily so seatCity is null (distressed / ruined seat) and drain treasury to 0
            founder.setCity(null);
            FlushSimContainers();
            state.Treasury = 0f;

            // Deficit Year 1: immediately suspended, EffectiveLevel drops to 0 (cap drops back to 20), Level still 2
            clanSys.ProcessClan(depleteClan, baseYear + 1);
            bool year1Suspended = hall.SuspendedByDeficit && hall.EffectiveLevel == 0 && hall.Level == 2
                && depleteClan.getMaxMembers() == ClanAffairsSystem.DivineDozenBaseLimit;

            // Deficit Year 2: reaches DowngradeDeficitYears -> Level downgrades from 2 to 1!
            clanSys.ProcessClan(depleteClan, baseYear + 2);
            bool year2Downgraded = hall.Level == 1 && hall.DeficitYears == 0;

            // Restore founder to capital
            founder.setCity(capital);
            FlushSimContainers();

            // Ensure _targetClanId has clean active multi-affair state for UI screenshots & save/reload checks
            var uiClan = _targetClanId >= 0 ? World.world.clans.get(_targetClanId) : kingdom.getKingClan();
            if (uiClan != null && !uiClan.isRekt())
            {
                _targetClanId = uiClan.getID();
                var uiState = clanSys.Manager.Get(uiClan);
                uiState.Treasury = 96.5f;
                uiState.TutoringFocusId = ClanTutoringFocusLibrary.ScholarshipId;
                uiState.ManualFocusLocked = false;
                uiState.PriorityAffairId = ClanAffairLibrary.PrivateSchoolId;
                uiState.ManualPriorityLocked = false;
                var sEntry = uiState.GetOrCreateAffair(ClanAffairLibrary.PrivateSchoolId);
                sEntry.Level = Math.Max(2, sEntry.Level);
                sEntry.UpgradeProgress = 32f;
                sEntry.SuspendedByDeficit = false;
                var hEntry = uiState.GetOrCreateAffair(ClanAffairLibrary.ClanHallId);
                hEntry.Level = Math.Max(2, hEntry.Level);
                hEntry.UpgradeProgress = 18f;
                hEntry.SuspendedByDeficit = false;
                var iEntry = uiState.GetOrCreateAffair(ClanAffairLibrary.ClanInfluenceId);
                iEntry.Level = Math.Max(1, iEntry.Level);
                iEntry.UpgradeProgress = 12f;
                iEntry.SuspendedByDeficit = false;
                uiState.Influence = clanSys.ComputeClanInfluence(uiClan, uiState);
                uiState.SaveTo(uiClan);
                uiClan.forceRecalcBaseStats();
            }

            bool ok = capActive == ClanAffairsSystem.DivineDozenBaseLimit + 8 && year1Suspended && year2Downgraded;
            Add(ok ? "PASS" : "FAIL", "clans22/depletion-suspend-and-downgrade",
                $"CapActive={capActive}, Year1Suspended={year1Suspended}, Year2Downgraded={year2Downgraded}");
        }

        private static void CheckUnitAutonomousDecisions(
            Kingdom kingdom,
            City capital,
            KingdomAdminSystem adminSys,
            KingdomAdminState adminState,
            ClanAffairsSystem clanSys,
            int baseYear)
        {
            // 1. Clan Chief succession autonomously steers Private School focus + budget squeeze triggers Chief austerity pause & recovery
            var scholarChief = SpawnAdultCommoner(capital, 28, 2, 2);
            scholarChief.data["warfare"] = 1f;
            scholarChief.addTrait("genius");
            scholarChief.addTrait("wise");
            scholarChief.addTrait("peaceful");
            scholarChief.setStatsDirty();
            scholarChief.updateStats();

            var autoClan = World.world.clans.newClan(scholarChief, pAddDefaultTraits: true);
            autoClan.setChief(scholarChief);

            var warlordHeir = SpawnAdultCommoner(capital, 1, 1, 1);
            warlordHeir.data["warfare"] = 30f;
            warlordHeir.addTrait("hotheaded", pRemoveOpposites: true);
            warlordHeir.addTrait("evil", pRemoveOpposites: true);
            warlordHeir.addTrait("stupid", pRemoveOpposites: true);
            warlordHeir.setClan(autoClan);
            warlordHeir.setStatsDirty();
            warlordHeir.updateStats();
            FlushSimContainers();

            var autoState = clanSys.Manager.Get(autoClan);
            autoState.ManualFocusLocked = false;
            autoState.ManualPriorityLocked = false;
            autoState.Treasury = 120f;
            autoState.GetOrCreateAffair(ClanAffairLibrary.PrivateSchoolId).Level = 2; // Upkeep 8
            autoState.GetOrCreateAffair(ClanAffairLibrary.ClanInfluenceId).Level = 2; // Upkeep 10

            Randy.resetSeed(20261206);
            clanSys.ProcessClan(autoClan, baseYear + 1);
            bool scholarPickedScholarship = autoState.TutoringFocusId == ClanTutoringFocusLibrary.ScholarshipId;

            // Warlord succeeds as Clan Chief -> autonomously shifts school curriculum to Martial
            autoClan.setChief(warlordHeir);
            Randy.resetSeed(20261207);
            clanSys.ProcessClan(autoClan, baseYear + 2);
            bool warlordShiftedMartial = autoState.TutoringFocusId == ClanTutoringFocusLibrary.MartialId;

            // Restore scholar chief & squeeze treasury to 7 (income ~1.7 -> ~8.7 total: covers School upkeep 8, cannot cover School 8 + Influence 10 = 18)
            autoClan.setChief(scholarChief);
            autoState.Treasury = 7.5f;
            clanSys.ProcessClan(autoClan, baseYear + 3);
            var schoolEntry = autoState.GetOrCreateAffair(ClanAffairLibrary.PrivateSchoolId);
            var infEntry = autoState.GetOrCreateAffair(ClanAffairLibrary.ClanInfluenceId);
            bool chiefAusterityPausedSecondary = infEntry.AiPaused && schoolEntry.IsOperating && !infEntry.SuspendedByDeficit;

            // Refill treasury -> Clan Chief autonomously resumes the AI-paused affair
            autoState.Treasury = 90f;
            clanSys.ProcessClan(autoClan, baseYear + 4);
            bool chiefResumedAfterRecovery = !infEntry.AiPaused && infEntry.IsOperating;

            // 2. King succession autonomous reform + player lock/release toggle
            var prevKing = kingdom.king;
            var reformKing = SpawnAdultCommoner(capital, 30, 26, 4);
            reformKing.addTrait("genius", pRemoveOpposites: true);
            reformKing.addTrait("wise", pRemoveOpposites: true);
            reformKing.addTrait("honest", pRemoveOpposites: true);
            reformKing.setStatsDirty();
            reformKing.updateStats();
            FlushSimContainers();

            int savedLastKingYear = adminState.LastProcessedYear;
            string savedSlotNode = adminState.SlotNodeId;
            float savedSlotReq = adminState.SlotRequiredXp;
            float savedSlotXp = adminState.SlotXp;
            var savedOwnedDev = adminState.OwnedDevNodes.ToArray();

            adminState.AppointmentRoute = AppointmentRoute.RoyalFirst;
            adminState.ManualAppointmentLocked = false;
            adminState.LastDecisionKingId = -999L;
            kingdom.king = reformKing;
            Randy.resetSeed(20261208);
            adminSys.ProcessKingdom(kingdom, baseYear + 20);
            bool kingAdoptedMerit = adminState.AppointmentRoute == AppointmentRoute.MeritExam;

            // Player click locks -> second click on same option releases back to King autonomous mode
            adminSys.TrySetAppointmentRoute(kingdom, AppointmentRoute.RoyalFirst, byPlayer: true);
            bool lockedOnFirstClick = adminState.ManualAppointmentLocked && adminState.AppointmentRoute == AppointmentRoute.RoyalFirst;
            adminSys.TrySetAppointmentRoute(kingdom, AppointmentRoute.RoyalFirst, byPlayer: true);
            bool releasedOnSecondClick = !adminState.ManualAppointmentLocked && adminState.AppointmentRoute == AppointmentRoute.RoyalFirst;

            kingdom.king = prevKing;
            adminState.LastProcessedYear = savedLastKingYear;
            adminState.SlotNodeId = savedSlotNode;
            adminState.SlotRequiredXp = savedSlotReq;
            adminState.SlotXp = savedSlotXp;
            adminState.OwnedDevNodes.Clear();
            foreach (string id in savedOwnedDev) adminState.OwnedDevNodes.Add(id);

            bool ok = scholarPickedScholarship && warlordShiftedMartial
                && chiefAusterityPausedSecondary && chiefResumedAfterRecovery
                && kingAdoptedMerit && lockedOnFirstClick && releasedOnSecondClick;
            Add(ok ? "PASS" : "FAIL", "clans22/unit-autonomous-decisions",
                $"ScholarFocus={scholarPickedScholarship}, WarlordShift={warlordShiftedMartial}, AusterityPause={chiefAusterityPausedSecondary}->{chiefResumedAfterRecovery}, KingMerit={kingAdoptedMerit}, LockRelease={lockedOnFirstClick}->{releasedOnSecondClick}");
        }

        private static Actor SpawnAdultCommoner(City city, int intel, int stew, int dip)
        {
            string race = city.kingdom?.getSpecies() ?? "human";
            var tile = city.getTile() ?? World.world.GetTile(MapBox.width / 2, MapBox.height / 2);
            var u = World.world.units.spawnNewUnit(race, tile, false, true, 6f, null, false, true);
            if (city.leader?.subspecies != null)
                u.setSubspecies(city.leader.subspecies);
            u.setCity(city);
            if (city.culture != null) u.setCulture(city.culture);
            if (city.getLanguage() != null) u.joinLanguage(city.getLanguage());
            u.setClan(null);
            u.data.age_overgrowth = 22;
            u.data["intelligence"] = intel;
            u.data["stewardship"] = stew;
            u.data["diplomacy"] = dip;
            u.setStatsDirty();
            u.updateStats();
            FlushSimContainers();
            return u;
        }

        private static void FlushSimContainers()
        {
            World.world.units?.checkContainer();
            World.world.units?.prepareForMetaChecks();
            World.world.cities?.beginChecksUnits();
            World.world.cultures?.beginChecksUnits();
            World.world.clans?.beginChecksUnits();
            World.world.families?.beginChecksUnits();
            World.world.subspecies?.beginChecksUnits();
        }

        private static void StepOpenClanTabCz()
        {
            var clan = ResolveTargetClan();
            if (clan == null)
            {
                Add("FAIL", "ui/clan-tab-cz", "No active Clan available for Plan 2.2 UI verification.");
                Next(Stage.SaveWorld);
                return;
            }

            if (_settleFrames == 0)
            {
                LocalizedTextManager.instance.setLanguage("cz");
                Tooltip.hideTooltipNow();
                World.world.console?.Hide();
                ScrollWindow.hideAllEvent(pWithAnimation: false);
                SelectedMetas.selected_clan = clan;
                ScrollWindow.showWindow("clan", pSkipAnimation: true);
            }

            if (++_settleFrames < SettleFrames) return;
            var window = ScrollWindow.get("clan");
            if (window == null)
            {
                Add("FAIL", "ui/clan-tab-cz", "Native clan window unavailable.");
                Next(Stage.SaveWorld);
                return;
            }

            ClanAffairsTab.Ensure(window.GetComponent<ClanWindow>());
            window.tabs.showTab(ClanAffairsTab.TabName);
            Next(Stage.CaptureClanTabCz);
        }

        private static void StepOpenClanAffairsWindow(string lang, Stage captureStage)
        {
            var clan = ResolveTargetClan();
            LocalizedTextManager.instance.setLanguage(lang);
            Tooltip.hideTooltipNow();
            World.world.console?.Hide();
            SelectedMetas.selected_clan = clan;
            ClanAffairsWindow.Open(clan);

            var inst = ClanAffairsWindow.Instance;
            if (lang == "cz")
            {
                bool ok = inst != null
                    && inst.RenderedAffairCount == ModClass.I.ClanAffairLibrary.Affairs.Count
                    && inst.RenderedFocusCount == ModClass.I.ClanAffairLibrary.FocusLibrary.Focuses.Count;
                Add(ok ? "PASS" : "FAIL", "clans22/affairs-window",
                    $"Affairs={inst?.RenderedAffairCount ?? -1}, Focuses={inst?.RenderedFocusCount ?? -1}");
            }

            Next(captureStage);
        }

        private static Clan ResolveTargetClan()
        {
            if (_targetClanId >= 0 && World.world?.clans != null)
            {
                var c = World.world.clans.get(_targetClanId);
                if (c != null && !c.isRekt()) return c;
            }
            var k = ResolveTargetKingdom();
            if (k?.getKingClan() != null && !k.getKingClan().isRekt())
                return k.getKingClan();
            return World.world?.clans?.FirstOrDefault(c => c != null && !c.isRekt());
        }

        private static void RememberClans()
        {
            var clan = ResolveTargetClan();
            if (clan == null || clan.isRekt()) return;

            _targetClanId = clan.getID();
            var state = ModClass.I.ClanAffairsManager.Get(clan);
            _savedClanSchoolLevel = state.GetOrCreateAffair(ClanAffairLibrary.PrivateSchoolId).Level;
            _savedClanHallLevel = state.GetOrCreateAffair(ClanAffairLibrary.ClanHallId).Level;
            _savedClanMaxMembers = clan.getMaxMembers();
            _savedClanTreasury = state.Treasury;
            _savedClanFocusId = state.TutoringFocusId;
            _savedClanPriorityId = state.PriorityAffairId;
        }

        private static void VerifyClansReload()
        {
            var clan = _targetClanId >= 0 ? World.world?.clans?.get(_targetClanId) : null;
            if (clan == null || clan.isRekt())
            {
                Add("FAIL", "persistence/clans-reload", $"Clan {_targetClanId} missing after reload.");
                return;
            }

            clan.forceRecalcBaseStats();
            var state = ModClass.I.ClanAffairsManager.Get(clan);
            int schoolAfter = state.GetOrCreateAffair(ClanAffairLibrary.PrivateSchoolId).Level;
            int hallAfter = state.GetOrCreateAffair(ClanAffairLibrary.ClanHallId).Level;
            int maxMembersAfter = clan.getMaxMembers();

            bool ok = schoolAfter == _savedClanSchoolLevel
                && hallAfter == _savedClanHallLevel
                && maxMembersAfter == _savedClanMaxMembers
                && Math.Abs(state.Treasury - _savedClanTreasury) < 0.05f
                && string.Equals(state.TutoringFocusId, _savedClanFocusId, StringComparison.Ordinal)
                && string.Equals(state.PriorityAffairId, _savedClanPriorityId, StringComparison.Ordinal);

            Add(ok ? "PASS" : "FAIL", "persistence/clans-reload",
                $"Clan={_targetClanId}, School={schoolAfter}/{_savedClanSchoolLevel}, Hall={hallAfter}/{_savedClanHallLevel}, MaxMembers={maxMembersAfter}/{_savedClanMaxMembers}, Treasury={state.Treasury:0.#}/{_savedClanTreasury:0.#}, Focus={state.TutoringFocusId}");
        }
    }
}
#endif
