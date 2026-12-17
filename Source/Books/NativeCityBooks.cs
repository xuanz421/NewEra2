using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NewEra2.CityResearch;
using NewEra2.KingdomManagement;
using Newtonsoft.Json;

namespace NewEra2.Books
{
    /// <summary>
    /// Plan 2.1 full Book-entity implementation of ICityBooks:
    /// - Creates real WorldBox Book objects in World.world.books for every Local and Scattered book/codex/compendium;
    /// - Isolates mod books from building.data.books.list_books so citizen book-slot capacity is never crowded out
    ///   and single-building destruction jitter never falsely deletes mod books;
    /// - Assigns native Language (city.language for local writings, kingdom.language for capital codices/compendiums & distributed copies);
    /// - Enforces single-book multi-volume containers (1 compendium per DevPath, >3 single blueprints consolidated into 1 Codex);
    /// - Listens to external BookManager.removeObject / burnBook to clear whole-book volumes on manual deletion.
    /// </summary>
    public sealed class NativeCityBooks : ICityBooks
    {
        private const string DataKey = "ne2_city_books";
        public const int ConsolidationThreshold = 3;

        private readonly Func<int> _getCurrentYear;
        private readonly Dictionary<City, CityBooksState> _states = new Dictionary<City, CityBooksState>();
        private readonly Dictionary<long, TrackedBookRef> _byNativeId = new Dictionary<long, TrackedBookRef>();
        private int _internalBurnDepth;

        public float LocalConsolidationChance { get; set; } = 0.8f;
        public event Action<CityBookLoss> BookLoss;

        internal struct TrackedBookRef
        {
            public City City;
            public BookSection Section;
            public CityBookRecord Record;
        }

        public NativeCityBooks() : this(Date.getCurrentYear) { }

        public NativeCityBooks(Func<int> getCurrentYear)
        {
            _getCurrentYear = getCurrentYear ?? throw new ArgumentNullException(nameof(getCurrentYear));
        }

        public bool HasVolume(City city, BookSection section, string volumeId)
        {
            if (string.IsNullOrEmpty(volumeId) || !IsUsable(city)) return false;
            if (section == BookSection.Vanilla)
                return GetVanillaBooks(city).Any(book => book.Volumes.Any(volume => volume.Id == volumeId));

            var records = GetRecords(city, GetState(city), section);
            if (records == null) return false;
            for (int i = 0; i < records.Count; i++)
            {
                if (records[i].Contains(volumeId)) return true;
            }
            return false;
        }

        internal bool HasResearchReference(City city, string volumeId)
        {
            if (string.IsNullOrEmpty(volumeId) || !IsUsable(city)) return false;
            var state = GetState(city);
            return Matches(state.Local) || Matches(GetRecords(city, state, BookSection.Scattered));

            bool Matches(List<CityBookRecord> records)
            {
                if (records == null) return false;
                foreach (var book in records)
                    if (ResearchReferences.Qualifies(book.Kind, book.Source, book.Strength) && book.Contains(volumeId)) return true;
                return false;
            }
        }

        public int CountVolumes(City city, BookSection section)
        {
            if (!IsUsable(city)) return 0;
            if (section == BookSection.Vanilla) return GetVanillaBooks(city).Count();

            var records = GetRecords(city, GetState(city), section);
            if (records == null) return 0;
            int total = 0;
            for (int i = 0; i < records.Count; i++)
                total += records[i].Volumes.Count;
            return total;
        }

        public int GetRevision(City city)
        {
            return IsUsable(city) ? GetState(city).Revision : -1;
        }

        public float GetScatteredStrength(City city, string volumeId)
        {
            if (string.IsNullOrEmpty(volumeId) || !IsUsable(city)) return 0f;
            var records = GetRecords(city, GetState(city), BookSection.Scattered);
            if (records == null) return 0f;

            float strength = 0f;
            foreach (var book in records)
            {
                if (book.Contains(volumeId)) strength = Math.Max(strength, book.Strength);
            }
            return strength;
        }

        public IReadOnlyList<CityBookSnapshot> GetBooks(City city, BookSection section)
        {
            if (!IsUsable(city)) return Array.Empty<CityBookSnapshot>();
            if (section == BookSection.Vanilla) return GetVanillaBooks(city).ToList().AsReadOnly();

            var records = GetRecords(city, GetState(city), section);
            if (records == null) return Array.Empty<CityBookSnapshot>();
            return records.Select(book => book.Snapshot()).ToList().AsReadOnly();
        }

        public static string VanillaBookId(long bookId) => "vanilla:" + bookId.ToString(CultureInfo.InvariantCulture);

