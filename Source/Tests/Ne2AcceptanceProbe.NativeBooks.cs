#if NE2_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using NewEra2.Books;
using NewEra2.UI;

namespace NewEra2.Tests
{
    internal static partial class Ne2AcceptanceProbe
    {
        private static string _cityBooksCzPath;
        private static string _bookTooltipCzPath;
        private static long _savedCompendiumBookId = -1L;
        private static int _savedCompendiumVolumes;
        private static long _savedCompendiumLangId = -1L;
        private static long _savedScatteredEntityId = -1L;

        private static void StepCheckNativeBooks()
        {
            var kingdom = ResolveTargetKingdom();
            var capital = kingdom?.capital;
            var nativeBooks = ModClass.I?.CityBooks as NativeCityBooks;
            if (kingdom == null || capital == null || capital.isRekt() || nativeBooks == null)
            {
                Add("FAIL", "books21/fixture", "Target kingdom, capital, or NativeCityBooks missing.");
                Next(Stage.SaveWorld);
                return;
            }

            if (!EnsureFixtureLibrary(capital))
            {
                Add("INFO", "books21/fixture", "No legal capital library site on this map.");
                Next(Stage.SaveWorld);
                return;
            }

            int baseYear = Date.getCurrentYear() + 30;
            CheckBookEntityAndSlotIsolation(capital, nativeBooks, baseYear);
            CheckBookLanguageAndReading(kingdom, capital, nativeBooks, baseYear + 5);
            CheckMultiVolumeContainersAndBurnEvents(kingdom, capital, nativeBooks, baseYear + 10);
            Next(Stage.OpenCityBooksCz);
        }

        private static void CheckBookEntityAndSlotIsolation(City capital, NativeCityBooks books, int year)
        {
            int vanillaCountBefore = capital.countBooks();
            int buildingSlotsUsedBefore = SumBuildingStoredBooks(capital);

            if (!books.HasVolume(capital, BookSection.Local, LocalCrafts))
            {
                books.QueueTechnology(capital, LocalCrafts, null, 1);
                books.ProcessYear(capital, year + 1);
            }
            books.TryDistribute(capital, capital, "technology:" + LocalCrafts, 0.55f);

            var localSnap = FindBook(capital, BookSection.Local, LocalCrafts);
            var scatteredSnap = FindBook(capital, BookSection.Scattered, LocalCrafts);
            var localEntity = localSnap != null && localSnap.NativeBookId >= 0 ? World.world.books.get(localSnap.NativeBookId) : null;
            var scatteredEntity = scatteredSnap != null && scatteredSnap.NativeBookId >= 0 ? World.world.books.get(scatteredSnap.NativeBookId) : null;

            bool entitiesCreated = localEntity != null && !localEntity.isRekt()
                && scatteredEntity != null && !scatteredEntity.isRekt()
                && localEntity.id != scatteredEntity.id
                && localEntity.data.book_type == Ne2BookTypes.TechSingleId;

            int vanillaCountAfter = capital.countBooks();
            int buildingSlotsUsedAfter = SumBuildingStoredBooks(capital);
            bool slotIsolated = vanillaCountAfter == vanillaCountBefore
                && buildingSlotsUsedAfter == buildingSlotsUsedBefore
                && capital.countBookSlots() > 0;

            bool ok = entitiesCreated && slotIsolated;
            Add(ok ? "PASS" : "FAIL", "books21/entity-and-slot-isolation",
                $"LocalEntity={localEntity?.id ?? -1}, ScatteredEntity={scatteredEntity?.id ?? -1}, VanillaCount={vanillaCountBefore}->{vanillaCountAfter}, BuildingStored={buildingSlotsUsedBefore}->{buildingSlotsUsedAfter}");
        }

