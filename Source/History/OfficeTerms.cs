using System;
using System.Collections.Generic;
using NewEra2.Core;
using NewEra2.KingdomManagement;
using Newtonsoft.Json;

namespace NewEra2.History
{
    public enum OfficeRole { King, CityLeader, ChiefScientist, ChiefCulturalOfficer }

    public sealed class OfficeTerm
    {
        public OfficeRole Role;
        public long ActorId;
        public string ActorName;
        public long KingdomId;
        public string KingdomName;
        public long CityId;
        public string CityName;
        public long ClanId;
        public string ClanName;
        public long ReigningKingId;
        public string ReigningKingName;
        public bool FoundedClan;
        public int? ClanFoundedYear;
        public long RecommenderId = -1L;
        public string RecommenderName;
        public int? EndYear;
    }

    public sealed partial class Ne2HistorySystem
    {
        private const string LedgerKey = "ne2_history_v1";
        private readonly Dictionary<(OfficeRole Role, long Owner), Ne2HistoryEntry> _activeTerms = new();
        private MapStats _loadedWorld;
        private int _savedRevision;
        private bool _ledgerReadable;

        private void EnsureLoaded()
        {
            var stats = World.world?.map_stats;
            if (stats?.custom_data == null || stats == _loadedWorld) return;
            Clear();
            _loadedWorld = stats;
            _savedRevision = Revision;
            _ledgerReadable = true;
            LoadArchive();
            stats.custom_data.get(LedgerKey, out string raw, string.Empty);
            if (string.IsNullOrEmpty(raw)) return;
            try
            {
                var saved = JsonConvert.DeserializeObject<List<Ne2HistoryEntry>>(raw);
                if (saved == null) throw new JsonException("Invalid ledger data");
                foreach (var entry in saved)
                {
                    if (entry == null) continue;
                    _entries.Add(entry);
                    if (entry.Office != null && entry.SubCategory == "office" && !entry.Office.EndYear.HasValue)
                        _activeTerms[(entry.Office.Role, entry.EntityId)] = entry;
                }
                TrimLedger();
                if (_entries.Count != saved.Count) Revision++;
            }
            catch (JsonException error)
            {
                _ledgerReadable = false;
                UnityEngine.Debug.LogWarning($"[NewEra2] Failed to load history: {error.Message}");
            }
        }

        internal void SaveLedger()
        {
            if (_loadedWorld == null || _loadedWorld != World.world?.map_stats) return;
            if (_ledgerReadable && _savedRevision != Revision)
            {
                _loadedWorld.custom_data.set(LedgerKey, JsonConvert.SerializeObject(_entries));
                _savedRevision = Revision;
            }
            SaveArchive();
        }

        private void TrimLedger()
        {
            while (_entries.Count > MaxLedgerEntries)
            {
                int index = _entries.FindIndex(entry => entry.Office == null || entry.SubCategory != "office" || entry.Office.EndYear.HasValue);
                if (index < 0) break;
                _archive?.Retain(_entries[index]);
                _entries.RemoveAt(index);
            }
        }

        private static OfficeRole ChiefRole(KingdomChiefRole role) => role == KingdomChiefRole.ChiefScientist
            ? OfficeRole.ChiefScientist : OfficeRole.ChiefCulturalOfficer;

        internal void OnChiefChanged(Kingdom kingdom, Actor officer, KingdomChiefRole role, int year, Actor recommender) =>
            ChangeOffice(kingdom, officer?.city, officer, ChiefRole(role), year, recommender);

