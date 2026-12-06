using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using NewEra2.KingdomManagement;

namespace NewEra2.Books
{
    public sealed class LogicalCityBooks : ICityBooks
    {
        private const string DataKey = "ne2_city_books";
        private const int ConsolidationThreshold = 3;
        private readonly Dictionary<City, CityBooksState> _states = new Dictionary<City, CityBooksState>();
        private readonly Func<int> _getCurrentYear;

        public LogicalCityBooks() : this(Date.getCurrentYear)
        {
        }

        public LogicalCityBooks(Func<int> getCurrentYear)
        {
            _getCurrentYear = getCurrentYear ?? throw new ArgumentNullException(nameof(getCurrentYear));
        }

        public float LocalConsolidationChance { get; set; } = 0.8f;
        public event Action<CityBookLoss> BookLoss;

        public bool HasVolume(City city, BookSection section, string volumeId)
        {
            if (string.IsNullOrEmpty(volumeId) || !IsUsable(city)) return false;
            if (section == BookSection.Vanilla)
                return GetVanillaBooks(city).Any(book => book.Volumes[0].Id == volumeId);

            var records = GetRecords(city, GetState(city), section);
            return records != null && records.Any(book => book.Contains(volumeId));
        }

        public float GetScatteredStrength(City city, string volumeId)
        {
            if (string.IsNullOrEmpty(volumeId) || !IsUsable(city)) return 0f;
            var records = GetRecords(city, GetState(city), BookSection.Scattered);
            if (records == null) return 0f;

            float strength = 0f;
            foreach (var book in records)
                if (book.Contains(volumeId)) strength = Math.Max(strength, book.Strength);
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
                    if (book?.data == null) continue;

                    string bookId = VanillaBookId(id);
                    long cityId = book.data.author_city_id;
                    long kingdomId = book.data.author_kingdom_id;
                    var volume = new BookVolumeSnapshot(bookId, cityId, kingdomId);
                    yield return new CityBookSnapshot(bookId, BookKind.Vanilla, null, BookSource.Vanilla,
                        cityId, kingdomId, 0f, new[] { volume });
                }
            }
        }

        public void QueueTechnology(City city, string volumeId, string codexGroupId, int years) =>
            Queue(city, BookKind.Technology, volumeId, codexGroupId, years);

        public void QueueDevelopment(City capital, string pathId, string volumeId, int years)
        {
            if (!IsUsable(capital) || capital.kingdom?.capital != capital || string.IsNullOrEmpty(pathId)) return;
            Queue(capital, BookKind.Development, volumeId, pathId, years);
        }

        private void Queue(City city, BookKind kind, string volumeId, string groupId, int years)
        {
            if (!IsUsable(city) || string.IsNullOrEmpty(volumeId)) return;

            var state = GetState(city);
            bool changed = ReconcileKingdom(city, state);
            var job = new BookWritingJob
            {
                VolumeId = volumeId,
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
            return job.Kind == BookKind.Technology || existing.KingdomId == job.KingdomId && existing.GroupId == job.GroupId;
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
                        if (year <= job.QueuedYear || job.Kind == BookKind.Development && city.kingdom?.capital != city ||
                            --job.RemainingYears > 0)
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
            string id = job.Kind == BookKind.Development ? "development:" + job.GroupId : "technology:" + job.VolumeId;
            var book = GetOrAddBook(state.Local, city, id, job.Kind, job.GroupId, BookSource.LocalWriting);
            book.Volumes.Add(new BookVolumeSnapshot(job.VolumeId, city.getID(), job.KingdomId));

            if (job.Kind != BookKind.Technology || job.GroupId == null) return;
            var singles = state.Local.FindAll(candidate => candidate.Kind == BookKind.Technology &&
                candidate.Source == BookSource.LocalWriting && candidate.GroupId == job.GroupId);
            if (singles.Count <= ConsolidationThreshold || !Roll(LocalConsolidationChance)) return;

            var codex = GetOrAddBook(state.Local, city, "codex:" + job.GroupId, BookKind.Codex, job.GroupId, BookSource.LocalWriting);
            foreach (var single in singles)
            {
                foreach (var volume in single.Volumes)
                    if (!codex.Contains(volume.Id)) codex.Volumes.Add(volume);
                state.Local.Remove(single);
            }
        }

        private static bool HasWrittenVolume(CityBooksState state, BookWritingJob job) =>
            state.Local.Any(book => book.Source == BookSource.LocalWriting &&
                (job.Kind == BookKind.Technology ? book.Kind is BookKind.Technology or BookKind.Codex :
                    book.Kind == BookKind.Development && book.GroupId == job.GroupId) && book.Contains(job.VolumeId));

        public bool TryCopyToCapital(City source, City capital, string bookId)
        {
            if (source == capital || !CanShare(capital, source) || string.IsNullOrEmpty(bookId)) return false;
            var book = GetState(source).Local.Find(candidate => candidate.Id == bookId);
            if (book == null || book.Kind == BookKind.Development || book.Source != BookSource.LocalWriting) return false;

            bool isCodex = book.GroupId != null;
            string copyId = isCodex ? "royal-codex:" + book.GroupId : "royal-" + book.Id;
            var state = GetState(capital);
            var copy = GetOrAddBook(state.Local, capital, copyId, isCodex ? BookKind.Codex : BookKind.Technology,
                book.GroupId, BookSource.CapitalCopy);
            bool changed = false;
            foreach (var volume in book.Volumes)
            {
                if (copy.Contains(volume.Id)) continue;
                copy.Volumes.Add(volume);
                changed = true;
            }
            if (changed) Save(capital, state);
            return changed;
        }

        public bool TryDistribute(City capital, City target, string bookId, float strength)
        {
            if (!CanShare(capital, target) || string.IsNullOrEmpty(bookId) || float.IsNaN(strength) ||
                float.IsInfinity(strength) || strength < 0f) return false;
            var book = GetState(capital).Local.Find(candidate => candidate.Id == bookId);
            if (book == null) return false;

            var state = GetState(target);
            ReconcileKingdom(target, state);
            var previous = state.Scattered.Find(candidate => candidate.Id == bookId);
            if (previous != null && previous.SourceCityId == capital.getID() &&
                previous.Strength == strength && previous.Volumes.SequenceEqual(book.Volumes, BookVolumeIdentity.Instance)) return false;

            if (previous != null) state.Scattered.Remove(previous);
            state.Scattered.Add(new CityBookRecord
            {
                Id = book.Id,
                Kind = book.Kind,
                GroupId = book.GroupId,
                Source = BookSource.Distribution,
                SourceCityId = capital.getID(),
                SourceKingdomId = KingdomId(capital),
                Strength = strength,
                Volumes = new List<BookVolumeSnapshot>(book.Volumes)
            });
            Save(target, state);
            return true;
        }

        public bool TryDeleteBook(City city, BookSection section, string bookId) =>
            LoseVolumes(city, section, bookId, BookLossReason.WholeBookDeletion, 1f);

        public bool ApplyScattering(City city, BookSection section, string bookId, float volumeLossChance) =>
            LoseVolumes(city, section, bookId, BookLossReason.Scattering, volumeLossChance);

        public IReadOnlyList<CityBookSnapshot> ExtractRoyalArchive(City oldCapital)
        {
            if (!IsUsable(oldCapital)) return Array.Empty<CityBookSnapshot>();
            var state = GetState(oldCapital);
            var extracted = new List<CityBookRecord>();
            bool changed = false;

            for (int i = state.Local.Count - 1; i >= 0; i--)
            {
                var record = state.Local[i];
                if (record.Source == BookSource.CapitalCopy || record.Kind == BookKind.Development)
                {
                    extracted.Add(record);
                    state.Local.RemoveAt(i);
                    changed = true;
                }
            }
            extracted.Reverse();

            // Include royal copies of technology volumes authored directly in the former capital,
            // while leaving the former capital's own LocalWriting books intact on its local shelf.
            foreach (var localBook in state.Local)
            {
                if (localBook.Source != BookSource.LocalWriting || localBook.Kind == BookKind.Development) continue;
                bool isCodex = localBook.GroupId != null;
                string copyId = isCodex ? "royal-codex:" + localBook.GroupId : "royal-" + localBook.Id;
                var target = extracted.Find(b => b.Id == copyId);
                foreach (var vol in localBook.Volumes)
                {
                    if (extracted.Any(b => b.Kind != BookKind.Development && b.Contains(vol.Id))) continue;
                    if (target == null)
                    {
                        target = new CityBookRecord
                        {
                            Id = copyId,
                            Kind = isCodex ? BookKind.Codex : BookKind.Technology,
                            GroupId = localBook.GroupId,
                            Source = BookSource.CapitalCopy,
                            SourceCityId = oldCapital.getID(),
                            SourceKingdomId = KingdomId(oldCapital)
                        };
                        extracted.Add(target);
                    }
                    target.Volumes.Add(vol);
                }
            }

            if (changed) Save(oldCapital, state);
            return extracted.Select(b => b.Snapshot()).ToList().AsReadOnly();
        }

        public void RestoreRoyalArchive(City newCapital, IEnumerable<CityBookSnapshot> archive)
        {
            if (!IsUsable(newCapital) || archive == null) return;
            var state = GetState(newCapital);
            bool changed = false;

            foreach (var snap in archive)
            {
                if (snap == null || snap.Volumes.Count == 0) continue;
                var target = GetOrAddBook(state.Local, newCapital, snap.Id, snap.Kind, snap.GroupId,
                    snap.Kind == BookKind.Development ? BookSource.LocalWriting : BookSource.CapitalCopy);
                foreach (var vol in snap.Volumes)
                {
                    if (target.Contains(vol.Id)) continue;
                    target.Volumes.Add(vol);
                    changed = true;
                }
            }

            if (changed) Save(newCapital, state);
        }

        private bool LoseVolumes(City city, BookSection section, string bookId, BookLossReason reason, float chance)
        {
            if (!IsUsable(city) || string.IsNullOrEmpty(bookId)) return false;
            var state = GetState(city);
            var records = GetRecords(city, state, section);
            var book = records?.Find(candidate => candidate.Id == bookId);
            if (book == null) return false;

            var lost = book.Volumes.FindAll(_ => Roll(chance));
            if (lost.Count == 0) return false;
            foreach (var volume in lost) book.Volumes.Remove(volume);
            bool destroyed = book.Volumes.Count == 0;
            if (destroyed) records.Remove(book);
            Save(city, state);
            BookLoss?.Invoke(new CityBookLoss(city, section, bookId, reason, destroyed, lost));
            return true;
        }

        public void OnKingdomChanged(City city)
        {
            if (!IsUsable(city)) return;
            var state = GetState(city);
            if (ReconcileKingdom(city, state)) Save(city, state);
        }

        public void Remove(City city)
        {
            if (city != null) _states.Remove(city);
        }

        public void Clear() => _states.Clear();

        private static bool ReconcileKingdom(City city, CityBooksState state)
        {
            long current = KingdomId(city);
            if (state.ScatteredKingdomId == current) return false;
            state.ScatteredKingdomId = current;
            state.Scattered.Clear();
            state.Writing.RemoveAll(job => job.Kind == BookKind.Development && job.KingdomId != current);
            return true;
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

        private CityBooksState GetState(City city)
        {
            if (_states.TryGetValue(city, out var state)) return state;
            city.data.get(DataKey, out string raw, string.Empty);
            state = string.IsNullOrEmpty(raw) ? new CityBooksState() : JsonConvert.DeserializeObject<CityBooksState>(raw) ?? new CityBooksState();
            _states.Add(city, state);
            return state;
        }

        private static void Save(City city, CityBooksState state) => city.data.set(DataKey, JsonConvert.SerializeObject(state));

        private static List<CityBookRecord> GetRecords(City city, CityBooksState state, BookSection section)
        {
            if (section == BookSection.Local) return state.Local;
            if (section == BookSection.Scattered && KingdomId(city) == state.ScatteredKingdomId) return state.Scattered;
            return null;
        }

        private static bool CanShare(City capital, City city) => IsUsable(capital) && IsUsable(city) &&
            capital.kingdom != null && capital.kingdom.capital == capital && city.kingdom == capital.kingdom &&
            HasLibrary(capital) && (capital == city || HasLibrary(city));

        private static bool IsUsable(City city) => city != null && city.data != null && !city.isRekt();
        private static bool HasLibrary(City city) => KingdomAdminSystem.CountLibraries(city) > 0;
        private static long KingdomId(City city) => city.kingdom?.getID() ?? -1L;
        private static bool Roll(float chance) => chance >= 1f || chance > 0f && Randy.randomChance(chance);

        private sealed class BookVolumeIdentity : IEqualityComparer<BookVolumeSnapshot>
        {
            internal static readonly BookVolumeIdentity Instance = new BookVolumeIdentity();

            public bool Equals(BookVolumeSnapshot x, BookVolumeSnapshot y) =>
                x.Id == y.Id && x.OriginCityId == y.OriginCityId && x.OriginKingdomId == y.OriginKingdomId;

            public int GetHashCode(BookVolumeSnapshot volume) => volume.Id.GetHashCode();
        }
    }
}
