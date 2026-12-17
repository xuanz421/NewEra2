#if NE2_TESTS
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NewEra2.CityResearch;
using NewEra2.Civilization;
using NewEra2.KingdomManagement;
using NewEra2.UI;

namespace NewEra2.Tests
{
    internal static partial class Ne2AcceptanceProbe
    {
        private static bool _governanceOnly;
        private static long _tenuredOfficerId;
        private static long _legacyOfficerId;
        private static long _immediateOfficerId;
        private static long _nominatingLeaderId;
        private static int _foundingYear;
        private static Plot _testAffair;
        private static long _territoryCityId = -1L;
        private static long _territoryNeighborId = -1L;
        private static long _originalCapitalId;
        private static long _peaceWarId;
        private static long _victoryWarId;
        private static long _allianceId;
        private static string AffairsPath => Path.ChangeExtension(_reportPath, ".kingdom-affairs-cz.png");

        private static void PrepareGovernance(Kingdom kingdom)
        {
            Config.paused = true;
            var other = World.world.cities.list.FirstOrDefault(city => city != null && !city.isRekt()
                && city.culture != null && city.culture != kingdom?.culture);
            if (kingdom?.capital == null || kingdom.culture == null)
            {
                Fail("governance/setup", $"Kingdom={kingdom?.name}, capital={kingdom?.capital?.name}, other={other?.name}");
                return;
            }
            var mod = ModClass.I;
            var system = mod.KingdomAdminSystem;
            var state = mod.KingdomAdminManager.Get(kingdom);
            var history = mod.HistorySystem;
            var culture = kingdom.culture;
            var nodes = mod.CivTreeManager.Get(culture);
            nodes.OwnedNodes.Add(CivNodeLibrary.CoreBureaucracyId);
            nodes.SaveTo(culture);
            int year = Date.getCurrentYear();
            var ruler = kingdom.king;
            kingdom.king = null;
            state.LastProcessedYear = year - 1;
            state.LastNobleDecisionYear = int.MinValue;
            system.ProcessKingdom(kingdom, year);
            bool vacant = state.LastDecisionKingId < 0 && state.LastNobleDecisionYear == int.MinValue;
            kingdom.king = ruler;
            if (ruler == null) kingdom.setKing(SpawnAdultCommoner(kingdom.capital, 12, 12, 12));
            system.ProcessKingdom(kingdom, year + 1);
            bool resumed = state.LastDecisionKingId == kingdom.king.getID() && state.LastNobleDecisionYear == year + 1;
            Add(vacant && resumed ? "PASS" : "FAIL", "governance/vacancy", $"Held={vacant}, resumed={resumed}");

            system.TrySetAppointmentRoute(kingdom, AppointmentRoute.RoyalFirst, false);
            int before = history.Entries.Count;
            int originalCount = kingdom.cities.Count;
            while (kingdom.cities.Count < KingdomAdminSystem.DirectionPolicyCityThreshold) kingdom.cities.Add(kingdom.capital);
            bool selected = system.TrySetDirectionPolicy(kingdom, KingdomDirectionPolicy.Science, year, true)
                && system.TrySetAppointmentRoute(kingdom, AppointmentRoute.MeritExam, true);
            CheckTopicWeight(kingdom);
            kingdom.cities.RemoveRange(originalCount, kingdom.cities.Count - originalCount);
            system.RefreshOfficers(kingdom, year);
            bool lostCity = state.DirectionPolicy == KingdomDirectionPolicy.Balanced && state.AppointmentRoute == AppointmentRoute.MeritExam;
            if (other != null) kingdom.culture = other.culture;
            else nodes.OwnedNodes.Remove(CivNodeLibrary.CoreBureaucracyId);
            system.RefreshOfficers(kingdom, year);
            system.RefreshOfficers(kingdom, year);
            var snap = mod.KingdomDepartmentProvider.BuildSnapshot(kingdom);
            bool fallback = snap.ActiveAppointmentRoute == AppointmentRoute.RoyalFirst && Approximately(snap.AdminEfficiencyMultiplier, 0.95f)
                && snap.ManualPolicyLocked && snap.ManualAppointmentLocked && snap.LockedPolicy == KingdomDirectionPolicy.Science
                && snap.LockedRoute == AppointmentRoute.MeritExam;
            var changes = history.Entries.Skip(before).Where(entry => !string.IsNullOrEmpty(entry.NodeId)).ToArray();
            bool sources = changes.Select(entry => entry.DetailText).SequenceEqual(new[] { "god", "god", "qualification", "qualification" })
                && changes.All(entry => entry.DecisionMakerId < 0);
            Add(selected && lostCity && fallback && sources ? "PASS" : "FAIL", "governance/suspend",
                $"Selected={selected}, city threshold={lostCity}, culture switch={other != null}, fallback={fallback}, sources={string.Join(",", changes.Select(entry => entry.DetailText))}");
            kingdom.culture = culture;
            nodes.OwnedNodes.Add(CivNodeLibrary.CoreBureaucracyId);
            PrepareChiefHistory(kingdom, year);
            nodes.OwnedNodes.Remove(CivNodeLibrary.CoreBureaucracyId);
            system.RefreshOfficers(kingdom, year);
            nodes.SaveTo(culture);
            Next(Stage.OpenKingdomAdminCz);
        }