        private static IEnumerable<CityBookSnapshot> GetVanillaBooks(City city)
        {
            var manager = World.world?.books;
            if (manager == null || city.buildings == null) yield break;

            var seen = new HashSet<long>();
            foreach (var building in city.buildings)
            {
                if (building?.asset == null || building.asset.book_slots <= 0 || building.isUnderConstruction() ||
                    building.data?.books?.list_books == null) continue;

                foreach (long id in building.data.books.list_books)
                {
                    if (!seen.Add(id)) continue;
                    var book = manager.get(id);
                    if (book?.data == null || book.isRekt()) continue;

                    string bookId = VanillaBookId(id);
                    long cityId = book.data.author_city_id;
                    long kingdomId = book.data.author_kingdom_id;
                    var volume = new BookVolumeSnapshot(bookId, cityId, kingdomId);
                    yield return new CityBookSnapshot(bookId, BookKind.Vanilla, null, BookSource.Vanilla,
                        cityId, kingdomId, 0f, new[] { volume }, id);
                }
            }
        }

        public void QueueTechnology(City city, string volumeId, string codexGroupId, int years) =>
            Queue(city, BookKind.Technology, volumeId, codexGroupId, years);

        internal void QueueImprovement(City city, ImprovementEdition edition, int years)
        {
            string id = FormattableString.Invariant($"improvement:{city.getID()}:{edition.Main}:{edition.Year}");
            Queue(city, BookKind.Improvement, id, null, years, edition);
        }

        public void QueueDevelopment(City capital, string pathId, string volumeId, int years)
        {
            if (!IsUsable(capital) || capital.kingdom?.capital != capital || string.IsNullOrEmpty(pathId)) return;
            Queue(capital, BookKind.Development, volumeId, pathId, years);
        }

        private void Queue(City city, BookKind kind, string volumeId, string groupId, int years, ImprovementEdition edition = null)
        {
            if (!IsUsable(city) || string.IsNullOrEmpty(volumeId)) return;

            var state = GetState(city);
            bool changed = ReconcileKingdom(city, state);
            var job = new BookWritingJob
            {
                VolumeId = volumeId,
                Edition = edition,
                GroupId = string.IsNullOrEmpty(groupId) ? null : groupId,
                Kind = kind,
                KingdomId = KingdomId(city),
                QueuedYear = _getCurrentYear(),
                RemainingYears = Math.Max(1, years)
            };
            if (!HasWrittenVolume(state, job) && !state.Writing.Any(pending => SameWriting(pending, job)))
            {
                state.Writing.Add(job);
                changed = true;
            }
            if (changed) Save(city, state);
        }

        private static bool SameWriting(BookWritingJob existing, BookWritingJob job)
        {
            if (existing.VolumeId != job.VolumeId || existing.Kind != job.Kind) return false;
            return job.Kind != BookKind.Development || (existing.KingdomId == job.KingdomId && existing.GroupId == job.GroupId);
        }

        public void ProcessYear(City city, int year)
        {
            if (!IsUsable(city)) return;
            var state = GetState(city);
            bool changed = ReconcileKingdom(city, state);
            if (state.Writing.Count > 0 && year > state.LastProcessedYear)
            {
                state.LastProcessedYear = year;
                changed = true;
                if (HasLibrary(city))
                {
                    for (int index = 0; index < state.Writing.Count;)
                    {
                        var job = state.Writing[index];
                        if (year <= job.QueuedYear
                            || (job.Kind == BookKind.Development && city.kingdom?.capital != city)
                            || --job.RemainingYears > 0)
                        {
                            index++;
                            continue;
                        }

                        Complete(city, state, job);
                        state.Writing.RemoveAt(index);
                    }
                }
            }
            if (changed) Save(city, state);
        }

