using System;
using System.Collections.Generic;

namespace NewEra2.Books
{
    public enum BookSection { Vanilla, Local, Scattered }
    public enum BookKind { Technology, Codex, Development, Vanilla, Improvement }
    public enum BookSource { LocalWriting, CapitalCopy, Distribution, Vanilla }
    public enum BookLossReason { WholeBookDeletion, Scattering }

    public interface ICityBooks
    {
        bool HasVolume(City city, BookSection section, string volumeId);
        int CountVolumes(City city, BookSection section);
        int GetRevision(City city);
        float GetScatteredStrength(City city, string volumeId);
        /// <summary>
        /// Returns immutable snapshots. Local codices and capital compilations have separate IDs.
        /// Use BookSource.CapitalCopy to identify compiled copies when transferring a royal archive.
        /// </summary>
        IReadOnlyList<CityBookSnapshot> GetBooks(City city, BookSection section);
        void QueueTechnology(City city, string volumeId, string codexGroupId, int years);
        void QueueDevelopment(City capital, string pathId, string volumeId, int years);
        void ProcessYear(City city, int year);
        bool TryCopyToCapital(City source, City capital, string bookId);
        bool TryDistribute(City capital, City target, string bookId, float strength);
        bool TryDeleteBook(City city, BookSection section, string bookId);
        bool ApplyScattering(City city, BookSection section, string bookId, float volumeLossChance);
        IReadOnlyList<CityBookSnapshot> ExtractRoyalArchive(City oldCapital);
        void RestoreRoyalArchive(City newCapital, IEnumerable<CityBookSnapshot> archive);
        event Action<CityBookLoss> BookLoss;
        void OnKingdomChanged(City city);
        void Remove(City city);
        void Clear();
    }

    internal static class ResearchReferences
    {
        internal static bool Qualifies(BookKind kind, BookSource source, float strength) =>
            (kind is BookKind.Technology or BookKind.Codex)
            && (source == BookSource.LocalWriting || (source == BookSource.Distribution && strength > 0f));

        internal static bool HasResearchReference(this ICityBooks books, City city, string volumeId)
        {
            if (books is NativeCityBooks native) return native.HasResearchReference(city, volumeId);
            return Matches(BookSection.Local) || Matches(BookSection.Scattered);

            bool Matches(BookSection section)
            {
                if (!books.HasVolume(city, section, volumeId)) return false;
                foreach (var book in books.GetBooks(city, section))
                {
                    if (!Qualifies(book.Kind, book.Source, book.Strength)) continue;
                    foreach (var volume in book.Volumes)
                        if (volume.Id == volumeId) return true;
                }
                return false;
            }
        }
    }

    public sealed class CityBookSnapshot
    {
        public CityBookSnapshot(string id, BookKind kind, string groupId, BookSource source,
            long sourceCityId, long sourceKingdomId, float strength, IEnumerable<BookVolumeSnapshot> volumes,
            long nativeBookId = -1L)
        {
            Id = id;
            Kind = kind;
            GroupId = groupId;
            Source = source;
            SourceCityId = sourceCityId;
            SourceKingdomId = sourceKingdomId;
            Strength = strength;
            NativeBookId = nativeBookId;
            Volumes = new List<BookVolumeSnapshot>(volumes).AsReadOnly();
        }

        public string Id { get; }
        public BookKind Kind { get; }
        public string GroupId { get; }
        public BookSource Source { get; }
        public long SourceCityId { get; }
        public long SourceKingdomId { get; }
        public float Strength { get; }
        public long NativeBookId { get; }
        public IReadOnlyList<BookVolumeSnapshot> Volumes { get; }
    }

    public sealed class BookVolumeSnapshot
    {
        public BookVolumeSnapshot(string id, long originCityId, long originKingdomId)
            : this(id, originCityId, originKingdomId, null) { }

        [Newtonsoft.Json.JsonConstructor]
        internal BookVolumeSnapshot(string id, long originCityId, long originKingdomId, ImprovementEdition edition)
        {
            Id = id;
            OriginCityId = originCityId;
            OriginKingdomId = originKingdomId;
            Edition = edition;
        }

        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        internal ImprovementEdition Edition { get; }
        public string Id { get; }
        public long OriginCityId { get; }
        public long OriginKingdomId { get; }
    }

    public sealed class CityBookLoss
    {
        public CityBookLoss(City city, BookSection section, string bookId, BookLossReason reason,
            bool bookDestroyed, IEnumerable<BookVolumeSnapshot> volumes)
        {
            City = city;
            Section = section;
            BookId = bookId;
            Reason = reason;
            BookDestroyed = bookDestroyed;
            Volumes = new List<BookVolumeSnapshot>(volumes).AsReadOnly();
        }

        public City City { get; }
        public BookSection Section { get; }
        public string BookId { get; }
        public BookLossReason Reason { get; }
        public bool BookDestroyed { get; }
        public IReadOnlyList<BookVolumeSnapshot> Volumes { get; }
    }
}
