using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NewEra2.Const;

namespace NewEra2.Clans
{
    /// <summary>
    /// Per-affair runtime and persisted state inside a Clan.
    /// </summary>
    public sealed class ClanAffairEntryState
    {
        public string AffairId;
        public int Level;
        public float UpgradeProgress;
        public int DeficitYears;
        public bool ManualPaused;
        public bool AiPaused;
        public bool SuspendedByDeficit;

        public bool IsOperating => Level > 0 && !ManualPaused && !AiPaused && !SuspendedByDeficit;
        public int EffectiveLevel => IsOperating ? Level : 0;
    }

    /// <summary>
    /// Per-clan persistent state for Plan 2.2 Clan Affairs System.
    /// Stored on Clan.data under isolated ne2_clan_* keys without touching vanilla ClanTrait storage.
    /// </summary>
    public sealed class ClanAffairsState
    {
        public bool Initialized;
        public int LastProcessedYear = int.MinValue;
        public float Treasury;
        public float Influence;
        public string TutoringFocusId = ClanTutoringFocusLibrary.BalancedId;
        public bool ManualFocusLocked;
        public string PriorityAffairId = string.Empty;
        public bool ManualPriorityLocked;
        public long LastDecisionChiefId = -1L;
        public int LastDecisionYear = int.MinValue;
        public string OriginNote = string.Empty;

        // Runtime-only diagnostics for UI display
        public float LastAnnualIncome;
        public float LastAnnualUpkeep;
        public float LastAnnualInvested;
        public int LastTutoredCount;
        public bool SeatCityDistressed;

        public readonly Dictionary<string, ClanAffairEntryState> Affairs =
            new Dictionary<string, ClanAffairEntryState>(StringComparer.Ordinal);

        public ClanAffairEntryState GetOrCreateAffair(string affairId)
        {
            if (string.IsNullOrEmpty(affairId)) return null;
            if (!Affairs.TryGetValue(affairId, out var entry))
            {
                entry = new ClanAffairEntryState { AffairId = affairId };
                Affairs[affairId] = entry;
            }
            return entry;
        }

        public void LoadFrom(Clan clan)
        {
            Affairs.Clear();
            LastAnnualIncome = 0f;
            LastAnnualUpkeep = 0f;
            LastAnnualInvested = 0f;
            LastTutoredCount = 0;
            SeatCityDistressed = false;

            if (clan?.data == null)
            {
                Initialized = true;
                return;
            }

            clan.data.get(Ne2Const.DataClanInitialized, out bool init, false);
            clan.data.get(Ne2Const.DataClanLastYear, out int lastYear, int.MinValue);
            clan.data.get(Ne2Const.DataClanTreasury, out float treasury, 0f);
            clan.data.get(Ne2Const.DataClanInfluence, out float influence, 0f);
            clan.data.get(Ne2Const.DataClanFocus, out string focusId, ClanTutoringFocusLibrary.BalancedId);
            clan.data.get(Ne2Const.DataClanFocusManual, out bool focusManual, false);
            clan.data.get(Ne2Const.DataClanPriorityAffair, out string prioId, string.Empty);
            clan.data.get(Ne2Const.DataClanPriorityManual, out bool prioManual, false);
            clan.data.get(Ne2Const.DataClanDecisionChiefId, out long decChiefId, -1L);
            clan.data.get(Ne2Const.DataClanDecisionYear, out int decYear, int.MinValue);
            clan.data.get(Ne2Const.DataClanOriginNote, out string originNote, string.Empty);
            clan.data.get(Ne2Const.DataClanAffairs, out string affairsRaw, string.Empty);

            Initialized = init;
            LastProcessedYear = lastYear;
            Treasury = !float.IsNaN(treasury) && treasury > 0f ? treasury : 0f;
            Influence = !float.IsNaN(influence) && influence > 0f ? influence : 0f;
            TutoringFocusId = string.IsNullOrWhiteSpace(focusId) ? ClanTutoringFocusLibrary.BalancedId : focusId;
            ManualFocusLocked = focusManual;
            PriorityAffairId = prioId ?? string.Empty;
            ManualPriorityLocked = prioManual;
            LastDecisionChiefId = decChiefId;
            LastDecisionYear = decYear;
            OriginNote = originNote ?? string.Empty;
            DeserializeAffairs(affairsRaw, Affairs);

            if (!Initialized)
            {
                Initialized = true;
                // Newly founded clans begin with modest household starting funds
                Treasury = 12f;
                SaveTo(clan);
            }
        }