        private void Complete(City city, CityBooksState state, BookWritingJob job)
        {
            if (HasWrittenVolume(state, job)) return;

            string id = job.Kind switch
            {
                BookKind.Development => "development:" + job.GroupId,
                BookKind.Improvement => job.VolumeId,
                _ => "technology:" + job.VolumeId
            };
            var book = GetOrAddBook(state.Local, city, id, job.Kind, job.GroupId, BookSource.LocalWriting);
            book.Volumes.Add(new BookVolumeSnapshot(job.VolumeId, city.getID(), job.KingdomId, job.Edition));
            if (job.Kind is BookKind.Technology or BookKind.Improvement)
            {
                var research = ModClass.I?.CityTechnologySystem;
                research?.RecordPractice(city, "tech_library", PracticeSource.Writing);
                research?.RecordAppliedEffect(city, "tech_book_scribing", PracticeSource.Writing);
            }

            Language targetLang = job.Kind == BookKind.Development
                ? ResolveOfficialLanguage(city.kingdom, city)
                : ResolveCityLanguage(city);
            EnsureNativeEntity(city, BookSection.Local, book, targetLang);

            if (job.Kind != BookKind.Technology || job.GroupId == null) return;

            var singles = state.Local.FindAll(candidate => candidate.Kind == BookKind.Technology
                && candidate.Source == BookSource.LocalWriting
                && candidate.GroupId == job.GroupId);
            if (singles.Count <= ConsolidationThreshold || !Roll(LocalConsolidationChance)) return;

            var codex = GetOrAddBook(state.Local, city, "codex:" + job.GroupId, BookKind.Codex, job.GroupId, BookSource.LocalWriting);
            foreach (var single in singles)
            {
                foreach (var volume in single.Volumes)
                {
                    if (!codex.Contains(volume.Id)) codex.Volumes.Add(volume);
                }
                BurnNativeBookInternal(single.NativeBookId);
                state.Local.Remove(single);
            }
            EnsureNativeEntity(city, BookSection.Local, codex, ResolveCityLanguage(city));
        }

        private static bool HasWrittenVolume(CityBooksState state, BookWritingJob job) =>
            state.Local.Any(book => book.Source == BookSource.LocalWriting
                && (job.Kind == BookKind.Technology
                    ? book.Kind is BookKind.Technology or BookKind.Codex
                    : book.Kind == job.Kind && book.GroupId == job.GroupId)
                && book.Contains(job.VolumeId));

        public bool TryCopyToCapital(City source, City capital, string bookId)
        {
            if (source == capital || !CanShare(capital, source) || string.IsNullOrEmpty(bookId)) return false;
            var book = GetState(source).Local.Find(candidate => candidate.Id == bookId);
            if (book == null || book.Kind == BookKind.Development || book.Source != BookSource.LocalWriting) return false;

            bool isCodex = book.GroupId != null;
            string copyId = isCodex ? "royal-codex:" + book.GroupId : "royal-" + book.Id;
            var state = GetState(capital);
            var copy = GetOrAddBook(state.Local, capital, copyId, isCodex ? BookKind.Codex : book.Kind,
                book.GroupId, BookSource.CapitalCopy);
            bool changed = false;
            foreach (var volume in book.Volumes)
            {
                if (copy.Contains(volume.Id)) continue;
                copy.Volumes.Add(volume);
                changed = true;
            }
            if (changed)
            {
                EnsureNativeEntity(capital, BookSection.Local, copy, ResolveOfficialLanguage(capital.kingdom, capital));
                Save(capital, state);
            }
            return changed;
        }

        public bool TryDistribute(City capital, City target, string bookId, float strength)
        {
            if (!CanShare(capital, target) || string.IsNullOrEmpty(bookId) || float.IsNaN(strength) ||
                float.IsInfinity(strength) || strength < 0f) return false;
            var master = GetState(capital).Local.Find(candidate => candidate.Id == bookId);
            if (master == null || master.Volumes.Count == 0) return false;

            var state = GetState(target);
            ReconcileKingdom(target, state);
            var existing = state.Scattered.Find(candidate => candidate.Id == bookId);
            if (existing != null && existing.SourceCityId == capital.getID()
                && Math.Abs(existing.Strength - strength) < 0.0001f
                && existing.Volumes.SequenceEqual(master.Volumes, BookVolumeIdentity.Instance)
                && IsNativeBookAlive(existing.NativeBookId))
            {
                return false;
            }

            if (existing == null)
            {
                existing = new CityBookRecord
                {
                    Id = master.Id,
                    Kind = master.Kind,
                    GroupId = master.GroupId,
                    Source = BookSource.Distribution,
                    SourceCityId = capital.getID(),
                    SourceKingdomId = KingdomId(capital),
                    Strength = strength,
                    Volumes = new List<BookVolumeSnapshot>(master.Volumes)
                };
                state.Scattered.Add(existing);
            }
            else
            {
                existing.Kind = master.Kind;
                existing.GroupId = master.GroupId;
                existing.Source = BookSource.Distribution;
                existing.SourceCityId = capital.getID();
                existing.SourceKingdomId = KingdomId(capital);
                existing.Strength = strength;
                existing.Volumes = new List<BookVolumeSnapshot>(master.Volumes);
            }

            Language masterLang = GetNativeBookLanguage(master.NativeBookId) ?? ResolveOfficialLanguage(capital.kingdom, capital);
            EnsureNativeEntity(target, BookSection.Scattered, existing, masterLang);
            Save(target, state);
            return true;
        }

