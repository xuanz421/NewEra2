using System;
using System.Collections.Generic;
using NeoModLoader.General;
using NewEra2.CityResearch;
using NewEra2.Civilization;
using NewEra2.Core;
using NewEra2.KingdomManagement;
using UnityEngine;

namespace NewEra2.History
{
    public enum Ne2HistoryEntityType
    {
        None = 0,
        Culture = 1,
        Kingdom = 2,
        City = 3,
        Clan = 4,
        Actor = 5
    }

    public sealed class TerritoryChange
    {
        public long FromId;
        public string FromName;
        public long ToId;
        public string ToName;

        internal bool Involves(long id) => FromId == id || ToId == id;
    }

    public sealed class Ne2HistoryEntry
    {
        public int Year;
        [Newtonsoft.Json.JsonProperty(DefaultValueHandling = Newtonsoft.Json.DefaultValueHandling.Ignore)]
        public int ArchiveGeneration;
        public NodeSystemKind System;
        public string SubCategory = string.Empty;
        public Ne2HistoryEntityType EntityType;
        public long EntityId = -1L;
        public string EntityName = string.Empty;
        public string ColorHex = "#FFFFFF";
        public string NodeId = string.Empty;
        public string TitleKey = string.Empty;
        public string DetailText = string.Empty;
        public long ResearcherId = -1L;
        public bool Eureka;
        public string[] Tags = Array.Empty<string>();
        public OfficeTerm Office;
        public TerritoryChange Territory;
        public DiplomaticEvent Diplomacy;
        public ClanMilestone ClanEvent;
        public long DecisionMakerId = -1L;
        public string DecisionMakerName;

        internal bool MatchesKingdom(long id) => id >= 0 && (Office?.KingdomId == id || ClanEvent?.KingdomId == id || Diplomacy?.Involves(id) == true
            || (EntityType == Ne2HistoryEntityType.Kingdom ? EntityId == id : Territory?.Involves(id) == true));

        internal bool MatchesClan(long id) => id >= 0 && (Office?.ClanId == id || EntityType == Ne2HistoryEntityType.Clan && EntityId == id);

        internal bool MatchesActor(long id) => id >= 0 && (Office?.ActorId == id || Office?.RecommenderId == id
            || DecisionMakerId == id || ResearcherId == id || ClanEvent?.ActorId == id || ClanEvent?.PreviousChiefId == id);

        internal bool MatchesCity(long id) => id >= 0 && (Office?.CityId == id || ClanEvent?.CityId == id
            || (EntityType == Ne2HistoryEntityType.City ? EntityId == id : Territory?.Involves(id) == true));
    }

    /// <summary>
    /// Dual-track historical broadcast system:
    /// - Track 1 (Native WorldLog): strictly major milestones only (civ_core_* hubs & Culture Era Advancements with Era Title).
    /// - Track 2 (Mod Multi-Dimensional Ledger): full scrollable filterable evolution log across all 4 systems.
    /// </summary>
    public sealed partial class Ne2HistorySystem
    {
        public const string WorldLogCivCoreId = "ne2_worldlog_civ_core";
        public const string WorldLogEraAdvanceId = "ne2_worldlog_era_advance";
        public const int MaxLedgerEntries = 1500;

        private readonly List<Ne2HistoryEntry> _entries = new List<Ne2HistoryEntry>(256);
        private bool _worldLogRegistered;

        public IReadOnlyList<Ne2HistoryEntry> Entries
        {
            get
            {
                EnsureLoaded();
                return _entries;
            }
        }
        public int WorldLogBroadcastCount { get; private set; }
        public int Revision { get; private set; }

