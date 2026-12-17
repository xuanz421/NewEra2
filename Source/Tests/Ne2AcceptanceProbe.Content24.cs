#if NE2_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NeoModLoader.General;
using NewEra2.CityResearch;
using NewEra2.Civilization;
using NewEra2.Core;
using NewEra2.Gameplay;
using NewEra2.History;
using NewEra2.KingdomManagement;
using NewEra2.Patch;
using NewEra2.UI;

namespace NewEra2.Tests
{
    internal static partial class Ne2AcceptanceProbe
    {
        private static string _historyLedgerCzPath;
        private static long _officeActorId;
        private static long _officeClanId;
        private static int _savedLedgerSize;

        private static void StepCheckContent24()
        {
            var mod = ModClass.I;
            var kingdom = ResolveTargetKingdom();
            var culture = kingdom?.culture ?? (_targetCultureId >= 0 ? World.world?.cultures?.get(_targetCultureId) : null);
            var city = kingdom?.capital;
            if (mod == null || kingdom == null || culture == null || city == null)
            {
                Add("FAIL", "content24/fixture", "Missing kingdom/culture/city for Plan 2.4 checks.");
                Next(Stage.SaveWorld);
                return;
            }

            CheckContent24LocalizationCoverage(mod);
            CheckContent24EraAndDivide(mod, culture);
            CheckContent24GovernanceAndMgt(mod, kingdom, city);
            CheckContent24PermitsBooksAndSpecialWeapons(mod, kingdom, culture, city);
            CheckContent24DualTrackHistory(mod, kingdom, culture, city);
            CheckOfficeTerms(mod, kingdom, city);

            _historyLedgerCzPath = Path.ChangeExtension(_reportPath, ".history-ledger-cz.png");
            Next(Stage.OpenHistoryLedgerCz);
        }

        private static void StepOpenHistoryLedgerCz()
        {
            if (ScrollWindow.isAnimationActive()) return;
            var kingdom = ResolveTargetKingdom();
            if (_settleFrames == 0)
            {
                LocalizedTextManager.instance.setLanguage("cz");
                KingdomDepartmentsWindow.Open(kingdom, KingdomDepartmentIds.AdminCenter);
                _settleFrames++;
                return;
            }
            if (_settleFrames == 1)
            {
                KingdomDepartmentsWindow.Instance.SelectAdminSubPanel(AdminSubPanel.History);
                _settleFrames++;
                return;
            }
            int expected = ModClass.I.HistorySystem.Entries.Count(entry => entry.MatchesKingdom(kingdom.getID()) && entry.SubCategory != "clan_succession");
            int visible = Ne2HistoryLedgerWindow.Instance.VisibleEntryCount;
            Add(expected > 0 && visible == expected ? "PASS" : "FAIL", "kingdom/history-scope", $"Kingdom entries={visible}/{expected}");
            var win = Ne2HistoryLedgerWindow.Instance;
            bool opened = win != null && win.VisibleEntryCount >= 3;
            Add(opened ? "PASS" : "FAIL", "content24/history-ledger-ui",
                $"LedgerOpened={win != null}, VisibleEntries={win?.VisibleEntryCount ?? 0}");
            Next(Stage.CaptureHistoryLedgerCz);
        }