        public bool TryDeleteBook(City city, BookSection section, string bookId) =>
            LoseVolumes(city, section, bookId, BookLossReason.WholeBookDeletion, 1f);

        public bool ApplyScattering(City city, BookSection section, string bookId, float volumeLossChance) =>
            LoseVolumes(city, section, bookId, BookLossReason.Scattering, volumeLossChance);

        private bool LoseVolumes(City city, BookSection section, string bookId, BookLossReason reason, float chance)
        {
            if (!IsUsable(city) || section == BookSection.Vanilla || string.IsNullOrEmpty(bookId)) return false;
            var state = GetState(city);
            var records = GetRecords(city, state, section);
            var book = records?.Find(candidate => candidate.Id == bookId);
            if (book == null) return false;

            var lost = book.RemoveVolumes(_ => Roll(chance));
            if (lost.Count == 0) return false;
            bool destroyed = book.Volumes.Count == 0;
            if (destroyed)
            {
                BurnNativeBookInternal(book.NativeBookId);
                records.Remove(book);
            }
            else
            {
                RefreshNativeEntityTitle(city, section, book);
            }

            Save(city, state);
            BookLoss?.Invoke(new CityBookLoss(city, section, bookId, reason, destroyed, lost));
            return true;
        }

        public IReadOnlyList<CityBookSnapshot> ExtractRoyalArchive(City oldCapital)
        {
            if (!IsUsable(oldCapital)) return Array.Empty<CityBookSnapshot>();
            var state = GetState(oldCapital);
            var extracted = new List<CityBookSnapshot>();
            bool changed = false;

            for (int i = state.Local.Count - 1; i >= 0; i--)
            {
                var record = state.Local[i];
                if (record.Source == BookSource.CapitalCopy || record.Kind == BookKind.Development)
                {
                    if (record.NativeBookId >= 0) _byNativeId.Remove(record.NativeBookId);
                    extracted.Add(record.Snapshot());
                    state.Local.RemoveAt(i);
                    changed = true;
                }
            }
            extracted.Reverse();

            // Also carry royal copies of technology volumes authored directly in the former capital,
            // leaving the former capital's own LocalWriting Book entities intact on its local shelf.
            foreach (var localBook in state.Local)
            {
                if (localBook.Source != BookSource.LocalWriting || localBook.Kind == BookKind.Development) continue;
                bool isCodex = localBook.GroupId != null;
                string copyId = isCodex ? "royal-codex:" + localBook.GroupId : "royal-" + localBook.Id;

                int existingIdx = extracted.FindIndex(b => b.Id == copyId);
                var mergedVolumes = existingIdx >= 0
                    ? new List<BookVolumeSnapshot>(extracted[existingIdx].Volumes)
                    : new List<BookVolumeSnapshot>();
                bool addedAny = false;

                foreach (var vol in localBook.Volumes)
                {
                    if (extracted.Any(b => b.Kind != BookKind.Development && b.Volumes.Any(v => v.Id == vol.Id))
                        || mergedVolumes.Any(v => v.Id == vol.Id))
                    {
                        continue;
                    }
                    mergedVolumes.Add(vol);
                    addedAny = true;
                }

                if (addedAny)
                {
                    var snap = new CityBookSnapshot(
                        copyId,
                        isCodex ? BookKind.Codex : localBook.Kind,
                        localBook.GroupId,
                        BookSource.CapitalCopy,
                        oldCapital.getID(),
                        KingdomId(oldCapital),
                        0f,
                        mergedVolumes,
                        existingIdx >= 0 ? extracted[existingIdx].NativeBookId : -1L);
                    if (existingIdx >= 0) extracted[existingIdx] = snap;
                    else extracted.Add(snap);
                }
            }

            if (changed) Save(oldCapital, state);
            return extracted.AsReadOnly();
        }