        public void RegisterWorldLogAssets()
        {
            if (_worldLogRegistered || AssetManager.world_log_library == null) return;
            _worldLogRegistered = true;

            if (AssetManager.world_log_library.get(WorldLogCivCoreId) == null)
            {
                AssetManager.world_log_library.add(new WorldLogAsset
                {
                    id = WorldLogCivCoreId,
                    group = "cultures",
                    path_icon = "ui/Icons/iconKnowledge",
                    text_replacer = FormatCivCoreLog
                });
            }

            if (AssetManager.world_log_library.get(WorldLogEraAdvanceId) == null)
            {
                AssetManager.world_log_library.add(new WorldLogAsset
                {
                    id = WorldLogEraAdvanceId,
                    group = "cultures",
                    path_icon = "ui/Icons/iconFavoriteStar",
                    text_replacer = FormatEraAdvanceLog
                });
            }
        }

        private static void FormatCivCoreLog(WorldLogMessage message, ref string text)
        {
            string subject = message.getSpecial(1);
            string nodeKey = "ne2_civ_" + message.special2 + "_name";
            string nodeName = LM.Has(nodeKey) ? LM.Get(nodeKey) : message.special2;
            text = text.Replace("$subject$", subject).Replace("$node$", nodeName);
        }

        private static void FormatEraAdvanceLog(WorldLogMessage message, ref string text)
        {
            string subject = message.getSpecial(1);
            string eraRoman = message.special2;
            string titleKey = message.special3;
            string eraTitle = !string.IsNullOrEmpty(titleKey) && LM.Has(titleKey) ? LM.Get(titleKey) : titleKey;
            text = text.Replace("$subject$", subject).Replace("$era$", eraRoman).Replace("$title$", eraTitle);
        }

        public void OnCivNodeCompleted(Culture culture, CivNodeAsset node, int year)
        {
            if (culture == null || node == null || SmoothLoader.isLoading()) return;
            if (node.Kind == CivNodeKind.Root) return;

            string color = GetColorHex(culture.getColor());
            string subCat = node.Kind == CivNodeKind.Core ? "core"
                : node.Kind == CivNodeKind.Specialization ? "spec" : "civ";
            var tags = new string[node.Tags.Count];
            for (int i = 0; i < node.Tags.Count; i++) tags[i] = node.Tags[i];

            AddEntry(new Ne2HistoryEntry
            {
                Year = year,
                System = NodeSystemKind.Civilization,
                SubCategory = subCat,
                EntityType = Ne2HistoryEntityType.Culture,
                EntityId = culture.getID(),
                EntityName = culture.name ?? string.Empty,
                ColorHex = color,
                NodeId = node.id,
                TitleKey = node.NameKey,
                Tags = tags
            });

            // Track 1: native WorldLog strictly for civ_core_* core hubs
            if (node.Kind == CivNodeKind.Core && IsLiveCulture(culture))
            {
                var asset = AssetManager.world_log_library?.get(WorldLogCivCoreId);
                if (asset != null)
                {
                    var msg = new WorldLogMessage(asset, culture.name, node.id)
                    {
                        color_special1 = culture.getColor().getColorText()
                    };
                    if (TryFindCultureLocation(culture, out var loc))
                        msg.location = loc;
                    msg.add();
                    WorldLogBroadcastCount++;
                }
            }
        }

        public void OnCultureEraAdvanced(Culture culture, int eraLevel, string titleKey, Dictionary<string, float> deltaAmps, int year)
        {
            if (culture == null || SmoothLoader.isLoading()) return;

            string color = GetColorHex(culture.getColor());
            string roman = eraLevel switch { 1 => "I", 2 => "II", 3 => "III", _ => "IV" };
            var tagList = new List<string>();
            if (deltaAmps != null)
            {
                foreach (var pair in deltaAmps)
                    tagList.Add(pair.Key);
            }

            AddEntry(new Ne2HistoryEntry
            {
                Year = year,
                System = NodeSystemKind.Civilization,
                SubCategory = "era",
                EntityType = Ne2HistoryEntityType.Culture,
                EntityId = culture.getID(),
                EntityName = culture.name ?? string.Empty,
                ColorHex = color,
                NodeId = "era_" + eraLevel,
                TitleKey = titleKey ?? string.Empty,
                DetailText = roman,
                Tags = tagList.ToArray()
            });

            // Track 1: native WorldLog for Culture Era Advancement with Era Title
            if (IsLiveCulture(culture))
            {
                var asset = AssetManager.world_log_library?.get(WorldLogEraAdvanceId);
                if (asset != null)
                {
                    var msg = new WorldLogMessage(asset, culture.name, roman, titleKey ?? string.Empty)
                    {
                        color_special1 = culture.getColor().getColorText()
                    };
                    if (TryFindCultureLocation(culture, out var loc))
                        msg.location = loc;
                    msg.add();
                    WorldLogBroadcastCount++;
                }
            }
        }