        private static void CheckOfficeTerms(ModClass mod, Kingdom kingdom, City city)
        {
            var history = mod.HistorySystem;
            var admin = mod.KingdomAdminManager.Get(kingdom);
            var system = mod.KingdomAdminSystem;
            var nodes = mod.CivTreeManager.Get(kingdom.culture).OwnedNodes;
            int year = Date.getCurrentYear();
            var candidate = SpawnAdultCommoner(city, 15, 12, 12);
            float intelligence = candidate.stats["intelligence"];
            candidate.stats["intelligence"] = 200f;
            _officeActorId = candidate.getID();
            nodes.Remove(CivNodeLibrary.CoreScholarshipId);
            system.RefreshOfficers(kingdom, year);
            nodes.Add(CivNodeLibrary.CoreScholarshipId);
            float vacant = mod.KingdomInstitutions.GetTechGainMultiplier(kingdom);
            int before = history.Entries.Count;
            int messages = history.WorldLogBroadcastCount;
            var selected = KingdomAdminSystem.SelectChiefCandidate(kingdom, admin.AppointmentRoute,
                KingdomChiefRole.ChiefScientist, admin.ChiefCulturalOfficerActorId);
            mod.KingdomDepartmentProvider.BuildSnapshot(kingdom);
            bool preview = selected == candidate && history.Entries.Count == before && !candidate.hasClan();
            system.RefreshOfficers(kingdom, year);
            system.RefreshOfficers(kingdom, year);
            mod.KingdomDepartmentProvider.BuildSnapshot(kingdom);
            float staffed = mod.KingdomInstitutions.GetTechGainMultiplier(kingdom);
            _officeClanId = candidate.clan?.getID() ?? -1L;
            var term = history.FindTerms(actorId: _officeActorId).SingleOrDefault();
            bool once = term != null && history.Entries.Count == before + 1 && history.WorldLogBroadcastCount == messages
                && term.Office.Role == OfficeRole.ChiefScientist && !term.Office.EndYear.HasValue && term.Year == year;
            bool linked = _officeClanId >= 0 && candidate.clan.getChief() == candidate && term?.Office.FoundedClan == true
                && term.Office.ClanFoundedYear == year
                && history.FindTerms(cityId: city.getID(), clanId: _officeClanId, kingdomId: kingdom.getID()).SingleOrDefault() == term;
            bool active = admin.ChiefScientistActorId == _officeActorId && staffed > vacant;
            Add(once && preview && linked && active ? "PASS" : "FAIL", "office/chief-appointment",
                $"Preview safe={preview}, single event={once}, founded and linked={linked}, academy={vacant:0.###}->{staffed:0.###}, active={active}");

            nodes.Remove(CivNodeLibrary.CoreScholarshipId);
            system.RefreshOfficers(kingdom, year);
            bool closed = term?.Office.EndYear == year && admin.ChiefScientistActorId == -1 && history.Entries.Count == before + 1;
            nodes.Add(CivNodeLibrary.CoreScholarshipId);
            system.RefreshOfficers(kingdom, year);
            candidate.stats["intelligence"] = intelligence;
            var terms = history.FindTerms(actorId: _officeActorId).ToArray();
            bool returned = terms.Length == 2 && terms[0] == term && !terms[1].Office.EndYear.HasValue
                && !terms[1].Office.FoundedClan && terms[1].Office.ClanId == _officeClanId;
            bool cultural = history.FindTerms(kingdomId: kingdom.getID()).Count(entry => entry.Office.Role == OfficeRole.ChiefCulturalOfficer
                && !entry.Office.EndYear.HasValue && entry.Office.ActorId == admin.ChiefCulturalOfficerActorId) == 1;
            Add(closed && returned && cultural ? "PASS" : "FAIL", "office/vacancy-and-return",
                $"Closed in place={closed}, same-year reappointment={returned}, cultural officer unchanged={cultural}");

            var leader = SpawnAdultCommoner(city, 10, 10, 10);
            var lastRuler = kingdom.data.past_rulers?.LastOrDefault();
            var royal = history.FindTerms(kingdomId: kingdom.getID()).LastOrDefault(entry => entry.Office.Role == OfficeRole.King);
            bool king = lastRuler != null && royal != null && royal.Office.ActorId == lastRuler.id
                && (kingdom.king == null ? royal.Office.EndYear.HasValue : !royal.Office.EndYear.HasValue && royal.Office.ActorId == kingdom.king.getID());
            if (kingdom.king == null) kingdom.setKing(SpawnAdultCommoner(city, 10, 10, 10));
            king &= history.FindTerms(kingdomId: kingdom.getID()).Count(entry => entry.Office.Role == OfficeRole.King
                && !entry.Office.EndYear.HasValue && entry.Office.ActorId == kingdom.king.getID()) == 1;
            city.setLeader(leader, true);
            city.setLeader(leader, false);
            if (kingdom.king != null) city.setLeader(kingdom.king, true);
            var local = history.FindTerms(actorId: leader.getID(), cityId: city.getID()).SingleOrDefault();
            bool appointed = city.leader == leader && local?.Office.Role == OfficeRole.CityLeader && !local.Office.EndYear.HasValue;
            city.removeLeader();
            bool ended = local?.Office.EndYear == year && history.FindTerms(actorId: leader.getID()).Count() == 1;
            Add(king && appointed && ended ? "PASS" : "FAIL", "office/native-rulers",
                $"Native king={king}, actual city leader only={appointed}, removal closed one term={ended}");
        }

