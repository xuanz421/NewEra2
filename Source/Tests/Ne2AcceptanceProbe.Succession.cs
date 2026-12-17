#if NE2_TESTS
using System.IO;
using System.Linq;
using NewEra2.Const;
using NewEra2.Civilization;
using NewEra2.History;
using NewEra2.KingdomManagement;
using NewEra2.UI;

namespace NewEra2.Tests
{
    internal static partial class Ne2AcceptanceProbe
    {
        private static long _historyClanId;
        private static long _founderId;
        private static long _nextChiefId;
        private static long _formerKingId;
        private static int _beforeSuccession;
        private static string ClanHistoryPath => Path.ChangeExtension(_reportPath, ".clan-history-cz.png");

        private static void PrepareClanHistory(Kingdom kingdom)
        {
            var founder = SpawnAdultCommoner(kingdom.capital, 12, 12, 12);
            var successor = SpawnAdultCommoner(kingdom.capital, 11, 11, 11);
            var clan = World.world.clans.newClan(founder, true);
            _historyClanId = clan.getID();
            _founderId = founder.getID();
            _nextChiefId = successor.getID();
            clan.setChief(founder);
            successor.setClan(clan);
            FlushSimContainers();
            clan.setChief(null);
            clan.setChief(successor);
            clan.setChief(successor);
            CheckClanHistory("governance/clan-history");
            var history = ModClass.I.HistorySystem;
            bool archived = history.Archive.Add(Ne2HistoryEntityType.Clan, _historyClanId, history.Entries);
            Add(archived ? "PASS" : "FAIL", "archive/add", $"Clan={_historyClanId}");
            CheckArchiveRetention(kingdom, founder);
        }

        private static void CheckArchiveRetention(Kingdom kingdom, Actor actor)
        {
            var city = kingdom.capital;
            var isolated = new Ne2HistorySystem();
            int year = Date.getCurrentYear();
            isolated.ChangeOffice(kingdom, city, actor, OfficeRole.CityLeader, year);
            var appointment = isolated.Entries.Last();
            var archive = isolated.Archive;
            bool added = archive.Add(Ne2HistoryEntityType.City, city.getID(), isolated.Entries)
                && archive.Add(Ne2HistoryEntityType.Actor, actor.getID(), isolated.Entries)
                && !archive.Add(Ne2HistoryEntityType.Actor, actor.getID(), isolated.Entries);
            isolated.EndOffice(OfficeRole.CityLeader, city.getID(), year + 1);
            var tech = ModClass.I.CityTechnologies.Technologies.First(item => !item.IsInitialGrant);
            for (int index = 0; index < Ne2HistorySystem.MaxLedgerEntries; index++) isolated.OnCityTechCompleted(city, tech, year + 2);
            bool retained = !isolated.Entries.Contains(appointment) && archive.Retained.Count(item => item == appointment) == 1;
            var restored = Newtonsoft.Json.JsonConvert.DeserializeObject<HistoryArchive>(Newtonsoft.Json.JsonConvert.SerializeObject(archive));
            restored.DeleteArchive(Ne2HistoryEntityType.Actor, actor.getID());
            bool shared = restored.Retained.Count(item => item.Office?.ActorId == actor.getID() && item.Office.EndYear == year + 1) == 1;
            restored.DeleteArchive(Ne2HistoryEntityType.City, city.getID());
            bool released = restored.Retained.Count == 0 && isolated.Entries.Count == Ne2HistorySystem.MaxLedgerEntries;
            Add(added && retained && shared && released ? "PASS" : "FAIL", "archive/retention", $"Added={added}, retained={retained}, shared={shared}, released={released}");
        }

        private static void CheckClanHistory(string checkId)
        {
            var entries = ModClass.I.HistorySystem.Entries.Where(entry => entry.MatchesClan(_historyClanId)).ToArray();
            bool linked = entries.Length == 2 && entries[0].SubCategory == "clan_created"
                && entries[0].ClanEvent.ActorId == _founderId && entries[1].SubCategory == "clan_succession"
                && entries[1].ClanEvent.PreviousChiefId == _founderId && entries[1].ClanEvent.ActorId == _nextChiefId
                && entries.All(entry => entry.MatchesKingdom(_targetKingdomId) && !string.IsNullOrEmpty(entry.EntityName));
            Add(linked ? "PASS" : "FAIL", checkId, $"Clan={_historyClanId}, chiefs={_founderId}->{_nextChiefId}, entries={entries.Length}");
        }