        public void SaveTo(Clan clan)
        {
            if (clan?.data == null) return;
            clan.data.set(Ne2Const.DataClanInitialized, Initialized);
            clan.data.set(Ne2Const.DataClanLastYear, LastProcessedYear);
            clan.data.set(Ne2Const.DataClanTreasury, Treasury);
            clan.data.set(Ne2Const.DataClanInfluence, Influence);
            clan.data.set(Ne2Const.DataClanFocus, TutoringFocusId ?? ClanTutoringFocusLibrary.BalancedId);
            clan.data.set(Ne2Const.DataClanFocusManual, ManualFocusLocked);
            clan.data.set(Ne2Const.DataClanPriorityAffair, PriorityAffairId ?? string.Empty);
            clan.data.set(Ne2Const.DataClanPriorityManual, ManualPriorityLocked);
            clan.data.set(Ne2Const.DataClanDecisionChiefId, LastDecisionChiefId);
            clan.data.set(Ne2Const.DataClanDecisionYear, LastDecisionYear);
            clan.data.set(Ne2Const.DataClanOriginNote, OriginNote ?? string.Empty);
            clan.data.set(Ne2Const.DataClanAffairs, SerializeAffairs(Affairs));
        }

        public static string SerializeAffairs(Dictionary<string, ClanAffairEntryState> entries)
        {
            if (entries == null || entries.Count == 0) return string.Empty;
            var keys = new List<string>(entries.Keys);
            keys.Sort(StringComparer.Ordinal);
            var sb = new StringBuilder();
            for (int i = 0; i < keys.Count; i++)
            {
                var e = entries[keys[i]];
                if (e == null || string.IsNullOrEmpty(e.AffairId)) continue;
                if (e.Level <= 0 && e.UpgradeProgress <= 0.001f && !e.ManualPaused && !e.AiPaused && e.DeficitYears <= 0)
                    continue;
                if (sb.Length > 0) sb.Append('|');
                sb.Append(e.AffairId).Append(':')
                  .Append(e.Level.ToString(CultureInfo.InvariantCulture)).Append(':')
                  .Append(e.UpgradeProgress.ToString("0.###", CultureInfo.InvariantCulture)).Append(':')
                  .Append(e.DeficitYears.ToString(CultureInfo.InvariantCulture)).Append(':')
                  .Append(e.ManualPaused ? '1' : '0').Append(':')
                  .Append(e.SuspendedByDeficit ? '1' : '0').Append(':')
                  .Append(e.AiPaused ? '1' : '0');
            }
            return sb.ToString();
        }

        public static void DeserializeAffairs(string raw, Dictionary<string, ClanAffairEntryState> target)
        {
            target.Clear();
            if (string.IsNullOrWhiteSpace(raw)) return;
            string[] items = raw.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < items.Length; i++)
            {
                string[] parts = items[i].Split(':');
                if (parts.Length < 5) continue;
                string id = parts[0].Trim();
                if (string.IsNullOrEmpty(id)) continue;
                int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int level);
                float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float progress);
                int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int deficit);
                bool manualPaused = parts[4] == "1";
                bool suspended = parts.Length >= 6 && parts[5] == "1";
                bool aiPaused = parts.Length >= 7 && parts[6] == "1";

                target[id] = new ClanAffairEntryState
                {
                    AffairId = id,
                    Level = Math.Max(0, level),
                    UpgradeProgress = progress > 0f && !float.IsNaN(progress) ? progress : 0f,
                    DeficitYears = Math.Max(0, deficit),
                    ManualPaused = manualPaused,
                    AiPaused = aiPaused,
                    SuspendedByDeficit = suspended
                };
            }
        }
    }

    public sealed class ClanAffairsManager
    {
        private readonly Dictionary<long, ClanAffairsState> _states = new Dictionary<long, ClanAffairsState>();

        public ClanAffairsState Get(Clan clan)
        {
            if (clan == null || clan.isRekt()) return null;
            long id = clan.getID();
            if (_states.TryGetValue(id, out var state)) return state;
            state = new ClanAffairsState();
            state.LoadFrom(clan);
            _states[id] = state;
            return state;
        }

        public void Remove(Clan clan)
        {
            if (clan == null) return;
            _states.Remove(clan.getID());
        }

        public void Clear() => _states.Clear();
    }
}