        public void OnKingdomDevCompleted(Kingdom kingdom, KingdomDevNodeAsset node)
        {
            if (kingdom == null || node == null || SmoothLoader.isLoading()) return;
            if (node.acquisition == KingdomDevAcquisition.InitialGrant) return;

            int year = World.world?.map_stats != null ? Date.getCurrentYear() : 0;
            var tags = node.tag_ids != null ? node.tag_ids.ToArray() : Array.Empty<string>();
            AddEntry(new Ne2HistoryEntry
            {
                Year = year,
                System = NodeSystemKind.Development,
                SubCategory = node.path_id ?? string.Empty,
                EntityType = Ne2HistoryEntityType.Kingdom,
                EntityId = kingdom.getID(),
                EntityName = kingdom.name ?? string.Empty,
                ColorHex = GetColorHex(kingdom.getColor()),
                NodeId = node.id,
                TitleKey = node.getLocaleID(),
                Tags = tags
            });
        }

        public void OnManagementChanged(Kingdom kingdom, string groupId, string mgtNodeId, bool byPlayer)
            => RecordManagement(kingdom, groupId, mgtNodeId, byPlayer, false);

        internal void RecordManagement(Kingdom kingdom, string groupId, string mgtNodeId, bool byPlayer, bool qualification)
        {
            if (kingdom == null || string.IsNullOrEmpty(mgtNodeId) || SmoothLoader.isLoading()) return;
            var king = byPlayer || qualification ? null : kingdom.king;
            if (king != null && (king.isRekt() || !king.isAlive())) king = null;
            int year = World.world?.map_stats != null ? Date.getCurrentYear() : 0;
            AddEntry(new Ne2HistoryEntry
            {
                Year = year,
                System = NodeSystemKind.Management,
                SubCategory = groupId ?? string.Empty,
                EntityType = Ne2HistoryEntityType.Kingdom,
                EntityId = kingdom.getID(),
                EntityName = kingdom.name ?? string.Empty,
                ColorHex = GetColorHex(kingdom.getColor()),
                NodeId = mgtNodeId,
                TitleKey = "ne2_mgt_" + mgtNodeId + "_name",
                DetailText = qualification ? "qualification" : byPlayer ? "god" : king != null ? "king" : "automatic",
                DecisionMakerId = king?.getID() ?? -1L,
                DecisionMakerName = king?.getName(),
                Tags = new[] { NodeTagLibrary.Administration }
            });
        }

        internal void RecordCityTransfer(City city, Kingdom previous, Kingdom current)
        {
            if (SmoothLoader.isLoading() || previous == current || previous?.data == null || current?.data == null
                || !previous.isCiv() || !current.isCiv() || city?.kingdom != current) return;
            AddEntry(new Ne2HistoryEntry
            {
                Year = Date.getCurrentYear(),
                System = NodeSystemKind.Management,
                SubCategory = "city_transfer",
                EntityType = Ne2HistoryEntityType.City,
                EntityId = city.getID(),
                EntityName = city.name,
                ColorHex = GetColorHex(current.getColor()),
                TitleKey = "ne2.history.city_transfer",
                Territory = new TerritoryChange
                {
                    FromId = previous.getID(), FromName = previous.name,
                    ToId = current.getID(), ToName = current.name
                },
                Tags = new[] { NodeTagLibrary.Administration }
            });
        }