        private static void VerifyOfficeReload(Kingdom kingdom)
        {
            var history = ModClass.I.HistorySystem;
            int count = history.Entries.Count;
            string extra = string.Join(",", history.Entries.Skip(_savedLedgerSize).Select(entry => entry.TitleKey));
            var terms = history.FindTerms(actorId: _officeActorId, kingdomId: kingdom.getID(), clanId: _officeClanId).ToArray();
            bool retained = count == _savedLedgerSize && terms.Length == 2 && terms[0].Office.FoundedClan
                && terms[0].Office.EndYear == terms[1].Year && !terms[1].Office.EndYear.HasValue;
            ModClass.I.KingdomAdminSystem.RefreshOfficers(kingdom, Date.getCurrentYear());
            bool stable = history.Entries.Count == count && history.FindTerms(actorId: _officeActorId).Count() == 2;
            Add(retained && stable ? "PASS" : "FAIL", "persistence/office-terms",
                $"Ledger={count}/{_savedLedgerSize}, linked terms={terms.Length}, retained={retained}, refresh stable={stable}, additional entries={extra}");
        }

        private static void CheckContent24LocalizationCoverage(ModClass mod)
        {
            int missingCz = CountMissingLocales(mod, "cz", out string sampleCz);
            int missingEn = CountMissingLocales(mod, "en", out string sampleEn);
            LocalizedTextManager.instance.setLanguage("cz");
            bool ok = missingCz == 0 && missingEn == 0;
            Add(ok ? "PASS" : "FAIL", "content24/locales-318",
                $"MissingCz={missingCz} ({sampleCz}), MissingEn={missingEn} ({sampleEn}), TotalNodes={mod.Nodes.Count}");
        }

        private static int CountMissingLocales(ModClass mod, string lang, out string firstMissing)
        {
            LocalizedTextManager.instance.setLanguage(lang);
            int missing = 0;
            string sample = "none";
            void Check(string key)
            {
                if (!LM.Has(key))
                {
                    if (missing == 0) sample = key;
                    missing++;
                }
            }

            Check("ne2.status.locked");
            Check("ne2.status.needs_office");
            Check("ne2.admin.sub_policy_officials");
            foreach (var tag in mod.NodeTags.List) Check(tag.LocaleKey);
            foreach (var n in mod.CivNodeLibrary.list) { Check(n.NameKey); Check(n.DescKey); }
            foreach (var p in mod.KingdomDevLibrary.Paths.List) Check(p.getLocaleID());
            foreach (var d in mod.KingdomDevLibrary.List) { Check(d.getLocaleID()); Check(d.getDescriptionID()); }
            foreach (var g in mod.KingdomMgtLibrary.Groups) Check(g.LocaleKey);
            foreach (var m in mod.KingdomMgtLibrary.Nodes) { Check(m.NameKey); Check(m.DescKey); }
            foreach (string codex in CityTechnologyLibrary.AllCodexGroups) Check("ne2_" + codex + "_name");
            foreach (var t in mod.CityTechnologies.Technologies) { Check("ne2_tech_" + t.Id + "_name"); Check("ne2_tech_" + t.Id + "_desc"); }
            firstMissing = sample;
            return missing;
        }