        private static void CheckTopicWeight(Kingdom kingdom)
        {
            var mod = ModClass.I;
            var first = mod.CityTechnologies.Get("tech_technical_archives");
            var second = mod.CityTechnologies.Get("tech_drill_manual");
            var state = new CityResearchState();
            var assigned = new HashSet<string>();
            state.Accumulation[first.Id] = first.BaseCost;
            state.Accumulation[second.Id] = second.BaseCost;
            var nodes = mod.CivTreeManager.Get(kingdom.culture).OwnedNodes;
            bool hadAcademy = nodes.Remove(CivNodeLibrary.CoreScholarshipId);
            CityTechnologyAsset Pick(double roll) => mod.CityTechnologySystem.Draw(kingdom.capital, state, assigned,
                new[] { first, second }, 1f, () => roll);
            bool inactive = Pick(0.60) == second;
            nodes.Add(CivNodeLibrary.CoreScholarshipId);
            bool weighted = Pick(0.60) == first && Pick(0.65) == second;
            assigned.Add(first.Id);
            bool excluded = Pick(0.01) == second;
            assigned.Clear();
            state.Accumulation[first.Id] = first.BaseCost - 1f;
            excluded &= Pick(0.01) == second;
            if (!hadAcademy) nodes.Remove(CivNodeLibrary.CoreScholarshipId);
            Add(inactive && weighted && excluded ? "PASS" : "FAIL", "governance/topic-weight",
                $"Inactive={inactive}, focused boundary={weighted}, occupied and underfunded excluded={excluded}");
        }

        private static void StepShowAffairs()
        {
            LocalizedTextManager.instance.setLanguage("cz");
            var kingdom = ResolveTargetKingdom();
            var author = SpawnAdultCommoner(kingdom.capital, 10, 10, 10);
            FlushSimContainers();
            _testAffair = World.world.plots.newPlot(author, AssetManager.plots_library.get("new_book"), true);
            _testAffair.data.progress_current = _testAffair.getProgressMax() * 0.35f;
            World.world.plots.checkLists();
            var window = KingdomDepartmentsWindow.Instance;
            window.SelectAdminSubPanel(AdminSubPanel.Affairs);
            window.Refresh();
            bool visible = KingdomDepartmentsWindow.IsCurrentAffair(_testAffair, kingdom)
                && window.ActiveAdminSub == AdminSubPanel.Affairs && window.VisibleRowCount > 0;
            Add(visible ? "PASS" : "FAIL", "governance/affairs", $"Rows={window.VisibleRowCount}, progress={_testAffair.getProgressPercentage()}%");
            Next(Stage.CaptureAffairs);
        }

        private static void StepOpenAffair()
        {
            if (ScrollWindow.isAnimationActive()) return;
            var row = KingdomDepartmentsWindow.Instance.GetComponentsInChildren<KeyValueField>()
                .FirstOrDefault(field => field.name.StartsWith("DeptRow_") && field.name_text.text.Contains(_testAffair.getAuthor().getName())
                    && field.value.text.Contains("35%"));
            var button = row?.GetComponent<UnityEngine.UI.Button>();
            if (button == null || !button.IsInteractable())
            {
                Fail("governance/affairs-click", "No interactive 35% plot row after refresh.");
                return;
            }
            button.onClick.Invoke();
            Next(Stage.VerifyAffair);
        }

