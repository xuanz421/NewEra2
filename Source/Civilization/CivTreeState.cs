using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NewEra2.Const;

namespace NewEra2.Civilization
{
    /// <summary>
    /// Per-culture persistent state for the Civilization Tree.
    /// Stores completed node IDs (never regresses) and per-node parallel XP progress
    /// inside Culture.data using isolated ne2_ keys.
    /// </summary>
    public sealed class CivTreeState
    {
        public readonly HashSet<string> OwnedNodes = new HashSet<string>();
        public readonly Dictionary<string, float> NodeXp = new Dictionary<string, float>();
        public readonly Dictionary<string, float> LastYearGain = new Dictionary<string, float>();

        public int LastProcessedYear = int.MinValue;
        public bool Initialized;

        // Runtime-only diagnostics snapshot for UI inspection
        public int LastTotalPopulation;
        public int LastCorePopulation;
        public float LastAverageCoreIntelligence;
        public string LastDominantKingdomName = string.Empty;
        public bool LastDominantUsedPopulationFallback;

        public void EnsureRootUnlocked(string rootNodeId)
        {
            if (string.IsNullOrEmpty(rootNodeId)) return;
            if (OwnedNodes.Add(rootNodeId))
                NodeXp.Remove(rootNodeId);
            Initialized = true;
        }

        public float GetXp(string nodeId)
        {
            return NodeXp.TryGetValue(nodeId, out float xp) ? xp : 0f;
        }

        public float GetLastGain(string nodeId)
        {
            return LastYearGain.TryGetValue(nodeId, out float gain) ? gain : 0f;
        }

        public void LoadFrom(Culture culture, string rootNodeId)
        {
            OwnedNodes.Clear();
            NodeXp.Clear();
            LastYearGain.Clear();

            if (culture?.data == null)
            {
                EnsureRootUnlocked(rootNodeId);
                return;
            }

            culture.data.get(Ne2Const.DataCivInitialized, out bool init, false);
            culture.data.get(Ne2Const.DataCivLastYear, out int lastYear, int.MinValue);
            culture.data.get(Ne2Const.DataCivOwned, out string ownedRaw, string.Empty);
            culture.data.get(Ne2Const.DataCivXp, out string xpRaw, string.Empty);

            Initialized = init;
            LastProcessedYear = lastYear;
            DeserializeOwned(ownedRaw, OwnedNodes);
            DeserializeXp(xpRaw, NodeXp);

            if (!Initialized || !OwnedNodes.Contains(rootNodeId))
            {
                EnsureRootUnlocked(rootNodeId);
                SaveTo(culture);
            }
        }

        public void SaveTo(Culture culture)
        {
            if (culture?.data == null) return;
            culture.data.set(Ne2Const.DataCivInitialized, Initialized);
            culture.data.set(Ne2Const.DataCivLastYear, LastProcessedYear);
            culture.data.set(Ne2Const.DataCivOwned, SerializeOwned(OwnedNodes));
            culture.data.set(Ne2Const.DataCivXp, SerializeXp(NodeXp));
        }

        public static string SerializeOwned(HashSet<string> owned)
        {
            if (owned == null || owned.Count == 0) return string.Empty;
            var list = new List<string>(owned);
            list.Sort(StringComparer.Ordinal);
            return string.Join(",", list);
        }

        public static void DeserializeOwned(string raw, HashSet<string> target)
        {
            target.Clear();
            if (string.IsNullOrWhiteSpace(raw)) return;
            string[] parts = raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                string trimmed = part.Trim();
                if (trimmed.Length > 0) target.Add(trimmed);
            }
        }

        public static string SerializeXp(Dictionary<string, float> xpMap)
        {
            if (xpMap == null || xpMap.Count == 0) return string.Empty;
            var keys = new List<string>(xpMap.Keys);
            keys.Sort(StringComparer.Ordinal);
            var sb = new StringBuilder();
            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                float value = xpMap[key];
                if (value <= 0f || float.IsNaN(value) || float.IsInfinity(value)) continue;
                if (sb.Length > 0) sb.Append(';');
                sb.Append(key).Append('=').Append(value.ToString("0.###", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public static void DeserializeXp(string raw, Dictionary<string, float> target)
        {
            target.Clear();
            if (string.IsNullOrWhiteSpace(raw)) return;
            string[] entries = raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string entry in entries)
            {
                int eq = entry.IndexOf('=');
                if (eq <= 0 || eq >= entry.Length - 1) continue;
                string key = entry.Substring(0, eq).Trim();
                string valText = entry.Substring(eq + 1).Trim();
                if (key.Length > 0
                    && float.TryParse(valText, NumberStyles.Float, CultureInfo.InvariantCulture, out float val)
                    && val > 0f && !float.IsNaN(val) && !float.IsInfinity(val))
                {
                    target[key] = val;
                }
            }
        }
    }
}