        private static void StepOpenObjectHistory(string screen, string tab, string buttonName, Stage next)
        {
            if (ScrollWindow.isAnimationActive()) return;
            if (_settleFrames++ == 0)
            {
                ScrollWindow.hideAllEvent(pWithAnimation: false);
                if (screen == "clan")
                {
                    CheckClanHistory("governance/clan-reload");
                    SelectedMetas.selected_clan = World.world.clans.get(_historyClanId);
                }
                else if (screen == "city") SelectedMetas.selected_city = World.world.cities.get(_originalCapitalId);
                else if (screen == "culture") SelectedMetas.selected_culture = World.world.cultures.get(_targetCultureId);
                else
                {
                    SelectedUnit.clear();
                    SelectedUnit.select(World.world.units.get(_immediateOfficerId));
                }
                ScrollWindow.showWindow(screen, pSkipAnimation: true);
                return;
            }
            if (_settleFrames < SettleFrames) return;
            if (_settleFrames == SettleFrames)
            {
                var window = ScrollWindow.get(screen);
                window.tabs.showTab(tab);
                var button = window.transform_content.GetComponentsInChildren<UnityEngine.UI.Button>()
                    .FirstOrDefault(item => item.name == buttonName);
                if (button == null || !button.IsInteractable())
                {
                    Fail("governance/" + screen + "-scope", $"Missing interactive button: {buttonName}");
                    return;
                }
                button.onClick.Invoke();
                return;
            }
            var ledger = Ne2HistoryLedgerWindow.Instance;
            var appointment = ModClass.I.HistorySystem.FindTerms(actorId: _immediateOfficerId).Single();
            bool scope = screen == "culture" ? ledger.VisibleEntryCount > 0 && ModClass.I.HistorySystem.Entries.All(entry =>
                    ledger.ContainsEntry(entry) == (entry.EntityType == Ne2HistoryEntityType.Culture && entry.EntityId == _targetCultureId))
                : screen == "clan" ? ledger.VisibleEntryCount == 2 && !ledger.ContainsEntry(appointment)
                : ledger.ContainsEntry(appointment) && (screen == "unit" ? ledger.VisibleEntryCount == 1 : ledger.VisibleEntryCount > 1);
            if (screen == "city") scope &= !ModClass.I.HistorySystem.Entries.Any(entry => (entry.ClanEvent != null || entry.Diplomacy != null) && ledger.ContainsEntry(entry));
            scope &= !ledger.GetComponentsInChildren<UnityEngine.UI.Button>().Any(button => button.name.StartsWith("History_"));
            bool active = ScrollWindow._current_window?.screen_id == Ne2Const.HistoryLedgerWindowId;
            Add(active && scope ? "PASS" : "FAIL", "governance/" + screen + "-scope", $"Opened={active}, visible={ledger.VisibleEntryCount}, scope={scope}");
            Next(next);
        }