        private static void StepVerifyAffair()
        {
            if (ScrollWindow.isAnimationActive() || ++_settleFrames < SettleFrames) return;
            bool opened = ScrollWindow._current_window?.screen_id == "plot" && SelectedMetas.selected_plot == _testAffair;
            ScrollWindow.hideAllEvent(pWithAnimation: false);
            World.world.plots.cancelPlot(_testAffair);
            bool removed = !KingdomDepartmentsWindow.IsCurrentAffair(_testAffair, ResolveTargetKingdom());
            Add(opened && removed ? "PASS" : "FAIL", "governance/affairs-click", $"Native plot opened={opened}, cancelled excluded={removed}");
            PrepareTerritoryHistory(ResolveTargetKingdom());
            PrepareClanHistory(ResolveTargetKingdom());
            _historyLedgerCzPath = Path.ChangeExtension(_reportPath, ".history-ledger-cz.png");
            Next(Stage.OpenHistoryLedgerCz);
        }

        private static void PrepareTerritoryHistory(Kingdom kingdom)
        {
            var capital = kingdom.capital;
            var site = FindSpaciousSettlementTile();
            var other = World.world.kingdoms.FirstOrDefault(candidate => candidate != null && candidate != kingdom
                && !candidate.isRekt() && candidate.isCiv() && candidate.capital != null);
            if (site == null || other == null)
            {
                Add("INFO", "governance/territory", $"Settlement site={site != null}, neighbor={other != null}");
                return;
            }
            var template = kingdom.king;
            var founder = World.world.units.spawnNewUnit(template.asset.id, site, false, true, 6f, null, false, true);
            founder.setSubspecies(template.subspecies);
            founder.joinKingdom(kingdom);
            founder.setCulture(kingdom.culture);
            if (template.language != null) founder.joinLanguage(template.language);
            var city = World.world.cities.buildNewCity(founder, site.zone);
            if (city == null || city.kingdom != kingdom)
            {
                Add("FAIL", "governance/territory", "Failed to establish a second city in the target kingdom.");
                return;
            }
            founder.joinCity(city);
            city.setCulture(kingdom.culture);
            World.world.cities.checkLists();
            _originalCapitalId = capital.getID();
            _territoryCityId = city.getID();
            _territoryNeighborId = other.getID();
            kingdom.setCapital(city);
            kingdom.setCapital(city);
            kingdom.setCapital(capital);
            city.joinAnotherKingdom(other);
            city.joinAnotherKingdom(kingdom);
            CheckTerritoryHistory("governance/territory");
            kingdom.setCapital(city);
            city.joinAnotherKingdom(other);
            bool vacant = kingdom.capital == null;
            kingdom.setCapital(capital);
            kingdom.setCapital(capital);
            city.joinAnotherKingdom(kingdom);
            Add(vacant && kingdom.capital == capital ? "PASS" : "FAIL", "governance/capital-loss", $"Vacant={vacant}, restored={kingdom.capital?.getID()}");

            var peaceWar = World.world.diplomacy.startWar(kingdom, other, WarTypeLibrary.normal, false);
            if (peaceWar == null)
            {
                Add("FAIL", "governance/war", "Native war creation failed.");
                return;
            }
            _peaceWarId = peaceWar.getID();
            bool duplicateRejected = World.world.diplomacy.startWar(kingdom, other, WarTypeLibrary.normal, false) == null;
            World.world.wars.endWar(peaceWar, WarWinner.Peace);
            World.world.wars.endWar(peaceWar, WarWinner.Attackers);
            var victoryWar = World.world.diplomacy.startWar(other, kingdom, WarTypeLibrary.normal, false);
            if (victoryWar == null)
            {
                Add("FAIL", "governance/war", "Native second war creation failed.");
                return;
            }
            _victoryWarId = victoryWar.getID();
            World.world.wars.endWar(victoryWar, WarWinner.Defenders);
            Add(duplicateRejected ? "PASS" : "FAIL", "governance/war", $"Duplicate rejected={duplicateRejected}");
            var alliance = World.world.alliances.newAlliance(kingdom, other);
            _allianceId = alliance.getID();
            World.world.alliances.dissolveAlliance(alliance);
            CheckKingdomEvents("governance/events");
        }