        private static void CheckBookLanguageAndReading(Kingdom kingdom, City capital, NativeCityBooks books, int year)
        {
            var localSnap = FindBook(capital, BookSection.Local, LocalCrafts);
            var localEntity = localSnap != null ? World.world.books.get(localSnap.NativeBookId) : null;
            var cityLang = capital.getLanguage() ?? kingdom.getLanguage();
            bool localLangMatch = localEntity != null && cityLang != null && localEntity.getLanguage() == cityLang;

            // Ensure readiness to be read
            if (localEntity != null) localEntity.data.timestamp_read_last_time = -100f;

            bool sameLangReadable = cityLang != null && capital.hasBooksOfLanguage(cityLang)
                && capital.getRandomBookOfLanguage(cityLang) != null;

            // Find a distinct foreign language without magic_words from another spawned civ if present
            Language foreignLang = null;
            if (World.world?.languages != null && cityLang != null)
            {
                foreach (var l in World.world.languages)
                {
                    if (l != null && !l.isRekt() && l.isAlive() && l.id != cityLang.id && !l.hasTrait("magic_words"))
                    {
                        foreignLang = l;
                        break;
                    }
                }
            }

            bool foreignBlockedForReading = true;
            if (foreignLang != null)
            {
                // Ensure no vanilla book in capital already uses foreignLang
                bool hasVanillaForeign = capital.getBooks()
                    .Select(id => World.world.books.get(id))
                    .Any(b => b != null && !b.isRekt() && b.getLanguage() == foreignLang);
                if (!hasVanillaForeign)
                {
                    foreignBlockedForReading = !capital.hasBooksOfLanguage(foreignLang);
                }
            }

            // Administrative numerical / permit settlement must remain completely unblocked regardless of city language
            bool effectUnblocked = ModClass.I.CityTechnologySystem.GetNumericalEffect(capital, LocalCrafts) > 0f;

            bool ok = localLangMatch && sameLangReadable && foreignBlockedForReading && effectUnblocked;
            Add(ok ? "PASS" : "FAIL", "books21/language-and-reading",
                $"LangMatch={localLangMatch}, SameLangReadable={sameLangReadable}, ForeignReadBlocked={foreignBlockedForReading}, EffectUnblocked={effectUnblocked}");
        }