        public void RestoreRoyalArchive(City newCapital, IEnumerable<CityBookSnapshot> archive)
        {
            if (!IsUsable(newCapital) || archive == null) return;
            var state = GetState(newCapital);
            bool changed = false;

            foreach (var snap in archive)
            {
                if (snap == null || snap.Volumes.Count == 0) continue;
                var target = state.Local.Find(b => b.Id == snap.Id);
                if (target == null)
                {
                    target = new CityBookRecord
                    {
                        Id = snap.Id,
                        Kind = snap.Kind,
                        GroupId = snap.GroupId,
                        Source = snap.Kind == BookKind.Development ? BookSource.LocalWriting : BookSource.CapitalCopy,
                        SourceCityId = newCapital.getID(),
                        SourceKingdomId = KingdomId(newCapital),
                        NativeBookId = snap.NativeBookId
                    };
                    state.Local.Add(target);
                    changed = true;
                }
                else if (snap.NativeBookId >= 0 && snap.NativeBookId != target.NativeBookId)
                {
                    // Merging incoming detached entity into an already-present book on newCapital: retire the duplicate entity
                    BurnNativeBookInternal(snap.NativeBookId);
                }

                foreach (var vol in snap.Volumes)
                {
                    if (target.Contains(vol.Id)) continue;
                    target.Volumes.Add(vol);
                    changed = true;
                }

                EnsureNativeEntity(newCapital, BookSection.Local, target, ResolveOfficialLanguage(newCapital.kingdom, newCapital));
            }

            if (changed) Save(newCapital, state);
        }

        internal void BurnDetachedBookEntity(long nativeBookId) => BurnNativeBookInternal(nativeBookId);

        /// <summary>
        /// Invoked by PatchBooks when BookManager.removeObject / burnBook destroys a Book externally
        /// (e.g. player manual deletion), clearing all volumes in that book and notifying downstream consumers.
        /// </summary>
        internal void OnExternalBookRemoved(Book book)
        {
            if (_internalBurnDepth > 0 || book == null || SmoothLoader.isLoading()) return;

            EnsureAllLivingCitiesLoaded();
            if (!_byNativeId.TryGetValue(book.id, out var tracked)) return;
            _byNativeId.Remove(book.id);

            if (!IsUsable(tracked.City)) return;
            var state = GetState(tracked.City);
            var list = tracked.Section == BookSection.Local ? state.Local : state.Scattered;
            if (!list.Remove(tracked.Record)) return;

            var lostVolumes = new List<BookVolumeSnapshot>(tracked.Record.Volumes);
            tracked.Record.Volumes.Clear();
            Save(tracked.City, state);
            BookLoss?.Invoke(new CityBookLoss(tracked.City, tracked.Section, tracked.Record.Id,
                BookLossReason.WholeBookDeletion, bookDestroyed: true, lostVolumes));
        }

        internal bool TryGetTrackedBook(long nativeBookId, out City city, out BookSection section, out CityBookSnapshot snapshot)
        {
            EnsureAllLivingCitiesLoaded();
            if (_byNativeId.TryGetValue(nativeBookId, out var tracked) && IsUsable(tracked.City))
            {
                city = tracked.City;
                section = tracked.Section;
                snapshot = tracked.Record.Snapshot();
                return true;
            }
            city = null;
            section = BookSection.Vanilla;
            snapshot = null;
            return false;
        }

        internal void LearnFromImprovement(Actor reader, Book book)
        {
            if (reader?.data == null || book == null || book.isRekt() || book.data.book_type != Ne2BookTypes.ImprovementId) return;
            var city = reader.city;
            if (!IsUsable(city)) return;
            GetState(city);
            if (!_byNativeId.TryGetValue(book.id, out var tracked) || tracked.City != city || tracked.Record.Kind != BookKind.Improvement) return;
            if (tracked.Section == BookSection.Scattered && (tracked.Record.SourceKingdomId != KingdomId(city) || tracked.Record.Strength <= 0f)) return;
            var language = book.getLanguage();
            if (!reader.hasTag("can_read_any_book") && (language == null || !reader.hasLanguage()
                || (reader.language != language && !language.hasTrait("magic_words")))) return;
            tracked.Record.Volumes[0].Edition?.Teach(reader);
        }

        internal void CollectReadableBooks(City city, Language requiredLanguage, List<Book> output)
        {
            if (!IsUsable(city) || World.world?.books == null || output == null) return;
            var state = GetState(city);
            AppendReadableFromList(state.Local, requiredLanguage, output);
            if (KingdomId(city) == state.ScatteredKingdomId)
                AppendReadableFromList(state.Scattered, requiredLanguage, output);
        }

        private static void AppendReadableFromList(List<CityBookRecord> records, Language requiredLanguage, List<Book> output)
        {
            for (int i = 0; i < records.Count; i++)
            {
                if (records[i].Kind == BookKind.Improvement && records[i].Source == BookSource.Distribution && records[i].Strength <= 0f) continue;
                long id = records[i].NativeBookId;
                if (id < 0) continue;
                var book = World.world.books.get(id);
                if (book == null || book.isRekt() || !book.isAlive() || !book.isReadyToBeRead()) continue;
                if (requiredLanguage != null)
                {
                    var bookLang = book.getLanguage();
                    if (bookLang == null || (bookLang.id != requiredLanguage.id && !bookLang.hasTrait("magic_words")))
                        continue;
                }
                output.Add(book);
            }
        }

