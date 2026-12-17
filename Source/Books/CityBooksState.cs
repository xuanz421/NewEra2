using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace NewEra2.Books
{
    internal sealed class CityBooksState
    {
        [JsonIgnore]
        public int Revision { get; set; }
        public int LastProcessedYear { get; set; } = int.MinValue;
        public long ScatteredKingdomId { get; set; } = -1;
        public List<CityBookRecord> Local { get; set; } = new List<CityBookRecord>();
        public List<CityBookRecord> Scattered { get; set; } = new List<CityBookRecord>();
        public List<BookWritingJob> Writing { get; set; } = new List<BookWritingJob>();
    }

    internal sealed class CityBookRecord
    {
        public string Id { get; set; }
        public BookKind Kind { get; set; }
        public string GroupId { get; set; }
        public BookSource Source { get; set; }
        public long SourceCityId { get; set; }
        public long SourceKingdomId { get; set; }
        public float Strength { get; set; }
        public long NativeBookId { get; set; } = -1L;
        public List<BookVolumeSnapshot> Volumes { get; set; } = new List<BookVolumeSnapshot>();

        public bool Contains(string volumeId)
        {
            for (int i = 0; i < Volumes.Count; i++)
            {
                if (Volumes[i].Id == volumeId) return true;
            }
            return false;
        }

        internal List<BookVolumeSnapshot> RemoveVolumes(Predicate<BookVolumeSnapshot> shouldRemove)
        {
            var lost = new List<BookVolumeSnapshot>();
            Volumes.RemoveAll(volume =>
            {
                if (!shouldRemove(volume)) return false;
                lost.Add(volume);
                return true;
            });
            return lost;
        }

        public CityBookSnapshot Snapshot() =>
            new CityBookSnapshot(Id, Kind, GroupId, Source, SourceCityId, SourceKingdomId, Strength, Volumes, NativeBookId);
    }

    internal sealed class BookWritingJob
    {
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public ImprovementEdition Edition { get; set; }
        public string VolumeId { get; set; }
        public string GroupId { get; set; }
        public BookKind Kind { get; set; }
        public long KingdomId { get; set; }
        public int QueuedYear { get; set; }
        public int RemainingYears { get; set; }
    }
}