        private static void CheckMultiVolumeContainersAndBurnEvents(Kingdom kingdom, City capital, NativeCityBooks books, int year)
        {
            var mod = ModClass.I;

            // 1. Kingdom Development single-book compendium per DevPath: 2 nodes on "metallurgy" -> 1 Book entity with 2 volumes!
            books.QueueDevelopment(capital, "metallurgy", "dev_stone_wpn_plan", 1);
            books.ProcessYear(capital, year + 1);
            var comp1 = books.GetBooks(capital, BookSection.Local).FirstOrDefault(b => b.Id == "development:metallurgy");
            long compIdBefore = comp1?.NativeBookId ?? -1L;

            books.QueueDevelopment(capital, "metallurgy", "dev_copper_smelt_craft", 1);
            books.ProcessYear(capital, year + 2);
            var comp2 = books.GetBooks(capital, BookSection.Local).FirstOrDefault(b => b.Id == "development:metallurgy");
            var compEntity = comp2 != null && comp2.NativeBookId >= 0 ? World.world.books.get(comp2.NativeBookId) : null;
            var kingdomLang = kingdom.getLanguage() ?? capital.getLanguage();
            bool devCompendiumOk = comp1 != null && comp2 != null
                && compIdBefore >= 0 && comp2.NativeBookId == compIdBefore
                && comp2.Volumes.Count >= 2
                && compEntity != null && !compEntity.isRekt()
                && compEntity.data.book_type == Ne2BookTypes.DevCompendiumId
                && (kingdomLang == null || compEntity.getLanguage() == kingdomLang);

            // 2. City blueprint >3 singles consolidation into 1 local Codex Book entity
            City testCity = _secondaryCityId >= 0 ? World.world.cities.get(_secondaryCityId) : null;
            if (testCity == null || testCity.isRekt() || testCity == capital || !EnsureFixtureLibrary(testCity))
            {
                testCity = capital;
            }

            float prevChance = books.LocalConsolidationChance;
            books.LocalConsolidationChance = 1f;
            int unexpectedConsolidationLosses = 0;
            Action<CityBookLoss> lossWatcher = _ => unexpectedConsolidationLosses++;
            books.BookLoss += lossWatcher;
            bool codexConsolidatedOk;
            long tempCodexEntityId = -1L;
            try
            {
                // Remove any existing tools_test books
                books.QueueTechnology(testCity, "tech_bp_test_1", "tools_test", 1);
                books.QueueTechnology(testCity, "tech_bp_test_2", "tools_test", 1);
                books.QueueTechnology(testCity, "tech_bp_test_3", "tools_test", 1);
                books.ProcessYear(testCity, year + 3);
                var afterThree = books.GetBooks(testCity, BookSection.Local).Where(b => b.GroupId == "tools_test").ToList();
                bool threeSinglesKept = afterThree.Count == 3 && afterThree.All(b => b.Kind == BookKind.Technology && b.NativeBookId >= 0);
                long[] singleEntityIds = afterThree.Select(b => b.NativeBookId).ToArray();

                // 4th volume (> 3) consolidates all 4 into 1 Codex Book entity and retires the 3 single entities
                books.QueueTechnology(testCity, "tech_bp_test_4", "tools_test", 1);
                books.ProcessYear(testCity, year + 4);
                var afterFour = books.GetBooks(testCity, BookSection.Local).Where(b => b.GroupId == "tools_test").ToList();
                var codexSnap = afterFour.Count == 1 ? afterFour[0] : null;
                tempCodexEntityId = codexSnap?.NativeBookId ?? -1L;
                var codexEntity = tempCodexEntityId >= 0 ? World.world.books.get(tempCodexEntityId) : null;
                bool singlesRetired = singleEntityIds.All(id => World.world.books.get(id) == null);

                codexConsolidatedOk = threeSinglesKept
                    && codexSnap != null && codexSnap.Kind == BookKind.Codex && codexSnap.Volumes.Count == 4
                    && codexEntity != null && !codexEntity.isRekt() && codexEntity.data.book_type == Ne2BookTypes.CodexId
                    && singlesRetired
                    && unexpectedConsolidationLosses == 0;
            }
            finally
            {
                books.BookLoss -= lossWatcher;
                books.LocalConsolidationChance = prevChance;
            }

            Add(devCompendiumOk && codexConsolidatedOk ? "PASS" : "FAIL", "books21/multi-volume-containers",
                $"DevCompendiumSameEntity={devCompendiumOk} (id={compIdBefore}, vols={comp2?.Volumes.Count ?? 0}), CodexConsolidation={codexConsolidatedOk}");

            // 3. Partial volume scattering vs external manual World.world.books.burnBook whole-book deletion
            // Test on the 4-volume codex: first scatter ~50% or force 1-volume survival, then externally burnBook!
            var losses = new List<CityBookLoss>();
            books.BookLoss += losses.Add;
            bool burnAndScatterOk = false;
            try
            {
                // Seed live tech & kingdom dev to prove burning a Book never wipes live tech or active kingdom dev
                var cityState = mod.CityTechnologySystem.GetState(capital);
                bool hadOreLive = cityState.Learned.ContainsKey(OreProcessing);
                cityState.Learned[OreProcessing] = Date.getCurrentYear();
                var adminState = mod.KingdomAdminManager.Get(kingdom);
                int devCountBeforeBurn = adminState.OwnedDevNodes.Count;

                // External manual burn on the 4-volume tools_test codex Book entity!
                var codexToBurn = tempCodexEntityId >= 0 ? World.world.books.get(tempCodexEntityId) : null;
                if (codexToBurn != null)
                {
                    World.world.books.burnBook(codexToBurn);
                }

                bool wholeBookCleared = !books.HasVolume(testCity, BookSection.Local, "tech_bp_test_1")
                    && !books.HasVolume(testCity, BookSection.Local, "tech_bp_test_4")
                    && World.world.books.get(tempCodexEntityId) == null;
                bool eventFiredAllFour = losses.Count == 1
                    && losses[0].Reason == BookLossReason.WholeBookDeletion
                    && losses[0].BookDestroyed
                    && losses[0].Volumes.Count == 4;
                bool liveStateUnscathed = cityState.Learned.ContainsKey(OreProcessing)
                    && adminState.OwnedDevNodes.Count == devCountBeforeBurn;

                if (!hadOreLive) cityState.Learned.Remove(OreProcessing);
                burnAndScatterOk = wholeBookCleared && eventFiredAllFour && liveStateUnscathed;
            }
            finally
            {
                books.BookLoss -= losses.Add;
            }

            mod.KingdomInstitutions.SyncNationalDistribution(kingdom);

            Add(burnAndScatterOk ? "PASS" : "FAIL", "books21/burn-and-scattering-events",
                $"ExternalBurnClearedAllVolumesAndPreservedLiveState={burnAndScatterOk}");
        }

        private static int SumBuildingStoredBooks(City city)
        {
            if (city?.buildings == null) return 0;
            int sum = 0;
            foreach (var b in city.buildings)
            {
                if (b?.data?.books?.list_books != null) sum += b.data.books.list_books.Count;
            }
            return sum;
        }