        public void OnKingdomChanged(City city)
        {
            if (!IsUsable(city)) return;
            var state = GetState(city);
            if (ReconcileKingdom(city, state)) Save(city, state);
        }

        public void Remove(City city)
        {
            if (city == null) return;
            if (_states.TryGetValue(city, out var state))
            {
                // City is being destroyed/disposed: burn its shelf Book entities cleanly
                for (int i = 0; i < state.Local.Count; i++) BurnNativeBookInternal(state.Local[i].NativeBookId);
                for (int i = 0; i < state.Scattered.Count; i++) BurnNativeBookInternal(state.Scattered[i].NativeBookId);
                _states.Remove(city);
            }
        }

        public void Clear()
        {
            _states.Clear();
            _byNativeId.Clear();
        }

        private bool ReconcileKingdom(City city, CityBooksState state)
        {
            long current = KingdomId(city);
            if (state.ScatteredKingdomId == current) return false;
            state.ScatteredKingdomId = current;
            for (int i = 0; i < state.Scattered.Count; i++)
            {
                BurnNativeBookInternal(state.Scattered[i].NativeBookId);
            }
            state.Scattered.Clear();
            state.Writing.RemoveAll(job => job.Kind == BookKind.Development && job.KingdomId != current);
            return true;
        }

        private void EnsureAllLivingCitiesLoaded()
        {
            if (World.world?.cities == null) return;
            foreach (var city in World.world.cities.list)
            {
                if (IsUsable(city) && !_states.ContainsKey(city))
                    GetState(city);
            }
        }

        private CityBooksState GetState(City city)
        {
            if (_states.TryGetValue(city, out var state)) return state;

            city.data.get(DataKey, out string json, string.Empty);
            state = string.IsNullOrEmpty(json)
                ? new CityBooksState { ScatteredKingdomId = KingdomId(city) }
                : JsonConvert.DeserializeObject<CityBooksState>(json) ?? new CityBooksState();

            state.Local ??= new List<CityBookRecord>();
            state.Scattered ??= new List<CityBookRecord>();
            state.Writing ??= new List<BookWritingJob>();

            bool modified = ReconcileEntitiesAfterLoad(city, state);
            _states[city] = state;
            if (modified && !SmoothLoader.isLoading()) Save(city, state);
            return state;
        }

        private bool ReconcileEntitiesAfterLoad(City city, CityBooksState state)
        {
            if (World.world?.books == null) return false;
            bool changed = false;

            for (int i = state.Local.Count - 1; i >= 0; i--)
            {
                var rec = state.Local[i];
                if (rec.Volumes == null || rec.Volumes.Count == 0)
                {
                    state.Local.RemoveAt(i);
                    changed = true;
                    continue;
                }
                if (!IsNativeBookAlive(rec.NativeBookId))
                {
                    rec.NativeBookId = -1L;
                    Language lang = rec.Source == BookSource.LocalWriting && rec.Kind != BookKind.Development
                        ? ResolveCityLanguage(city)
                        : ResolveOfficialLanguage(city.kingdom, city);
                    EnsureNativeEntity(city, BookSection.Local, rec, lang);
                    changed = true;
                }
                else
                {
                    _byNativeId[rec.NativeBookId] = new TrackedBookRef { City = city, Section = BookSection.Local, Record = rec };
                }
            }

            for (int i = state.Scattered.Count - 1; i >= 0; i--)
            {
                var rec = state.Scattered[i];
                if (rec.Volumes == null || rec.Volumes.Count == 0)
                {
                    state.Scattered.RemoveAt(i);
                    changed = true;
                    continue;
                }
                if (!IsNativeBookAlive(rec.NativeBookId))
                {
                    rec.NativeBookId = -1L;
                    EnsureNativeEntity(city, BookSection.Scattered, rec, ResolveOfficialLanguage(city.kingdom, city));
                    changed = true;
                }
                else
                {
                    _byNativeId[rec.NativeBookId] = new TrackedBookRef { City = city, Section = BookSection.Scattered, Record = rec };
                }
            }

            return changed;
        }