        private static void CheckContent24EraAndDivide(ModClass mod, Culture culture)
        {
            var state = mod.CivTreeManager.Get(culture);
            int origEra = state.EraLevel;
            int origNextYr = state.NextEraEligibleYear;
            float origScore = state.LastCivScore;
            var origAmps = new Dictionary<string, float>(state.TagAmplifiers);
            var origTitles = new List<string>(state.EraTitleHistory);
            var origSampled = new HashSet<string>(state.EraSampledNodes);
            var origOwned = new HashSet<string>(state.OwnedNodes);

            try
            {
                state.EraLevel = 0;
                state.NextEraEligibleYear = 0;
                state.TagAmplifiers.Clear();
                state.EraTitleHistory.Clear();
                state.EraSampledNodes.Clear();
                state.OwnedNodes.Add(CivNodeLibrary.CoreTimberHearthId);
                state.OwnedNodes.Add(CivNodeLibrary.CoreStoneCopperId);
                state.OwnedNodes.Add(CivNodeLibrary.CoreSteelCraftId);
                state.LastCivScore = 300f;

                bool era1 = CivEraSystem.TryAdvanceEra(mod.CivNodeLibrary, state, 100, mod.CivTreeSystem.EraTitleResolver,
                    out int lvl1, out string title1, out var delta1);
                state.NextEraEligibleYear = 0;
                state.LastCivScore = 400f;
                bool era2 = CivEraSystem.TryAdvanceEra(mod.CivNodeLibrary, state, 125, mod.CivTreeSystem.EraTitleResolver,
                    out int lvl2, out string title2, out var delta2);

                bool titlesUnique = era1 && era2 && lvl1 == 1 && lvl2 == 2
                    && !string.IsNullOrEmpty(title1) && !string.IsNullOrEmpty(title2) && title1 != title2
                    && LM.Has(title1) && LM.Has(title2);

                // Soft specialization gate & 1.8^k cost scaling
                var forge = mod.CivNodeLibrary.Get(CivNodeLibrary.SpecDivineForgeId);
                var mech = mod.CivNodeLibrary.Get(CivNodeLibrary.SpecWondrousMechId);
                state.TagAmplifiers[NodeTagLibrary.Smelting] = 0.25f;
                state.TagAmplifiers[NodeTagLibrary.Engineering] = 0.25f;
                var gate0 = CivEraSystem.EvaluateSpecializationGate(mod.CivNodeLibrary, state, forge);
                state.OwnedNodes.Add(forge.id);
                var gate1 = CivEraSystem.EvaluateSpecializationGate(mod.CivNodeLibrary, state, mech);
                bool specGateOk = gate0.IsEligible && gate1.EffectiveXpCost > mech.BaseCost * 1.75f;

                // Trigger real native culture_divide hook (Culture.cloneAndEvolveOnomastics -> PatchCulture)
                bool divideOk = false;
                if (culture.units.Count > 0)
                {
                    var founder = culture.units[0];
                    var childCulture = World.world.cultures.newCulture(founder, false);
                    if (childCulture != null)
                    {
                        childCulture.cloneAndEvolveOnomastics(culture);
                        var childState = mod.CivTreeManager.Get(childCulture);
                        divideOk = childState != null
                            && !childState.OwnedNodes.Contains(forge.id)
                            && childState.EraLevel == 0
                            && childState.TagAmplifiers.Count == 0
                            && childState.NextEraEligibleYear > Date.getCurrentYear();
                        founder.setCulture(culture);
                        World.world.cultures.removeObject(childCulture);
                    }
                }

                Add(titlesUnique && specGateOk && divideOk ? "PASS" : "FAIL", "content24/era-spec-divide",
                    $"Era1={title1}, Era2={title2}, SpecCost0={gate0.EffectiveXpCost:0}, SpecCost1={gate1.EffectiveXpCost:0}, DivideOk={divideOk}");
            }
            finally
            {
                state.EraLevel = origEra;
                state.NextEraEligibleYear = origNextYr;
                state.LastCivScore = origScore;
                state.TagAmplifiers.Clear();
                foreach (var p in origAmps) state.TagAmplifiers[p.Key] = p.Value;
                state.EraTitleHistory.Clear();
                state.EraTitleHistory.AddRange(origTitles);
                state.EraSampledNodes.Clear();
                state.EraSampledNodes.UnionWith(origSampled);
                state.OwnedNodes.Clear();
                state.OwnedNodes.UnionWith(origOwned);
                state.InvalidateContinuousCache();
                state.SaveTo(culture);
            }
        }

        private static void CheckContent24GovernanceAndMgt(ModClass mod, Kingdom kingdom, City city)
        {
            var adminSys = mod.KingdomAdminSystem;
            var state = mod.KingdomAdminManager.Get(kingdom);
            var owned = mod.CivTreeManager.Get(kingdom.culture).OwnedNodes;
            var origOwned = new HashSet<string>(owned);
            var origApp = state.AppointmentRoute;
            var origEnn = state.EnnoblementRule;
            bool origAppLocked = state.ManualAppointmentLocked;
            bool origEnnLocked = state.ManualEnnoblementLocked;

            try
            {
                owned.Add(CivNodeLibrary.CoreScriptRitesId);
                owned.Add(CivNodeLibrary.CoreBureaucracyId);

                bool clanAppSet = adminSys.TrySetAppointmentRoute(kingdom, AppointmentRoute.ClanRecommendation, true);
                bool meritAppSet = adminSys.TrySetAppointmentRoute(kingdom, AppointmentRoute.MeritExam, true);
                bool ennSet = adminSys.TrySetEnnoblementRule(kingdom, EnnoblementRule.OnTenure, true);
                bool loyaltyRegistered = AssetManager.loyalty_library.get(Ne2KingdomGovernanceLoyalty.LoyaltyAssetId) != null;

                bool ok = clanAppSet && meritAppSet && ennSet && loyaltyRegistered && mod.KingdomMgtLibrary.Groups.Count == 3;
                Add(ok ? "PASS" : "FAIL", "content24/mgt-3-groups",
                    $"ClanApp={clanAppSet}, MeritApp={meritAppSet}, EnnTenure={ennSet}, LoyaltyAsset={loyaltyRegistered}, Groups={mod.KingdomMgtLibrary.Groups.Count}");
            }
            finally
            {
                owned.Clear();
                owned.UnionWith(origOwned);
                state.AppointmentRoute = origApp;
                state.ManualAppointmentLocked = origAppLocked;
                state.EnnoblementRule = origEnn;
                state.ManualEnnoblementLocked = origEnnLocked;
                state.SaveTo(kingdom);
            }
        }

