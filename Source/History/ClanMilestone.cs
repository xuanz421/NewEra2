using NewEra2.Core;

namespace NewEra2.History
{
    public sealed class ClanMilestone
    {
        public long KingdomId;
        public long CityId;
        public long ActorId;
        public string ActorName;
        public long PreviousChiefId = -1L;
        public string PreviousChiefName;
    }

    public sealed partial class Ne2HistorySystem
    {
        internal void RecordClanEvent(Clan clan, string category, Actor actor, LeaderEntry previous = null)
        {
            if (SmoothLoader.isLoading() || clan?.data == null) return;
            var data = clan.data;
            AddEntry(new Ne2HistoryEntry
            {
                Year = Date.getCurrentYear(),
                System = NodeSystemKind.Management,
                SubCategory = category,
                TitleKey = "ne2.history." + category,
                EntityType = Ne2HistoryEntityType.Clan,
                EntityId = clan.getID(),
                EntityName = clan.name,
                ColorHex = GetColorHex(clan.getColor()),
                ClanEvent = new ClanMilestone
                {
                    KingdomId = actor == null ? data.founder_kingdom_id : actor.kingdom?.getID() ?? -1L,
                    CityId = actor == null ? data.founder_city_id : actor.city?.getID() ?? -1L,
                    ActorId = actor?.getID() ?? -1L,
                    ActorName = actor?.getName(),
                    PreviousChiefId = previous?.id ?? -1L,
                    PreviousChiefName = previous?.name
                },
                Tags = new[] { NodeTagLibrary.Administration }
            });
        }
    }
}