        private Book EnsureNativeEntity(City hostCity, BookSection section, CityBookRecord record, Language preferredLanguage)
        {
            if (World.world?.books == null || record == null) return null;
            Ne2BookTypes.Init();

            Book book = record.NativeBookId >= 0 ? World.world.books.get(record.NativeBookId) : null;
            if (book != null && !book.isRekt())
            {
                RefreshBookTitleAndLocation(book, hostCity, record);
                _byNativeId[book.id] = new TrackedBookRef { City = hostCity, Section = section, Record = record };
                return book;
            }

            book = World.world.books.newObject();
            string typeId = Ne2BookTypes.ResolveBookTypeId(record.Kind);
            book.data.book_type = typeId;
            var asset = book.getAsset();
            book.data.path_cover = World.world.books.getNewCoverPath();
            book.data.path_icon = asset != null ? asset.getNewIconPath() : string.Empty;

            var author = ResolveAuthorActor(hostCity, record.Kind, record.Source);
            if (section == BookSection.Local && author != null && ModClass.I?.CareerSystem != null)
            {
                ModClass.I.CareerSystem.RecordActivity(author, ModClass.I.CareerLibrary.ChScholar, 4);
            }
            book.data.author_id = author?.getID() ?? -1L;
            book.data.author_name = author != null ? author.getName() : (hostCity.name ?? "Royal Scriptorium");
            book.data.author_clan_id = author?.clan != null && !author.clan.isRekt() ? author.clan.getID() : -1L;
            book.data.author_clan_name = author?.clan?.name;
            book.data.author_city_id = hostCity.getID();
            book.data.author_city_name = hostCity.name;
            book.data.author_kingdom_id = hostCity.kingdom != null && !hostCity.kingdom.isRekt() ? hostCity.kingdom.getID() : -1L;
            book.data.author_kingdom_name = hostCity.kingdom?.name;

            Language lang = preferredLanguage;
            if (lang == null || lang.isRekt())
            {
                lang = record.Source == BookSource.LocalWriting && record.Kind != BookKind.Development
                    ? ResolveCityLanguage(hostCity)
                    : ResolveOfficialLanguage(hostCity.kingdom, hostCity);
            }
            if (lang != null && !lang.isRekt())
            {
                book.data.language_id = lang.getID();
                book.data.language_name = lang.name;
                lang.books.setDirty();
            }

            Culture cul = (record.Source == BookSource.LocalWriting && record.Kind != BookKind.Development
                ? hostCity.culture
                : hostCity.kingdom?.culture) ?? hostCity.culture;
            if (cul != null && !cul.isRekt())
            {
                book.data.culture_id = cul.getID();
                book.data.culture_name = cul.name;
                cul.books.setDirty();
            }

            RefreshBookTitleAndLocation(book, hostCity, record);
            book.recalcBaseStats();

            record.NativeBookId = book.id;
            _byNativeId[book.id] = new TrackedBookRef { City = hostCity, Section = section, Record = record };
            return book;
        }

        private void RefreshNativeEntityTitle(City hostCity, BookSection section, CityBookRecord record)
        {
            if (!IsNativeBookAlive(record.NativeBookId)) return;
            var book = World.world.books.get(record.NativeBookId);
            RefreshBookTitleAndLocation(book, hostCity, record);
            _byNativeId[book.id] = new TrackedBookRef { City = hostCity, Section = section, Record = record };
        }

        private static void RefreshBookTitleAndLocation(Book book, City hostCity, CityBookRecord record)
        {
            if (book == null || book.isRekt()) return;
            var first = record.Volumes.FirstOrDefault();
            book.setName(first?.Edition != null ? Ne2BookTypes.EditionTitle(first.Edition)
                : Ne2BookTypes.FormatBookTitle(record.Kind, record.GroupId, first?.Id, record.Id));
        }

        private void BurnNativeBookInternal(long nativeBookId)
        {
            if (nativeBookId < 0) return;
            _byNativeId.Remove(nativeBookId);
            var manager = World.world?.books;
            if (manager == null) return;
            var book = manager.get(nativeBookId);
            if (book == null || book.isRekt()) return;

            _internalBurnDepth++;
            try
            {
                manager.burnBook(book);
            }
            finally
            {
                _internalBurnDepth--;
            }
        }

        private static bool IsNativeBookAlive(long nativeBookId)
        {
            if (nativeBookId < 0 || World.world?.books == null) return false;
            var b = World.world.books.get(nativeBookId);
            return b != null && !b.isRekt();
        }

        private static Language GetNativeBookLanguage(long nativeBookId)
        {
            if (!IsNativeBookAlive(nativeBookId)) return null;
            var lang = World.world.books.get(nativeBookId).getLanguage();
            return lang != null && !lang.isRekt() ? lang : null;
        }

