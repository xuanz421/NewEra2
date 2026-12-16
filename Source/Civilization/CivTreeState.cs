using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NewEra2.Const;

namespace NewEra2.Civilization
{
    /// <summary>
    /// Per-culture persistent state for the Civilization Tree & Era Advancement system.
    /// Stores completed node IDs, per-node parallel XP progress, EraLevel, NextEraEligibleYear,
    /// accumulated TagAmplifiers, earned EraTitleHistory, and already-sampled EraSampledNodes
    /// inside Culture.data using isolated ne2_ keys.
    /// </summary>
    public sealed class CivTreeState
    {
        public readonly HashSet<string> OwnedNodes = new HashSet<string>(StringComparer.Ordinal);
        public readonly Dictionary<string, float> NodeXp = new Dictionary<string, float>(StringComparer.Ordinal);
        public readonly Dictionary<string, float> LastYearGain = new Dictionary<string, float>(StringComparer.Ordinal);

        public int EraLevel;
        public int NextEraEligibleYear = int.MinValue;
        public readonly Dictionary<string, float> TagAmplifiers = new Dictionary<string, float>(StringComparer.Ordinal);
        public readonly List<string> EraTitleHistory = new List<string>();
        public readonly HashSet<string> EraSampledNodes = new HashSet<string>(StringComparer.Ordinal);

        public int LastProcessedYear = int.MinValue;
        public bool Initialized;

        // Runtime-only diagnostics & O(1) continuous modifier cache
        public int LastTotalPopulation;
        public int LastCorePopulation;
        public float LastAverageCoreIntelligence;
        public float LastCivScore;
        public string LastDominantKingdomName = string.Empty;
        public bool LastDominantUsedPopulationFallback;

        internal readonly Dictionary<string, float> ContinuousBonusCache = new Dictionary<string, float>(16, StringComparer.Ordinal);
        private int _cachedOwnedCount = -1;
        private int _cachedEraLevel = -1;
        private int _cachedAmpCount = -1;

        internal bool IsContinuousCacheValid =>
            _cachedOwnedCount == OwnedNodes.Count
            && _cachedEraLevel == EraLevel
            && _cachedAmpCount == TagAmplifiers.Count;

        public void InvalidateContinuousCache()
        {
            _cachedOwnedCount = -1;
            _cachedEraLevel = -1;
            _cachedAmpCount = -1;
            ContinuousBonusCache.Clear();
        }

        internal void MarkContinuousCacheValid()
        {
            _cachedOwnedCount = OwnedNodes.Count;
            _cachedEraLevel = EraLevel;
            _cachedAmpCount = TagAmplifiers.Count;
        }

        public string CurrentEraTitleKey => EraTitleHistory.Count > 0
            ? EraTitleHistory[EraTitleHistory.Count - 1]
            : string.Empty;

        public void EnsureRootUnlocked(string rootNodeId)
        {
            if (string.IsNullOrEmpty(rootNodeId)) return;
            if (OwnedNodes.Add(rootNodeId))
                NodeXp.Remove(rootNodeId);
            Initialized = true;
        }

        public float GetXp(string nodeId)
        {
            return !string.IsNullOrEmpty(nodeId) && NodeXp.TryGetValue(nodeId, out float xp) ? xp : 0f;
        }

        public float GetLastGain(string nodeId)
        {
            return !string.IsNullOrEmpty(nodeId) && LastYearGain.TryGetValue(nodeId, out float gain) ? gain : 0f;
        }

        public float GetTagAmplifier(string tagId)
        {
            return !string.IsNullOrEmpty(tagId) && TagAmplifiers.TryGetValue(tagId, out float amp) ? amp : 0f;
        }

        public int CountOwnedSpecializations(CivNodeLibrary library)
        {
            if (library == null || OwnedNodes.Count == 0) return 0;
            int count = 0;
            foreach (string id in OwnedNodes)
            {
                var asset = library.Get(id);
                if (asset != null && asset.Kind == CivNodeKind.Specialization)
                    count++;
            }
            return count;
        }

        public void LoadFrom(Culture culture, string rootNodeId)
        {
            OwnedNodes.Clear();
            NodeXp.Clear();
            LastYearGain.Clear();
            TagAmplifiers.Clear();
            EraTitleHistory.Clear();
            EraSampledNodes.Clear();
            EraLevel = 0;
            NextEraEligibleYear = int.MinValue;
            InvalidateContinuousCache();

            if (culture?.data == null)
            {
                EnsureRootUnlocked(rootNodeId);
                return;
            }

            culture.data.get(Ne2Const.DataCivInitialized, out bool init, false);
            culture.data.get(Ne2Const.DataCivLastYear, out int lastYear, int.MinValue);
            culture.data.get(Ne2Const.DataCivOwned, out string ownedRaw, string.Empty);
            culture.data.get(Ne2Const.DataCivXp, out string xpRaw, string.Empty);
            culture.data.get(Ne2Const.DataCivEraLevel, out int eraLvl, 0);
            culture.data.get(Ne2Const.DataCivEraNextYear, out int eraNextYr, int.MinValue);
            culture.data.get(Ne2Const.DataCivTagAmps, out string ampsRaw, string.Empty);
            culture.data.get(Ne2Const.DataCivEraTitles, out string titlesRaw, string.Empty);
            culture.data.get(Ne2Const.DataCivEraSampled, out string sampledRaw, string.Empty);

            Initialized = init;
            LastProcessedYear = lastYear;
            EraLevel = Math.Max(0, eraLvl);
            NextEraEligibleYear = eraNextYr;

            DeserializeOwned(ownedRaw, OwnedNodes);
            DeserializeXp(xpRaw, NodeXp);
            DeserializeXp(ampsRaw, TagAmplifiers);
            DeserializeList(titlesRaw, EraTitleHistory);
            DeserializeOwned(sampledRaw, EraSampledNodes);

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
            culture.data.set(Ne2Const.DataCivEraLevel, EraLevel);
            culture.data.set(Ne2Const.DataCivEraNextYear, NextEraEligibleYear);
            culture.data.set(Ne2Const.DataCivTagAmps, SerializeXp(TagAmplifiers));
            culture.data.set(Ne2Const.DataCivEraTitles, SerializeList(EraTitleHistory));
            culture.data.set(Ne2Const.DataCivEraSampled, SerializeOwned(EraSampledNodes));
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

        public static string SerializeList(IReadOnlyList<string> items)
        {
            if (items == null || items.Count == 0) return string.Empty;
            var sb = new StringBuilder();
            for (int i = 0; i < items.Count; i++)
            {
                if (string.IsNullOrWhiteSpace(items[i])) continue;
                if (sb.Length > 0) sb.Append(',');
                sb.Append(items[i].Trim());
            }
            return sb.ToString();
        }

        public static void DeserializeList(string raw, List<string> target)
        {
            target.Clear();
            if (string.IsNullOrWhiteSpace(raw)) return;
            string[] parts = raw.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                string trimmed = parts[i].Trim();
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
                sb.Append(key).Append('=').Append(value.ToString("0.####", CultureInfo.InvariantCulture));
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