        internal void RecordCapitalMove(Kingdom kingdom, long previousId, string previousName, City current, bool reestablished)
        {
            if (SmoothLoader.isLoading() || current?.data == null || previousId == current.getID()
                || kingdom?.capital != current || !kingdom.isCiv() || current.kingdom != kingdom
                || !current.isAlive()) return;
            string category = reestablished ? "capital_reestablished" : "capital_move";
            AddEntry(new Ne2HistoryEntry
            {
                Year = Date.getCurrentYear(),
                System = NodeSystemKind.Management,
                SubCategory = category,
                EntityType = Ne2HistoryEntityType.Kingdom,
                EntityId = kingdom.getID(),
                EntityName = kingdom.name,
                ColorHex = GetColorHex(kingdom.getColor()),
                TitleKey = "ne2.history." + category,
                Territory = new TerritoryChange
                {
                    FromId = previousId, FromName = previousName,
                    ToId = current.getID(), ToName = current.name
                },
                Tags = new[] { NodeTagLibrary.Administration }
            });
        }

        public void OnCityTechCompleted(City city, CityTechnologyAsset tech, int year, Actor researcher = null, bool eureka = false)
        {
            if (city == null || tech == null || tech.IsInitialGrant || SmoothLoader.isLoading()) return;
            var tags = new string[tech.Tags.Count];
            for (int i = 0; i < tech.Tags.Count; i++) tags[i] = tech.Tags[i];
            AddEntry(new Ne2HistoryEntry
            {
                Year = year,
                System = NodeSystemKind.Technology,
                SubCategory = tech.CodexGroupId ?? "craft",
                EntityType = Ne2HistoryEntityType.City,
                EntityId = city.getID(),
                EntityName = city.name ?? string.Empty,
                ColorHex = GetColorHex(city.kingdom?.getColor()),
                NodeId = tech.Id,
                ResearcherId = researcher?.getID() ?? -1L,
                Eureka = eureka,
                DetailText = researcher?.getName() ?? string.Empty,
                TitleKey = "ne2_tech_" + tech.Id + "_name",
                Tags = tags
            });
        }

        internal void RecordLifecycle(Ne2HistoryEntityType type, long id, string name, string category)
        {
            if (SmoothLoader.isLoading() || id < 0 || World.world?.map_stats?.custom_data == null) return;
            AddEntry(new Ne2HistoryEntry
            {
                Year = Date.getCurrentYear(),
                System = NodeSystemKind.Management,
                EntityType = type,
                EntityId = id,
                EntityName = name,
                SubCategory = category,
                TitleKey = "ne2.history." + category
            });
        }

        private void AddEntry(Ne2HistoryEntry entry)
        {
            EnsureLoaded();
            entry.ArchiveGeneration = _archive?.Generation ?? 0;
            _entries.Add(entry);
            _archive?.Observe(entry);
            TrimLedger();
            Revision++;
        }

        public void Clear()
        {
            _entries.Clear();
            _archive = new HistoryArchive();
            _activeTerms.Clear();
            _loadedWorld = null;
            WorldLogBroadcastCount = 0;
            Revision++;
        }

        private static bool IsLiveCulture(Culture culture)
            => World.world?.cultures != null && World.world.cultures.get(culture.getID()) == culture;

        private static bool TryFindCultureLocation(Culture culture, out Vector2 location)
        {
            location = Vector2.zero;
            if (World.world?.cities?.list == null) return false;
            for (int i = 0; i < World.world.cities.list.Count; i++)
            {
                var c = World.world.cities.list[i];
                if (c != null && !c.isRekt() && c.culture == culture)
                {
                    location = c.last_city_center;
                    return true;
                }
            }
            return false;
        }

        private static string GetColorHex(ColorAsset asset)
        {
            return asset != null && !string.IsNullOrEmpty(asset.color_text) ? asset.color_text : "#FFE066";
        }
    }
}