        private static Language ResolveCityLanguage(City city)
        {
            var lang = city?.getLanguage();
            if (lang != null && !lang.isRekt() && lang.isAlive()) return lang;
            if (city?.units != null)
            {
                foreach (var a in city.units)
                {
                    if (a != null && !a.isRekt() && a.language != null && !a.language.isRekt())
                        return a.language;
                }
            }
            return ResolveOfficialLanguage(city?.kingdom, city);
        }

        private static Language ResolveOfficialLanguage(Kingdom kingdom, City fallbackCity)
        {
            var lang = kingdom?.getLanguage();
            if (lang != null && !lang.isRekt() && lang.isAlive()) return lang;
            if (kingdom?.king?.language != null && !kingdom.king.language.isRekt())
                return kingdom.king.language;
            var cityLang = fallbackCity?.getLanguage();
            if (cityLang != null && !cityLang.isRekt() && cityLang.isAlive()) return cityLang;
            if (World.world?.languages != null)
            {
                foreach (var l in World.world.languages)
                {
                    if (l != null && !l.isRekt() && l.isAlive()) return l;
                }
            }
            return null;
        }

        private static Actor ResolveAuthorActor(City city, BookKind kind, BookSource source)
        {
            var kingdom = city?.kingdom;
            if (kingdom != null && !kingdom.isRekt())
            {
                var admin = ModClass.I?.KingdomAdminManager?.Get(kingdom);
                if (source == BookSource.CapitalCopy && admin != null)
                {
                    var cul = KingdomAdminSystem.ResolveLivingOfficer(kingdom, admin.ChiefCulturalOfficerActorId);
                    if (cul != null) return cul;
                }
                if (kind == BookKind.Development && kingdom.king != null && !kingdom.king.isRekt())
                {
                    return kingdom.king;
                }
                if (city == kingdom.capital && admin != null)
                {
                    var sci = KingdomAdminSystem.ResolveLivingOfficer(kingdom, admin.ChiefScientistActorId);
                    if (sci != null) return sci;
                }
            }

            if (city?.leader != null && !city.leader.isRekt()) return city.leader;

            Actor best = null;
            if (city?.units != null)
            {
                foreach (var a in city.units)
                {
                    if (a == null || a.isRekt() || !a.isAlive()) continue;
                    if (best == null || a.intelligence > best.intelligence) best = a;
                }
            }
            return best;
        }

        private static CityBookRecord GetOrAddBook(List<CityBookRecord> records, City city, string id, BookKind kind,
            string groupId, BookSource source)
        {
            var book = records.Find(candidate => candidate.Id == id);
            if (book != null) return book;
            book = new CityBookRecord
            {
                Id = id,
                Kind = kind,
                GroupId = groupId,
                Source = source,
                SourceCityId = city.getID(),
                SourceKingdomId = KingdomId(city)
            };
            records.Add(book);
            return book;
        }

        private static void Save(City city, CityBooksState state)
        {
            state.Revision++;
            city.data.set(DataKey, JsonConvert.SerializeObject(state));
        }

        private static List<CityBookRecord> GetRecords(City city, CityBooksState state, BookSection section)
        {
            if (section == BookSection.Local) return state.Local;
            if (section == BookSection.Scattered && KingdomId(city) == state.ScatteredKingdomId) return state.Scattered;
            return null;
        }

        private static bool CanShare(City capital, City city) => IsUsable(capital) && IsUsable(city)
            && capital.kingdom != null && capital.kingdom.capital == capital && city.kingdom == capital.kingdom
            && HasLibrary(capital) && HasLibrary(city);

        private static bool IsUsable(City city) => city != null && city.data != null && !city.isRekt();
        private static bool HasLibrary(City city) => KingdomAdminSystem.CountLibraries(city) > 0;
        private static long KingdomId(City city) => city.kingdom?.getID() ?? -1L;
        private static bool Roll(float chance) => chance >= 1f || (chance > 0f && Randy.randomChance(chance));

        private sealed class BookVolumeIdentity : IEqualityComparer<BookVolumeSnapshot>
        {
            internal static readonly BookVolumeIdentity Instance = new BookVolumeIdentity();
            public bool Equals(BookVolumeSnapshot x, BookVolumeSnapshot y) =>
                x.Id == y.Id && x.OriginCityId == y.OriginCityId && x.OriginKingdomId == y.OriginKingdomId;
            public int GetHashCode(BookVolumeSnapshot volume) => volume.Id.GetHashCode();
        }
    }
}