        private static void StepOpenCityBooksCz()
        {
            var city = World.world.cities.get(_technologyCityId);
            if (_settleFrames == 0)
            {
                LocalizedTextManager.instance.setLanguage("cz");
                Tooltip.hideTooltipNow();
                World.world.console?.Hide();
                ScrollWindow.hideAllEvent(pWithAnimation: false);
                SelectedMetas.selected_city = city;
                ScrollWindow.showWindow("city", pSkipAnimation: true);
            }

            if (++_settleFrames < SettleFrames) return;
            var window = ScrollWindow.get("city");
            var booksTab = CityBookShelvesView.FindBooksTab(window);
            if (booksTab != null) window.tabs.showTab(booksTab);
            var shelves = CityBookShelvesView.Find(window);
            shelves?.Refresh();

            if (shelves == null || !shelves.isActiveAndEnabled || shelves.ActiveLocalBookIcons <= 0 || shelves.ActiveScatteredBookIcons <= 0)
            {
                Add("FAIL", "ui/city-books-cz",
                    $"CityBookShelvesView inactive or missing pixel book icons (local={shelves?.ActiveLocalBookIcons ?? -1}, scattered={shelves?.ActiveScatteredBookIcons ?? -1}).");
                Next(Stage.SaveWorld);
                return;
            }

            Next(Stage.CaptureCityBooksCz);
        }

        private static void StepOpenBookTooltipCz()
        {
            var window = ScrollWindow.get("city");
            var shelves = CityBookShelvesView.Find(window);
            if (_settleFrames == 0 && shelves != null)
            {
                // Hover the 2-volume metallurgy compendium pixel book button so its tooltip renders multiple recorded volumes
                var compId = _technologyCityId >= 0
                    ? ModClass.I.CityBooks.GetBooks(World.world.cities.get(_technologyCityId), BookSection.Local)
                        .FirstOrDefault(b => b.Id == "development:metallurgy")?.NativeBookId ?? -1L
                    : -1L;
                var buttons = shelves.GetComponentsInChildren<CultureBookButton>(false);
                var targetBtn = buttons.FirstOrDefault(b => b != null && b._book != null && b._book.id == compId)
                    ?? buttons.FirstOrDefault(b => b != null && b._book != null
                        && (b._book.data.book_type == Ne2BookTypes.DevCompendiumId || b._book.data.book_type == Ne2BookTypes.CodexId))
                    ?? buttons.FirstOrDefault(b => b != null && b._book != null);
                targetBtn?.showTooltip();
            }

            if (++_settleFrames < SettleFrames) return;
            Next(Stage.CaptureBookTooltipCz);
        }

        private static void RememberNativeBooks()
        {
            var city = World.world.cities.get(_technologyCityId);
            if (city == null || city.isRekt()) return;

            var comp = ModClass.I.CityBooks.GetBooks(city, BookSection.Local)
                .FirstOrDefault(b => b.Id == "development:metallurgy");
            _savedCompendiumBookId = comp?.NativeBookId ?? -1L;
            _savedCompendiumVolumes = comp?.Volumes.Count ?? 0;
            var entity = _savedCompendiumBookId >= 0 ? World.world.books.get(_savedCompendiumBookId) : null;
            _savedCompendiumLangId = entity?.data?.language_id ?? -1L;

            var scat = FindBook(city, BookSection.Scattered, LocalCrafts);
            _savedScatteredEntityId = scat?.NativeBookId ?? -1L;
        }

        private static void VerifyNativeBooksReload()
        {
            var city = World.world.cities.get(_technologyCityId);
            if (city == null || city.isRekt() || _savedCompendiumBookId < 0)
            {
                Add("FAIL", "persistence/native-books-reload", "Missing city or pre-save compendium Book entity.");
                return;
            }

            var compAfter = ModClass.I.CityBooks.GetBooks(city, BookSection.Local)
                .FirstOrDefault(b => b.Id == "development:metallurgy");
            var compEntity = World.world.books.get(_savedCompendiumBookId);
            var scatAfter = FindBook(city, BookSection.Scattered, LocalCrafts);
            var scatEntity = _savedScatteredEntityId >= 0 ? World.world.books.get(_savedScatteredEntityId) : null;

            bool compOk = compAfter != null
                && compAfter.NativeBookId == _savedCompendiumBookId
                && compAfter.Volumes.Count == _savedCompendiumVolumes
                && compEntity != null && !compEntity.isRekt()
                && compEntity.data.book_type == Ne2BookTypes.DevCompendiumId
                && compEntity.data.language_id == _savedCompendiumLangId;

            bool scatOk = scatAfter != null
                && scatAfter.NativeBookId == _savedScatteredEntityId
                && scatEntity != null && !scatEntity.isRekt();

            Add(compOk && scatOk ? "PASS" : "FAIL", "persistence/native-books-reload",
                $"CompendiumEntity={_savedCompendiumBookId} (alive={compEntity != null}, vols={compAfter?.Volumes.Count ?? 0}/{_savedCompendiumVolumes}), ScatteredEntity={_savedScatteredEntityId} (alive={scatEntity != null})");
        }
    }
}
#endif
