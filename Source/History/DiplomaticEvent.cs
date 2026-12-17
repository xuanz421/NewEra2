using System;
using System.Collections.Generic;
using System.Linq;
using NewEra2.Core;

namespace NewEra2.History
{
    public sealed class DiplomaticEvent
    {
        public long NativeId;
        public string Name;
        public long[] KingdomIds;
        public string[] KingdomNames;
        public int AttackerCount;

        internal bool Involves(long id) => KingdomIds != null && Array.IndexOf(KingdomIds, id) >= 0;
    }

    public sealed partial class Ne2HistorySystem
    {
        internal void RecordWar(War war, WarWinner? outcome)
        {
            if (SmoothLoader.isLoading() || war?.data == null) return;
            var attackers = war.getAttackers().Where(IsParty).ToList();
            var defenders = war.getDefenders().Where(IsParty).ToList();
            if (attackers.Count == 0 && IsParty(war.main_attacker)) attackers.Add(war.main_attacker);
            if (defenders.Count == 0 && IsParty(war.main_defender)) defenders.Add(war.main_defender);
            string category = outcome switch
            {
                null => "war_started",
                WarWinner.Peace => "war_peace",
                WarWinner.Attackers => "war_attackers_won",
                WarWinner.Defenders => "war_defenders_won",
                WarWinner.Merged => "war_merged",
                _ => "war_ended"
            };
            RecordDiplomacy(category, war.getID(), war.name, attackers.Concat(defenders), attackers.Count);
        }

        internal void RecordAlliance(Alliance alliance, bool dissolved)
        {
            if (SmoothLoader.isLoading() || alliance?.data == null) return;
            RecordDiplomacy(dissolved ? "alliance_dissolved" : "alliance_formed", alliance.getID(),
                alliance.name, alliance.kingdoms_hashset.Where(IsParty), 0);
        }

        private static bool IsParty(Kingdom kingdom) => kingdom?.data != null && kingdom.isCiv();

        private void RecordDiplomacy(string category, long nativeId, string name, IEnumerable<Kingdom> participants, int attackers)
        {
            var parties = participants.ToArray();
            if (parties.Length == 0) return;
            var primary = parties[0];
            AddEntry(new Ne2HistoryEntry
            {
                Year = Date.getCurrentYear(),
                System = NodeSystemKind.Management,
                SubCategory = category,
                TitleKey = "ne2.history." + category,
                EntityType = Ne2HistoryEntityType.Kingdom,
                EntityId = primary.getID(),
                EntityName = primary.name,
                ColorHex = GetColorHex(primary.getColor()),
                Diplomacy = new DiplomaticEvent
                {
                    NativeId = nativeId,
                    Name = name,
                    KingdomIds = parties.Select(party => party.getID()).ToArray(),
                    KingdomNames = parties.Select(party => party.name).ToArray(),
                    AttackerCount = attackers
                },
                Tags = new[] { NodeTagLibrary.Administration }
            });
        }
    }
}