        private static void CheckContent24PermitsBooksAndSpecialWeapons(ModClass mod, Kingdom kingdom, Culture culture, City city)
        {
            var techSys = mod.CityTechnologySystem;
            var cityState = techSys.GetState(city);
            var adminState = mod.KingdomAdminManager.Get(kingdom);
            var civState = mod.CivTreeManager.Get(culture);

            var origLearned = new Dictionary<string, int>(cityState.Learned);
            var origDev = new HashSet<string>(adminState.OwnedDevNodes);
            var origCiv = new HashSet<string>(civState.OwnedNodes);
            int year = Date.getCurrentYear();

            try
            {
                // 1. Initial grants + BuildOrder permit gate
                cityState.Learned.Clear();
                techSys.EnsureInitialGrants(city, cityState, year);
                bool initialOk = techSys.HasPermit(city, "tech_shelter") && techSys.HasPermit(city, "tech_hide_bone_gear");
                var orderHouse5 = new BuildOrder { id = "order_house_4", upgrade = false };
                bool house5BlockedBefore = !Ne2BuildingRules.CanUseOrder(orderHouse5, city);
                cityState.Learned["tech_house_5"] = year;
                bool house5AllowedAfter = Ne2BuildingRules.CanUseOrder(orderHouse5, city);

                // 2. BookType writing gate
                var actor = city.units.FirstOrDefault(unit => unit != null && !unit.isRekt() && unit.city == city && unit.kingdom == kingdom);
                civState.OwnedNodes.Remove(CivNodeLibrary.CoreScriptRitesId);
                civState.OwnedNodes.Remove(CivNodeLibrary.CoreScholarshipId);
                cityState.Learned["tech_library"] = year;
                bool fableBlocked = actor?.city == city && techSys.HasPermit(city, "tech_library")
                    && !Ne2KnowledgeRules.CanWriteAnyBook(actor) && !Ne2KnowledgeRules.CanWriteBookType(actor, "fable");
                civState.OwnedNodes.Add(CivNodeLibrary.CoreScriptRitesId);
                bool fableAllowed = actor != null && Ne2KnowledgeRules.CanWriteBookType(actor, "fable");
                bool mathBlocked = actor != null && !Ne2KnowledgeRules.CanWriteBookType(actor, "mathbook");
                civState.OwnedNodes.Add(CivNodeLibrary.CoreScholarshipId);
                bool mathAllowed = actor != null && Ne2KnowledgeRules.CanWriteBookType(actor, "mathbook");

                // 3. Special weapon 3-tier quota + live dominant-culture civ_spec_* check
                var blasterAsset = AssetManager.items.get("alien_blaster");
                var shotgunAsset = AssetManager.items.get("shotgun");
                var druidAsset = AssetManager.items.get("druid_staff");

                civState.OwnedNodes.Add(CivNodeLibrary.SpecArcaneStavesId);
                civState.OwnedNodes.Add(CivNodeLibrary.SpecWondrousMechId);
                adminState.OwnedDevNodes.Add("dev_spec_druid_staff_plan");
                adminState.OwnedDevNodes.Add("dev_spec_shotgun_plan");
                adminState.OwnedDevNodes.Add("dev_spec_blaster_plan");
                cityState.Learned["tech_spec_arcane_workshop"] = year;
                cityState.Learned["tech_spec_mech_workshop"] = year;
                cityState.Learned["tech_spec_druid_staff"] = year;
                cityState.Learned["tech_spec_shotgun_craft"] = year;
                cityState.Learned["tech_spec_blaster_craft"] = year;

                int qDruid = Ne2EquipmentRules.ComputeKingdomSpecialWeaponQuota(kingdom, Ne2EquipmentRules.SpecialWeapons["druid_staff"]);
                int qShotgun = Ne2EquipmentRules.ComputeKingdomSpecialWeaponQuota(kingdom, Ne2EquipmentRules.SpecialWeapons["shotgun"]);
                int qBlaster = Ne2EquipmentRules.ComputeKingdomSpecialWeaponQuota(kingdom, Ne2EquipmentRules.SpecialWeapons["alien_blaster"]);
                bool canBlasterWithSpec = Ne2EquipmentRules.CanCraft(blasterAsset, city);

                // Losing civ_spec_wondrous_mech on dominant culture immediately blocks new blaster crafting
                civState.OwnedNodes.Remove(CivNodeLibrary.SpecWondrousMechId);
                bool blockedWithoutSpec = !Ne2EquipmentRules.CanCraft(blasterAsset, city);

                bool ok = initialOk && house5BlockedBefore && house5AllowedAfter
                    && fableBlocked && fableAllowed && mathBlocked && mathAllowed
                    && qDruid == 3 && qShotgun == 2 && qBlaster == 1
                    && canBlasterWithSpec && blockedWithoutSpec;
                Add(ok ? "PASS" : "FAIL", "content24/permits-books-quotas",
                    $"Initial={initialOk}, BuildGate={house5BlockedBefore}/{house5AllowedAfter}, BookGate={fableBlocked}/{fableAllowed}/{mathBlocked}/{mathAllowed}, Quotas={qDruid}/{qShotgun}/{qBlaster}, SpecLiveCheck={canBlasterWithSpec}/{blockedWithoutSpec}");
            }
            finally
            {
                cityState.Learned.Clear();
                foreach (var p in origLearned) cityState.Learned[p.Key] = p.Value;
                adminState.OwnedDevNodes.Clear();
                adminState.OwnedDevNodes.UnionWith(origDev);
                civState.OwnedNodes.Clear();
                civState.OwnedNodes.UnionWith(origCiv);
                cityState.Save(city);
                adminState.SaveTo(kingdom);
                civState.SaveTo(culture);
            }
        }