        private static void CheckKingdomEvents(string checkId)
        {
            var entries = ModClass.I.HistorySystem.Entries;
            var events = entries.Where(entry => entry.Diplomacy != null && entry.MatchesKingdom(_targetKingdomId)
                && entry.MatchesKingdom(_territoryNeighborId)).ToArray();
            var sequence = events.Select(entry => entry.SubCategory).ToArray();
            bool diplomacy = sequence.SequenceEqual(new[] { "war_started", "war_peace", "war_started", "war_defenders_won", "alliance_formed", "alliance_dissolved" })
                && events.Select(entry => entry.Diplomacy.NativeId).SequenceEqual(new[] { _peaceWarId, _peaceWarId, _victoryWarId, _victoryWarId, _allianceId, _allianceId })
                && events.Take(4).All(entry => entry.Diplomacy.AttackerCount == 1)
                && events.All(entry => entry.Diplomacy.KingdomNames.Length == 2 && !entry.MatchesCity(_territoryCityId));
            var capitals = entries.Where(entry => entry.SubCategory == "capital_reestablished" && entry.MatchesKingdom(_targetKingdomId)).ToArray();
            bool restored = capitals.Length == 1 && capitals[0].Territory.FromId == _territoryCityId
                && capitals[0].Territory.ToId == _originalCapitalId && !string.IsNullOrEmpty(capitals[0].Territory.FromName);
            Add(diplomacy && restored ? "PASS" : "FAIL", checkId,
                $"Capital restored={restored}, shared events={string.Join(",", sequence)}");
        }

        private static void CheckTerritoryHistory(string checkId)
        {
            var changes = ModClass.I.HistorySystem.Entries.Where(entry => entry.Territory != null
                && entry.MatchesCity(_territoryCityId)).ToArray();
            int expectedCount = checkId == "governance/territory" ? 4 : 8;
            bool countMatches = changes.Length == expectedCount;
            changes = changes.Take(4).ToArray();
            bool matches = countMatches && changes.All(entry => entry.MatchesKingdom(_targetKingdomId)
                && !string.IsNullOrEmpty(entry.Territory.FromName) && !string.IsNullOrEmpty(entry.Territory.ToName))
                && changes.Take(2).All(entry => entry.SubCategory == "capital_move" && entry.MatchesCity(_originalCapitalId)
                    && !entry.MatchesKingdom(_territoryNeighborId))
                && changes.Skip(2).All(entry => entry.SubCategory == "city_transfer" && entry.MatchesKingdom(_territoryNeighborId)
                    && !entry.MatchesCity(_originalCapitalId))
                && changes.Select(entry => entry.Territory.FromId).SequenceEqual(new[] { _originalCapitalId, _territoryCityId, _targetKingdomId, _territoryNeighborId })
                && changes.Select(entry => entry.Territory.ToId).SequenceEqual(new[] { _territoryCityId, _originalCapitalId, _territoryNeighborId, _targetKingdomId });
            Add(matches ? "PASS" : "FAIL", checkId,
                $"City={_territoryCityId}, capital={_originalCapitalId}, kingdoms={_targetKingdomId}/{_territoryNeighborId}, changes={string.Join(",", changes.Select(entry => $"{entry.SubCategory}:{entry.Territory.FromId}->{entry.Territory.ToId}"))}");
        }

