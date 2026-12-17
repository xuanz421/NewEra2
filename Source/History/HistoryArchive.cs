using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace NewEra2.History
{
    internal sealed class ArchiveSubject
    {
        public Ne2HistoryEntityType Type;
        public long Id;
        public string Name;
        public int AddedYear;
        public int? FirstYear;
        public int PausedAt;
    }

    internal sealed class HistoryArchive
    {
        public List<ArchiveSubject> Subjects = new List<ArchiveSubject>();
        public List<Ne2HistoryEntry> Retained = new List<Ne2HistoryEntry>();

        // Increment only when a player stops tracking. Older saves start in generation zero.
        public int Generation;
        internal bool Dirty;

        internal ArchiveSubject Find(Ne2HistoryEntityType type, long id) => Subjects.Find(item => item.Type == type && item.Id == id);

        internal static bool Matches(Ne2HistoryEntry entry, Ne2HistoryEntityType type, long id) => type switch
        {
            Ne2HistoryEntityType.Kingdom => entry.MatchesKingdom(id) && entry.SubCategory != "clan_succession",
            Ne2HistoryEntityType.City => entry.ClanEvent == null && entry.MatchesCity(id),
            Ne2HistoryEntityType.Culture => entry.EntityType == type && entry.EntityId == id,
            Ne2HistoryEntityType.Clan => entry.MatchesClan(id),
            Ne2HistoryEntityType.Actor => entry.MatchesActor(id),
            _ => false
        };

        internal static string LiveName(Ne2HistoryEntityType type, long id)
        {
            var world = World.world;
            switch (type)
            {
                case Ne2HistoryEntityType.Kingdom:
                    var kingdom = world?.kingdoms?.get(id);
                    return kingdom != null && !kingdom.isRekt() ? kingdom.name : null;
                case Ne2HistoryEntityType.City:
                    var city = world?.cities?.get(id);
                    return city != null && !city.isRekt() ? city.name : null;
                case Ne2HistoryEntityType.Culture:
                    var culture = world?.cultures?.get(id);
                    return culture != null && !culture.isRekt() ? culture.name : null;
                case Ne2HistoryEntityType.Clan:
                    var clan = world?.clans?.get(id);
                    return clan != null && !clan.isRekt() ? clan.name : null;
                case Ne2HistoryEntityType.Actor:
                    var actor = world?.units?.get(id);
                    return actor != null && !actor.isRekt() && actor.isAlive() ? actor.getName() : null;
                default: return null;
            }
        }

        internal bool Add(Ne2HistoryEntityType type, long id, IReadOnlyList<Ne2HistoryEntry> recent)
        {
            if (id < 0 || Find(type, id) != null) return false;
            string name = LiveName(type, id);
            if (string.IsNullOrEmpty(name)) return false;
            var subject = new ArchiveSubject { Type = type, Id = id, Name = name, AddedYear = Date.getCurrentYear() };
            Subjects.Add(subject);
            Dirty = true;
            foreach (var entry in recent) Observe(subject, entry);
            foreach (var entry in Retained) Observe(subject, entry);
            return true;
        }

        internal void ToggleTracking(ArchiveSubject subject, IReadOnlyList<Ne2HistoryEntry> recent)
        {
            Dirty = true;
            if (subject.PausedAt == 0)
            {
                subject.PausedAt = ++Generation;
                return;
            }
            subject.PausedAt = 0;
            foreach (var entry in recent) Observe(subject, entry);
            foreach (var entry in Retained) Observe(subject, entry);
        }

        private static bool Covers(ArchiveSubject subject, Ne2HistoryEntry entry) =>
            (subject.PausedAt == 0 || entry.ArchiveGeneration < subject.PausedAt || IsMilestone(entry))
            && Matches(entry, subject.Type, subject.Id);

        private void Observe(ArchiveSubject subject, Ne2HistoryEntry entry)
        {
            if ((!subject.FirstYear.HasValue || entry.Year < subject.FirstYear.Value) && Covers(subject, entry))
            {
                subject.FirstYear = entry.Year;
                Dirty = true;
            }
        }

        internal void Observe(Ne2HistoryEntry entry)
        {
            foreach (var subject in Subjects) Observe(subject, entry);
        }

        // Public milestones survive even when the last personal archive is removed.
        internal static bool IsMilestone(Ne2HistoryEntry entry) =>
            entry.Territory != null || entry.Diplomacy != null || entry.Office?.Role == OfficeRole.King
            || entry.Office?.FoundedClan == true || entry.SubCategory is "era" or "clan_created" or "clan_ended"
                or "kingdom_created" or "kingdom_ended" or "city_created" or "city_ended"
            || (entry.EntityType == Ne2HistoryEntityType.Culture && entry.NodeId?.StartsWith("civ_core_", StringComparison.Ordinal) == true);

        private bool Referenced(Ne2HistoryEntry entry)
        {
            if (IsMilestone(entry)) return true;
            foreach (var subject in Subjects)
                if (Covers(subject, entry)) return true;
            return false;
        }

        internal void Retain(Ne2HistoryEntry entry)
        {
            if (!Referenced(entry)) return;
            Retained.Add(entry);
            Dirty = true;
        }

        internal bool DeleteArchive(Ne2HistoryEntityType type, long id)
        {
            var subject = Find(type, id);
            if (subject == null) return false;
            Subjects.Remove(subject);
            Dirty = true;
            Retained.RemoveAll(entry => !Referenced(entry));
            return true;
        }
    }

    public sealed partial class Ne2HistorySystem
    {
        private const string ArchiveKey = "ne2_archive_v1";
        private HistoryArchive _archive = new HistoryArchive();

        internal HistoryArchive Archive
        {
            get
            {
                EnsureLoaded();
                return _archive;
            }
        }

        private void LoadArchive()
        {
            _loadedWorld.custom_data.get(ArchiveKey, out string raw, string.Empty);
            if (string.IsNullOrEmpty(raw)) return;
            try
            {
                var saved = JsonConvert.DeserializeObject<HistoryArchive>(raw);
                if (saved?.Subjects == null || saved.Retained == null || saved.Subjects.Exists(item => item == null || item.Id < 0)
                    || saved.Retained.Exists(entry => entry == null)) throw new JsonException("Invalid archive data");
                _archive = saved;
            }
            catch (JsonException error)
            {
                _archive = null;
                UnityEngine.Debug.LogWarning($"[NewEra2] Failed to load archive: {error.Message}");
            }
        }

        private void SaveArchive()
        {
            if (_archive == null) return;
            foreach (var subject in _archive.Subjects)
            {
                string name = HistoryArchive.LiveName(subject.Type, subject.Id);
                if (name == null || name == subject.Name) continue;
                subject.Name = name;
                _archive.Dirty = true;
            }
            if (!_archive.Dirty) return;
            _loadedWorld.custom_data.set(ArchiveKey, _archive.Subjects.Count == 0 && _archive.Retained.Count == 0
                ? string.Empty : JsonConvert.SerializeObject(_archive, new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore }));
            _archive.Dirty = false;
        }
    }
}