        private static void CheckContent24DualTrackHistory(ModClass mod, Kingdom kingdom, Culture culture, City city)
        {
            var history = mod.HistorySystem;
            int wlBefore = history.WorldLogBroadcastCount;
            int ledgerBefore = history.Entries.Count;
            int year = Date.getCurrentYear();

            // Ordinary civ node: ledger ONLY, must NOT trigger native WorldLog
            history.OnCivNodeCompleted(culture, mod.CivNodeLibrary.Get("civ_shelter_weaving"), year);
            bool ordinaryNoSpam = history.WorldLogBroadcastCount == wlBefore && history.Entries.Count == ledgerBefore + 1;

            // Core civ node: triggers BOTH ledger AND native WorldLog
            history.OnCivNodeCompleted(culture, mod.CivNodeLibrary.Get(CivNodeLibrary.CoreTimberHearthId), year);
            bool coreBroadcast = history.WorldLogBroadcastCount == wlBefore + 1;

            // Era advancement: triggers BOTH ledger AND native WorldLog
            history.OnCultureEraAdvanced(culture, 1, "ne2.era_title.balanced.1", null, year);
            bool eraBroadcast = history.WorldLogBroadcastCount == wlBefore + 2;

            // Dev + Mgt + Tech ledger entries
            history.OnKingdomDevCompleted(kingdom, mod.KingdomDevLibrary.Get("dev_house_1_plan"));
            history.OnManagementChanged(kingdom, KingdomMgtLibrary.GroupAppointmentRoute, "mgt_app_merit", true);
            history.OnCityTechCompleted(city, mod.CityTechnologies.Get("tech_house_1"), year);

            bool ok = ordinaryNoSpam && coreBroadcast && eraBroadcast && history.Entries.Count >= ledgerBefore + 6;
            Add(ok ? "PASS" : "FAIL", "content24/dual-track-history",
                $"OrdinaryNoSpam={ordinaryNoSpam}, CoreWorldLog={coreBroadcast}, EraWorldLog={eraBroadcast}, LedgerEntries={history.Entries.Count}");
        }
    }
}
#endif