        private static void PrepareChiefHistory(Kingdom kingdom, int year)
        {
            var mod = ModClass.I;
            var system = mod.KingdomAdminSystem;
            var history = mod.HistorySystem;
            var state = mod.KingdomAdminManager.Get(kingdom);
            var nodes = mod.CivTreeManager.Get(kingdom.culture).OwnedNodes;
            var city = kingdom.capital;
            var leader = SpawnAdultCommoner(city, 9, 9, 9);
            city.setLeader(leader, true);
            _nominatingLeaderId = leader.getID();
            _foundingYear = year;
            var candidate = SpawnAdultCommoner(city, 15, 12, 12);
            candidate.stats["intelligence"] = 200f;
            _tenuredOfficerId = candidate.getID();
            nodes.Remove(CivNodeLibrary.CoreScholarshipId);
            system.RefreshOfficers(kingdom, year);
            system.TrySetEnnoblementRule(kingdom, EnnoblementRule.OnTenure);
            nodes.Add(CivNodeLibrary.CoreScholarshipId);
            int start = year - KingdomAdminSystem.EnnoblementTenureYears;
            int before = history.Entries.Count;
            var preview = KingdomAdminSystem.SelectChiefCandidate(kingdom, state.AppointmentRoute,
                KingdomChiefRole.ChiefScientist, state.ChiefCulturalOfficerActorId);
            bool safe = state.AppointmentRoute == AppointmentRoute.MeritExam && preview == candidate && history.Entries.Count == before;
            system.RefreshOfficers(kingdom, start);
            system.RefreshOfficers(kingdom, year - 1);
            var term = history.FindTerms(actorId: _tenuredOfficerId).SingleOrDefault();
            bool nominated = safe && term?.Office.RecommenderId == _nominatingLeaderId && term.Office.RecommenderName == leader.getName()
                && term.Year == start && !term.Office.FoundedClan && !candidate.hasClan();
            city.removeLeader();
            system.RefreshOfficers(kingdom, year);
            system.RefreshOfficers(kingdom, year);
            bool founded = candidate.hasClan() && term?.Office.ClanFoundedYear == year && term.Office.RecommenderId == _nominatingLeaderId
                && history.FindTerms(actorId: _tenuredOfficerId, kingdomId: kingdom.getID(), clanId: candidate.clan.getID()).SingleOrDefault() == term
                && history.Entries.Count == before + 1;
            Add(nominated && founded ? "PASS" : "FAIL", "governance/tenure", $"Nomination={nominated}, start={term?.Year}, founded={term?.Office.ClanFoundedYear}, single={founded}");

            nodes.Remove(CivNodeLibrary.CoreScholarshipId);
            system.RefreshOfficers(kingdom, year);
            var legacy = SpawnAdultCommoner(city, 12, 12, 12);
            _legacyOfficerId = legacy.getID();
            state.ChiefScientistActorId = _legacyOfficerId;
            state.ChiefScientistAppointedYear = start;
            nodes.Add(CivNodeLibrary.CoreScholarshipId);
            before = history.Entries.Count;
            system.RefreshOfficers(kingdom, year);
            system.RefreshOfficers(kingdom, year);
            var fact = history.Entries.SingleOrDefault(entry => entry.Office?.ActorId == _legacyOfficerId);
            bool standalone = legacy.hasClan() && fact?.SubCategory == "clan_founded" && fact.Year == year
                && fact.Office.ClanId == legacy.clan.getID() && fact.Office.KingdomId == kingdom.getID()
                && !history.FindTerms(actorId: _legacyOfficerId).Any() && history.Entries.Count == before + 1;
            Add(standalone ? "PASS" : "FAIL", "governance/legacy-founding", $"Standalone={standalone}, founded={fact?.Year}");

            nodes.Remove(CivNodeLibrary.CoreScholarshipId);
            system.RefreshOfficers(kingdom, year);
            var immediate = SpawnAdultCommoner(city, 12, 12, 12);
            _immediateOfficerId = immediate.getID();
            immediate.stats["intelligence"] = 300f;
            system.TrySetEnnoblementRule(kingdom, EnnoblementRule.OnAppointment);
            nodes.Add(CivNodeLibrary.CoreScholarshipId);
            var nominee = KingdomAdminSystem.SelectChiefCandidate(kingdom, state.AppointmentRoute,
                KingdomChiefRole.ChiefScientist, state.ChiefCulturalOfficerActorId);
            system.RefreshOfficers(kingdom, year);
            var current = history.FindTerms(actorId: _immediateOfficerId).SingleOrDefault();
            int previousTerms = history.FindTerms(actorId: _tenuredOfficerId).Count();
            bool direct = state.AppointmentRoute == AppointmentRoute.MeritExam && nominee == immediate
                && state.ChiefScientistActorId == _immediateOfficerId && previousTerms == 1
                && current?.Year == year && current.Office.ClanFoundedYear == year && current.Office.RecommenderId < 0 && immediate.hasClan();
            Add(direct ? "PASS" : "FAIL", "governance/direct-appointment",
                $"Route={state.AppointmentRoute}, expected={_immediateOfficerId}, nominee={nominee?.getID()}, appointed={state.ChiefScientistActorId}, previous terms={previousTerms}, founded={current?.Office.ClanFoundedYear}");
        }