        private static void FinishGovernance()
        {
            if (ScrollWindow.isAnimationActive()) return;
            var history = ModClass.I.HistorySystem;
            var term = history.FindTerms(actorId: _immediateOfficerId).Single();
            var ledger = Ne2HistoryLedgerWindow.Instance;
            bool localHistory = term.MatchesCity(_originalCapitalId);
            bool personal = ledger.VisibleEntryCount == 1 && ledger.ContainsEntry(term);
            Ne2HistoryLedgerWindow.OpenScope(Ne2HistoryEntityType.Clan, term.Office.ClanId);
            bool family = ledger.VisibleEntryCount == 1 && ledger.ContainsEntry(term);
            Add(localHistory && personal && family ? "PASS" : "FAIL", "governance/shared-history",
                $"City={localHistory}, actor={personal}, clan={family}, same appointment={term.Office.ActorId}");
            ScrollWindow.hideAllEvent(pWithAnimation: false);
            var kingdom = World.world.kingdoms.get(_targetKingdomId);
            var clan = World.world.clans.get(_historyClanId);
            string name = clan.name;
            clan.setChief(null);
            foreach (var member in clan.units.ToArray()) member.setClan(null);
            FlushSimContainers();
            World.world.clans.checkDeadObjects();
            var ended = ModClass.I.HistorySystem.Entries.Where(entry => entry.MatchesClan(_historyClanId) && entry.SubCategory == "clan_ended").ToArray();
            bool extinct = ended.Length == 1 && ended[0].EntityName == name && ended[0].MatchesKingdom(_targetKingdomId);
            Add(extinct ? "PASS" : "FAIL", "governance/clan-extinction", $"Clan={name}, endings={ended.Length}");
            var savedClan = history.Archive.Find(Ne2HistoryEntityType.Clan, _historyClanId);
            bool readable = savedClan?.Name == name && history.Entries.Count(item => HistoryArchive.Matches(item, savedClan.Type, savedClan.Id)) == 3;
            Add(readable ? "PASS" : "FAIL", "archive/ended-clan", $"Name={savedClan?.Name}");
            if (_territoryCityId < 0) { Fail("governance/multi-city", "No secondary city for competition."); return; }
            var city = World.world.cities.get(_territoryCityId);
            if (city == null || city.kingdom != kingdom) { Fail("governance/multi-city", "Second city missing after reload."); return; }
            var leader = SpawnAdultCommoner(city, 10, 10, 10);
            city.setLeader(leader, true);
            var capitalCandidate = SpawnAdultCommoner(kingdom.capital, 12, 12, 12);
            var localCandidate = SpawnAdultCommoner(city, 12, 12, 12);
            var mod = ModClass.I;
            var system = mod.KingdomAdminSystem;
            var state = mod.KingdomAdminManager.Get(kingdom);
            var nodes = mod.CivTreeManager.Get(kingdom.culture).OwnedNodes;
            int year = Date.getCurrentYear();
            nodes.Remove(CivNodeLibrary.CoreScholarshipId);
            system.RefreshOfficers(kingdom, year);
            system.TrySetAppointmentRoute(kingdom, AppointmentRoute.MeritExam, true);
            capitalCandidate.stats["intelligence"] = 400f;
            localCandidate.stats["intelligence"] = 500f;
            int before = mod.HistorySystem.Entries.Count;
            Actor Pick() => KingdomAdminSystem.SelectChiefCandidate(kingdom, state.AppointmentRoute,
                KingdomChiefRole.ChiefScientist, state.ChiefCulturalOfficerActorId);
            bool local = Pick() == localCandidate;
            capitalCandidate.stats["intelligence"] = 600f;
            bool capital = Pick() == capitalCandidate;
            capitalCandidate.stats["intelligence"] = 400f;
            bool readOnly = mod.HistorySystem.Entries.Count == before;
            nodes.Add(CivNodeLibrary.CoreScholarshipId);
            system.RefreshOfficers(kingdom, year);
            var terms = mod.HistorySystem.FindTerms(actorId: localCandidate.getID(), cityId: city.getID()).ToArray();
            bool nominated = terms.Length == 1 && terms[0].Office.RecommenderId == leader.getID()
                && state.ChiefScientistActorId == localCandidate.getID();
            Add(local && capital && readOnly && nominated ? "PASS" : "FAIL", "governance/multi-city",
                $"Local={local}, capital={capital}, read-only={readOnly}, nominated={nominated}, cities={kingdom.cities.Count}");

            system.TrySetAppointmentRoute(kingdom, AppointmentRoute.MeritExam, true);
            system.TrySetAppointmentRoute(kingdom, AppointmentRoute.RoyalFirst, false);
            var heir = SpawnAdultCommoner(kingdom.capital, 20, 20, 20);
            kingdom.capital.setLeader(heir, true);
            _formerKingId = kingdom.king?.getID() ?? -1L;
            kingdom.removeKing();
            kingdom.data.royal_clan_id = -1L;
            kingdom.data.timer_new_king = 0f;
            _beforeSuccession = mod.HistorySystem.Entries.Count;
            _targetYear = year + 5;
            Config.setWorldSpeed("x5");
            Config.paused = false;
            Next(Stage.WaitSuccession);
        }

        private static void StepWaitSuccession()
        {
            var kingdom = World.world.kingdoms.get(_targetKingdomId);
            if (kingdom?.king == null && Date.getCurrentYear() < _targetYear) return;
            Config.paused = true;
            if (kingdom?.king == null) { Fail("governance/succession", "No native successor within five years."); return; }
            var king = kingdom.king;
            var state = ModClass.I.KingdomAdminManager.Get(kingdom);
            var events = ModClass.I.HistorySystem.Entries.Skip(_beforeSuccession).Where(entry => entry.MatchesKingdom(_targetKingdomId)).ToArray();
            var terms = events.Where(entry => entry.Office?.Role == OfficeRole.King).ToArray();
            var decisions = events.Where(entry => entry.DetailText == "king").ToArray();
            bool signed = decisions.All(entry => entry.DecisionMakerId == king.getID() && entry.DecisionMakerName == king.getName());
            bool valid = king.getID() != _formerKingId && terms.Length == 1 && terms[0].Office.ActorId == king.getID()
                && state.LastDecisionKingId == king.getID() && state.LastNobleDecisionYear == terms[0].Year
                && state.ManualEnnoblementLocked && state.EnnoblementRule == EnnoblementRule.OnAppointment;
            Add(decisions.Length == 0 ? "INFO" : signed ? "PASS" : "FAIL", "governance/signature", $"King={king.getID()}, changes={decisions.Length}");
            Add(valid ? "PASS" : "FAIL", "governance/succession",
                $"Native succession={_formerKingId}->{king.getID()}, terms={terms.Length}, reviewed={state.LastDecisionKingId}, lock={state.ManualEnnoblementLocked}");
            WriteReportAndQuit();
        }
    }
}
#endif