        internal void OnChiefClanFounded(Kingdom kingdom, Actor officer, Clan clan, KingdomChiefRole role)
        {
            if (SmoothLoader.isLoading() || kingdom?.data == null || officer == null || clan == null) return;
            EnsureLoaded();
            int year = Date.getCurrentYear();
            bool linked = _activeTerms.TryGetValue((ChiefRole(role), kingdom.getID()), out var entry)
                && entry.Office.ActorId == officer.getID();
            if (!linked)
            {
                if (_entries.Exists(saved => saved.Office?.FoundedClan == true && saved.Office.ClanId == clan.getID())) return;
                entry = CreateOfficeEntry(kingdom, officer.city, officer, ChiefRole(role), year);
                entry.SubCategory = "clan_founded";
                entry.Office.ReigningKingId = -1L;
                entry.Office.ReigningKingName = null;
            }
            else if (entry.Office.FoundedClan) return;
            entry.Office.ClanId = clan.getID();
            entry.Office.ClanName = clan.name;
            entry.Office.FoundedClan = true;
            entry.Office.ClanFoundedYear = year;
            if (linked)
            {
                _archive?.Observe(entry);
                Revision++;
            }
            else AddEntry(entry);
        }

        internal void EndOffice(OfficeRole role, long owner, int year)
        {
            if (SmoothLoader.isLoading()) return;
            EnsureLoaded();
            if (!_activeTerms.TryGetValue((role, owner), out var current)) return;
            current.Office.EndYear = Math.Max(year, current.Year);
            _activeTerms.Remove((role, owner));
            TrimLedger();
            Revision++;
        }

        internal void ChangeOffice(Kingdom kingdom, City city, Actor actor, OfficeRole role, int year, Actor recommender = null)
        {
            if (SmoothLoader.isLoading() || kingdom?.data == null) return;
            EnsureLoaded();
            bool local = role == OfficeRole.CityLeader;
            long owner = local ? city.getID() : kingdom.getID();
            if (_activeTerms.TryGetValue((role, owner), out var current))
            {
                if (actor != null && current.Office.ActorId == actor.getID()) return;
                EndOffice(role, owner, year);
            }
            if (actor == null || actor.isRekt()) return;
            var entry = CreateOfficeEntry(kingdom, city, actor, role, year);
            entry.Office.RecommenderId = recommender?.getID() ?? -1L;
            entry.Office.RecommenderName = recommender?.getName();
            _activeTerms[(role, owner)] = entry;
            AddEntry(entry);
        }

        private static Ne2HistoryEntry CreateOfficeEntry(Kingdom kingdom, City city, Actor actor, OfficeRole role, int year)
        {
            bool local = role == OfficeRole.CityLeader;
            var clan = actor.hasClan() ? actor.clan : null;
            var king = kingdom.king;
            return new Ne2HistoryEntry
            {
                Year = year,
                System = NodeSystemKind.Management,
                SubCategory = "office",
                EntityType = local ? Ne2HistoryEntityType.City : Ne2HistoryEntityType.Kingdom,
                EntityId = local ? city.getID() : kingdom.getID(),
                EntityName = local ? city.name : kingdom.name,
                ColorHex = GetColorHex(kingdom.getColor()),
                TitleKey = role switch
                {
                    OfficeRole.King => "ne2.history.king",
                    OfficeRole.CityLeader => "ne2.history.city_leader",
                    OfficeRole.ChiefScientist => "ne2.academy.row_chief",
                    _ => "ne2.library.row_chief"
                },
                Tags = new[] { NodeTagLibrary.Administration },
                Office = new OfficeTerm
                {
                    Role = role,
                    ActorId = actor.getID(),
                    ActorName = actor.getName(),
                    KingdomId = kingdom.getID(),
                    KingdomName = kingdom.name,
                    CityId = city?.getID() ?? -1L,
                    CityName = city?.name,
                    ClanId = clan?.getID() ?? -1L,
                    ClanName = clan?.name,
                    ReigningKingId = king?.getID() ?? -1L,
                    ReigningKingName = king?.getName()
                }
            };
        }

        internal IEnumerable<Ne2HistoryEntry> FindTerms(long actorId = -1L, long cityId = -1L, long kingdomId = -1L, long clanId = -1L)
        {
            foreach (var entry in Entries)
            {
                var term = entry.Office;
                if (term == null || entry.SubCategory != "office" || actorId >= 0 && actorId != term.ActorId || cityId >= 0 && cityId != term.CityId
                    || kingdomId >= 0 && kingdomId != term.KingdomId || clanId >= 0 && clanId != term.ClanId) continue;
                yield return entry;
            }
        }
    }
}
