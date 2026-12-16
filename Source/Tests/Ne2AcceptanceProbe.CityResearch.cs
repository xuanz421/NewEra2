#if NE2_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using NewEra2.Books;
using NewEra2.CityResearch;
using NewEra2.Civilization;
using NewEra2.Core;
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
            CheckResearchAndDecay(city);
            CheckCityBooks(city);
            Next(Stage.OpenCityTechnologyCz);
        }

        private static void CheckCitySlots(City city)
        {
            _secondaryCityId = city.getID();
            var mod = ModClass.I;
            var research = mod.CityTechnologySystem;
            var kingdom = city.kingdom;
            var dev = mod.KingdomAdminManager.Get(kingdom).OwnedDevNodes;
            var civ = mod.CivTreeManager.Get(kingdom.culture).OwnedNodes;
            var originalDev = dev.ToArray();
            var originalCiv = civ.ToArray();
            int population = city.units.Count(actor => actor != null && !actor.isRekt());
            try
            {
                foreach (var node in mod.KingdomDevLibrary.List.Where(node => node.unlocks_second_research_slot))
                    dev.Remove(node.id);
                int withoutDev = research.GetOverview(city).Projects.Count;
                dev.Add("dev_academy_system");
                civ.Remove(CivNodeLibrary.CoreSilverId);
                int withoutCulture = research.GetOverview(city).Projects.Count;
                var pending = new Stack<NodeDefinition>(mod.Nodes.Get("dev_academy_system").Requirements);
                var visited = new HashSet<NodeDefinition>();
                while (pending.Count > 0)
                {
                    var requirement = pending.Pop();
                    if (!visited.Add(requirement)) continue;
                    if (requirement.System == NodeSystemKind.Civilization) civ.Add(requirement.Id);
                    foreach (var upstream in requirement.Requirements) pending.Push(upstream);
                }
                int threshold = CityTechnologySystem.DefaultSecondSlotPopulation;
                int belowThreshold = research.SlotCount(city, threshold - 1);
                int atThreshold = research.SlotCount(city, threshold);
                int observed = research.GetOverview(city, out int overviewPopulation).Projects.Count;
                bool ok = overviewPopulation == population && withoutDev == 1 && withoutCulture == 1 && belowThreshold == 1 && atThreshold == 2
                    && observed == (population >= threshold ? 2 : 1);
                Add(ok ? "PASS" : "FAIL", "city/slot-gates",
                    $"No development={withoutDev}, no Silver culture={withoutCulture}, below population threshold={belowThreshold}, at threshold={atThreshold}, live population={population}, overview population={overviewPopulation}, overview slots={observed}");
            }
            finally
            {
                dev.Clear();
                dev.UnionWith(originalDev);
                civ.Clear();
                civ.UnionWith(originalCiv);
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
            var civ = mod.CivTreeManager.Get(kingdom.culture).OwnedNodes;
            int year = Date.getCurrentYear();
            var originalDev = dev.ToArray();
            var originalCiv = civ.ToArray();
            try
            {
                dev.Clear();
                dev.Add("dev_tent_plan");
                dev.Add("dev_camp_well_plan");
                dev.Add("dev_farmland_plan");
                dev.Add("dev_fishing_craft");
                dev.Add("dev_wood_wpn_plan");
                dev.Add("dev_hide_bone_plan");
                state.Learned.Clear();
                state.Slots.Clear();
                // Pre-learn trivial zero-dev initial follow-ups so LocalCrafts (tech_mine_timbering) is the sole candidate
                state.Learned["tech_field_ditches"] = year;
                state.Learned["tech_crop_schedule"] = year;
                state.Learned["tech_farm_management"] = year;
                state.Learned["tech_sanitation"] = year;
                state.Learned["tech_mine"] = year;
                state.Learned["tech_house_1"] = year;
                state.Learned["tech_hall_1"] = year;
                state.LastYear = year - 2;
                bool blockedBeforeDevelopment = !research.IsEligible(city, state, crafts, year);
                dev.Add("dev_quarrying");
                dev.Add("dev_mine_plan");
                dev.Add("dev_copper_picks");
                AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreTimberHearthId);
                AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreStoneCopperId);
                bool blockedBeforeLocal = !research.IsEligible(city, state, field, year);
                research.ProcessCityYear(city, year - 1);
                var first = research.GetOverview(city).Projects[0];
                bool completedFirstYear = state.Learned.TryGetValue(LocalCrafts, out int learnedYear) && learnedYear == year - 1;
                bool advanced = state.AnnualExperience > 0f && (completedFirstYear || (first.TechnologyId == LocalCrafts
                    && first.Experience > 0f && first.Experience < first.RequiredExperience));
                research.ProcessCityYear(city, year - 1);
                var duplicate = research.GetOverview(city).Projects[0];
                bool once = duplicate.TechnologyId == first.TechnologyId && Approximately(duplicate.Experience, first.Experience)
                    && (!completedFirstYear || state.Learned.TryGetValue(LocalCrafts, out int duplicateYear) && duplicateYear == learnedYear);
                Add(advanced && once ? "PASS" : "FAIL", "city/yearly-research",
                    $"Draw={first.TechnologyId}; spent XP={first.Experience:0.##}/{first.RequiredExperience:0.##}; completed in one year={completedFirstYear}; annual XP={state.AnnualExperience:0.##}; duplicate year unchanged={once}");
                if (!completedFirstYear)
                {
                    state.Slots[0] = new CityResearchSlot { TechnologyId = LocalCrafts, Experience = crafts.BaseCost - 0.01f };
                    research.ProcessCityYear(city, year);
                }
                float gainMult = mod.KingdomInstitutions.GetTechGainMultiplier(kingdom);
                float tagMult = mod.CivTreeSystem.GetTagMultiplier(city.culture, crafts.Tags);
                bool completed = state.Learned.TryGetValue(LocalCrafts, out learnedYear) && learnedYear == (completedFirstYear ? year - 1 : year)
                    && Approximately(research.GetNumericalEffect(city, LocalCrafts), crafts.LocalEffect * gainMult * tagMult);
                dev.Add("dev_house_1_plan");
                dev.Add("dev_hall_1_plan");
                dev.Add("dev_house_2_plan");
                dev.Add("dev_bronze_picks");
                dev.Add("dev_iron_survey");
                dev.Add("dev_ore_grading");
                AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreFarmingWaterId);
                AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreBronzeArmsId);
                bool fieldUnlocked = research.IsEligible(city, state, field, year);
                civ.Remove(CivNodeLibrary.CoreIronForgingId);
                bool ironGate = !research.IsEligible(city, state, ore, year);
                AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreIronForgingId);
                bool oreUnlocked = research.IsEligible(city, state, ore, year);
                Add(blockedBeforeDevelopment && blockedBeforeLocal && completed && fieldUnlocked && ironGate && oreUnlocked ? "PASS" : "FAIL",
                    "city/layered-research", $"Missing development blocks={blockedBeforeDevelopment}; missing city knowledge blocks={blockedBeforeLocal}; completion={completed}; housing unlocked={fieldUnlocked}; IronForging blocks/unlocks={ironGate}/{oreUnlocked}");

                state.Learned[OreProcessing] = year;
                civ.Remove(CivNodeLibrary.CoreIronForgingId);
                research.PrepareCultureFeedback(year);
                float feedback = research.GetCultureFeedback(kingdom.culture, CivNodeLibrary.CoreIronForgingId);
                float unrelated = research.GetCultureFeedback(kingdom.culture, CivNodeLibrary.CoreImperiumId);
                state.Learned[OreProcessing] = year - ore.DecayYears;
                research.PrepareCultureFeedback(year);
                float expiredFeedback = research.GetCultureFeedback(kingdom.culture, CivNodeLibrary.CoreIronForgingId);
                Add(Approximately(feedback, 2f) && Approximately(unrelated, 1f) && Approximately(expiredFeedback, 1f) ? "PASS" : "FAIL",
                    "city/culture-feedback", $"Unowned prerequisite={feedback:0.##}x, unrelated node={unrelated:0.##}x, expired research={expiredFeedback:0.##}x");
                state.Learned.Remove(OreProcessing);
                AddCivWithAncestors(mod.Nodes, civ, CivNodeLibrary.CoreIronForgingId);
                state.Learned[LocalCrafts] = year - crafts.DecayYears + 1;
                bool beforeBoundary = Approximately(research.GetNumericalEffect(city, LocalCrafts), crafts.LocalEffect * gainMult * tagMult);
                state.Learned[LocalCrafts]--;
                bool atBoundary = Approximately(research.GetNumericalEffect(city, LocalCrafts), 0f);
                dev.Remove("dev_copper_picks");
                state.LastYear = year - 1;
                research.ProcessCityYear(city, year);
                bool removed = !state.Learned.ContainsKey(LocalCrafts);
                dev.Add("dev_copper_picks");
                state.Slots[0] = new CityResearchSlot { TechnologyId = LocalCrafts, Experience = crafts.BaseCost * 0.4f };
                Add(beforeBoundary && atBoundary && removed ? "PASS" : "FAIL", "city/decay",
                    $"Live until the preceding year={beforeBoundary}; effect zero at expiry={atBoundary}; removed by annual processing={removed}");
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
            var local = FindBook(capital, BookSection.Local, LocalCrafts);
            bool completed = local != null && local.Kind == BookKind.Technology && local.Source == BookSource.LocalWriting
                && local.Volumes.Count == 1 && local.Volumes[0].OriginCityId == capital.getID()
                && local.Volumes[0].OriginKingdomId == capital.kingdom.getID();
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

            window.tabs.showTab(CityTechnologyPanel.TabName);
            panel.Refresh();
            if (!panel.isActiveAndEnabled || window.GetComponent<CityWindow>()?.meta_object != city)
            {
                Add("FAIL", "ui/city-technology-cz", "The selected city's technology tab is not active.");
                Next(Stage.SaveWorld);
                return;
            }

            Next(Stage.CaptureCityTechnologyCz);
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
            bool owner = city != null && !city.isRekt() && city.kingdom?.getID() == _technologyCityOwnerId;
            bool projects = research.Projects.Count == _savedCityResearch.Projects.Count && research.Projects.Zip(_savedCityResearch.Projects,
                (a, b) => a.TechnologyId == b.TechnologyId && Approximately(a.Experience, b.Experience)
                    && Approximately(a.RequiredExperience, b.RequiredExperience)).All(match => match);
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