        private static void VerifyGovernanceReload()
        {
            if (_territoryCityId >= 0)
            {
                CheckTerritoryHistory("governance/territory-reload");
                CheckKingdomEvents("governance/events-reload");
            }
            var kingdom = World.world.kingdoms.get(_targetKingdomId);
            var mod = ModClass.I;
            var system = mod.KingdomAdminSystem;
            var state = mod.KingdomAdminManager.Get(kingdom);
            var history = mod.HistorySystem;
            int year = Date.getCurrentYear();
            var terms = history.FindTerms(actorId: _tenuredOfficerId).ToArray();
            var facts = history.Entries.Where(entry => entry.Office?.ActorId == _legacyOfficerId).ToArray();
            var current = history.FindTerms(actorId: _immediateOfficerId).ToArray();
            bool linked = terms.Length == 1 && facts.Length == 1 && current.Length == 1
                && history.Entries.Count(entry => entry.MatchesClan(current[0].Office.ClanId)) == 1
                && state.ChiefScientistActorId == _immediateOfficerId && current[0].Year == _foundingYear
                && current[0].Office.ClanFoundedYear == _foundingYear && current[0].Office.RecommenderId < 0
                && terms[0].Office.ClanFoundedYear == _foundingYear && terms[0].Office.RecommenderId == _nominatingLeaderId
                && terms[0].Year == _foundingYear - KingdomAdminSystem.EnnoblementTenureYears && terms[0].Office.EndYear == _foundingYear
                && facts[0].SubCategory == "clan_founded" && facts[0].Office.ClanFoundedYear == _foundingYear
                && !history.FindTerms(actorId: _legacyOfficerId).Any();
            Add(linked ? "PASS" : "FAIL", "governance/founding-reload",
                $"Previous terms={terms.Length}, legacy records={facts.Length}, current terms={current.Length}, appointed={state.ChiefScientistActorId}, retained={linked}");
            bool retained = state.ManualPolicyLocked && state.LockedPolicy == KingdomDirectionPolicy.Science
                && state.DirectionPolicy == KingdomDirectionPolicy.Balanced && state.ManualAppointmentLocked
                && state.LockedRoute == AppointmentRoute.MeritExam && state.AppointmentRoute == AppointmentRoute.RoyalFirst
                && history.Entries.Count == _savedLedgerSize;
            int originalCount = kingdom.cities.Count;
            while (kingdom.cities.Count < KingdomAdminSystem.DirectionPolicyCityThreshold) kingdom.cities.Add(kingdom.capital);
            var nodes = mod.CivTreeManager.Get(kingdom.culture).OwnedNodes;
            nodes.Add(CivNodeLibrary.CoreBureaucracyId);
            system.RefreshOfficers(kingdom, year);
            system.RefreshOfficers(kingdom, year);
            var snap = mod.KingdomDepartmentProvider.BuildSnapshot(kingdom);
            bool restored = snap.ActiveDirectionPolicy == KingdomDirectionPolicy.Science && snap.ActiveAppointmentRoute == AppointmentRoute.MeritExam
                && Approximately(snap.AdminEfficiencyMultiplier, 1.15f) && history.Entries.Count == _savedLedgerSize + 2
                && history.Entries.Skip(_savedLedgerSize).All(entry => entry.DetailText == "qualification");
            Add(retained && restored ? "PASS" : "FAIL", "governance/reload", $"Retained={retained}, restored={restored}, efficiency={snap.AdminEfficiencyMultiplier}");
            kingdom.cities.RemoveRange(originalCount, kingdom.cities.Count - originalCount);
            nodes.Remove(CivNodeLibrary.CoreBureaucracyId);
            system.RefreshOfficers(kingdom, year);
            int count = history.Entries.Count;
            bool released = system.TrySetDirectionPolicy(kingdom, KingdomDirectionPolicy.Science, year, true)
                && system.TrySetAppointmentRoute(kingdom, AppointmentRoute.MeritExam, true);
            nodes.Add(CivNodeLibrary.CoreBureaucracyId);
            system.RefreshOfficers(kingdom, year);
            bool stable = !state.ManualPolicyLocked && !state.ManualAppointmentLocked && state.AppointmentRoute == AppointmentRoute.RoyalFirst
                && history.Entries.Count == count;
            Add(released && stable ? "PASS" : "FAIL", "governance/release", $"Released={released}, no extra decision={stable}");
        }
    }
}
#endif
