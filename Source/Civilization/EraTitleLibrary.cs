using System;
using System.Collections.Generic;
using NewEra2.Core;

namespace NewEra2.Civilization
{
    public interface IEraTitleResolver
    {
        /// <summary>
        /// Resolves a deduplicated localization key for a newly earned Culture Era Advancement
        /// based on the sharpened tag share distribution of this era.
        /// </summary>
        string ResolveTitleKey(int eraLevel, IReadOnlyDictionary<string, float> sharpenedShares, IReadOnlyCollection<string> usedTitleKeys);
    }

    /// <summary>
    /// Static preset library of Culture Era Advancement titles (纪元铭号) covering:
    /// - All 17 single dominant tags (multiple variants for deduplication across 4 eras)
    /// - Key dual-tag combinations (order-independent)
    /// - Broad/balanced multi-tag advancements
    /// </summary>
    public sealed class EraTitleLibrary : IEraTitleResolver
    {
        public const float SingleTagDominanceShare = 0.46f;
        public const float DualTagDominanceShare = 0.64f;
        public const float DualSecondMinShare = 0.20f;

        private readonly Dictionary<string, string[]> _singleTagTitles = new Dictionary<string, string[]>(StringComparer.Ordinal);
        private readonly Dictionary<string, string[]> _dualTagTitles = new Dictionary<string, string[]>(StringComparer.Ordinal);
        private readonly List<string> _balancedTitles = new List<string>();

        public EraTitleLibrary()
        {
            InitDefaults();
        }

        public void InitDefaults()
        {
            _singleTagTitles.Clear();
            _dualTagTitles.Clear();
            _balancedTitles.Clear();

            string[] allTags =
            {
                NodeTagLibrary.Agriculture,
                NodeTagLibrary.Maritime,
                NodeTagLibrary.Mining,
                NodeTagLibrary.Smelting,
                NodeTagLibrary.Craft,
                NodeTagLibrary.Construction,
                NodeTagLibrary.Engineering,
                NodeTagLibrary.Settlement,
                NodeTagLibrary.Hygiene,
                NodeTagLibrary.Knowledge,
                NodeTagLibrary.Inheritance,
                NodeTagLibrary.Culture,
                NodeTagLibrary.Administration,
                NodeTagLibrary.Diplomacy,
                NodeTagLibrary.Military,
                NodeTagLibrary.War,
                NodeTagLibrary.Lifestyle
            };

            for (int i = 0; i < allTags.Length; i++)
            {
                string t = allTags[i];
                _singleTagTitles[t] = new[]
                {
                    $"ne2.era_title.{t}.1",
                    $"ne2.era_title.{t}.2",
                    $"ne2.era_title.{t}.3"
                };
            }

            RegisterDual(NodeTagLibrary.Smelting, NodeTagLibrary.Military, "ne2.era_title.dual.iron_blood.1", "ne2.era_title.dual.iron_blood.2");
            RegisterDual(NodeTagLibrary.Smelting, NodeTagLibrary.Craft, "ne2.era_title.dual.forge_craft.1", "ne2.era_title.dual.forge_craft.2");
            RegisterDual(NodeTagLibrary.Mining, NodeTagLibrary.Smelting, "ne2.era_title.dual.deep_furnace.1", "ne2.era_title.dual.deep_furnace.2");
            RegisterDual(NodeTagLibrary.Knowledge, NodeTagLibrary.Inheritance, "ne2.era_title.dual.grand_canon.1", "ne2.era_title.dual.grand_canon.2");
            RegisterDual(NodeTagLibrary.Knowledge, NodeTagLibrary.Culture, "ne2.era_title.dual.sage_rites.1", "ne2.era_title.dual.sage_rites.2");
            RegisterDual(NodeTagLibrary.Agriculture, NodeTagLibrary.Hygiene, "ne2.era_title.dual.fertile_herb.1", "ne2.era_title.dual.fertile_herb.2");
            RegisterDual(NodeTagLibrary.Agriculture, NodeTagLibrary.Settlement, "ne2.era_title.dual.plenty_hearth.1", "ne2.era_title.dual.plenty_hearth.2");
            RegisterDual(NodeTagLibrary.Maritime, NodeTagLibrary.Diplomacy, "ne2.era_title.dual.wind_trade.1", "ne2.era_title.dual.wind_trade.2");
            RegisterDual(NodeTagLibrary.Maritime, NodeTagLibrary.Engineering, "ne2.era_title.dual.keel_compass.1", "ne2.era_title.dual.keel_compass.2");
            RegisterDual(NodeTagLibrary.Construction, NodeTagLibrary.Settlement, "ne2.era_title.dual.walled_polis.1", "ne2.era_title.dual.walled_polis.2");
            RegisterDual(NodeTagLibrary.Construction, NodeTagLibrary.Engineering, "ne2.era_title.dual.grand_works.1", "ne2.era_title.dual.grand_works.2");
            RegisterDual(NodeTagLibrary.Administration, NodeTagLibrary.Diplomacy, "ne2.era_title.dual.imperial_order.1", "ne2.era_title.dual.imperial_order.2");
            RegisterDual(NodeTagLibrary.Administration, NodeTagLibrary.Settlement, "ne2.era_title.dual.prefect_realm.1", "ne2.era_title.dual.prefect_realm.2");
            RegisterDual(NodeTagLibrary.Military, NodeTagLibrary.War, "ne2.era_title.dual.marshal_banners.1", "ne2.era_title.dual.marshal_banners.2");
            RegisterDual(NodeTagLibrary.Military, NodeTagLibrary.Construction, "ne2.era_title.dual.stone_bastion.1", "ne2.era_title.dual.stone_bastion.2");

            _balancedTitles.Add("ne2.era_title.balanced.1");
            _balancedTitles.Add("ne2.era_title.balanced.2");
            _balancedTitles.Add("ne2.era_title.balanced.3");
            _balancedTitles.Add("ne2.era_title.balanced.4");
        }

        private void RegisterDual(string tagA, string tagB, params string[] keys)
        {
            _dualTagTitles[MakePairKey(tagA, tagB)] = keys;
        }

        private static string MakePairKey(string a, string b)
        {
            return string.CompareOrdinal(a, b) <= 0 ? (a + "+" + b) : (b + "+" + a);
        }

        public string ResolveTitleKey(int eraLevel, IReadOnlyDictionary<string, float> sharpenedShares, IReadOnlyCollection<string> usedTitleKeys)
        {
            var used = usedTitleKeys != null
                ? new HashSet<string>(usedTitleKeys, StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);

            if (sharpenedShares != null && sharpenedShares.Count > 0)
            {
                var ranked = new List<KeyValuePair<string, float>>(sharpenedShares);
                ranked.Sort((a, b) =>
                {
                    int cmp = b.Value.CompareTo(a.Value);
                    return cmp != 0 ? cmp : string.CompareOrdinal(a.Key, b.Key);
                });

                var top1 = ranked[0];
                if (top1.Value >= SingleTagDominanceShare && _singleTagTitles.TryGetValue(top1.Key, out var singlePool))
                {
                    string pick = PickUnused(singlePool, used);
                    if (!string.IsNullOrEmpty(pick)) return pick;
                }

                if (ranked.Count >= 2)
                {
                    var top2 = ranked[1];
                    if (top2.Value >= DualSecondMinShare && (top1.Value + top2.Value) >= DualTagDominanceShare)
                    {
                        if (_dualTagTitles.TryGetValue(MakePairKey(top1.Key, top2.Key), out var dualPool))
                        {
                            string pick = PickUnused(dualPool, used);
                            if (!string.IsNullOrEmpty(pick)) return pick;
                        }
                        if (_singleTagTitles.TryGetValue(top1.Key, out var fallbackSingle))
                        {
                            string pick = PickUnused(fallbackSingle, used);
                            if (!string.IsNullOrEmpty(pick)) return pick;
                        }
                    }
                }

                // If moderately led by top1 (e.g. 0.34+) and balanced pool would otherwise repeat, check single after balanced check
                if (top1.Value >= 0.33f && _singleTagTitles.TryGetValue(top1.Key, out var modPool))
                {
                    string pick = PickUnused(modPool, used);
                    if (!string.IsNullOrEmpty(pick)) return pick;
                }
            }

            string balanced = PickUnused(_balancedTitles, used);
            if (!string.IsNullOrEmpty(balanced)) return balanced;

            int idx = Math.Max(1, Math.Min(_balancedTitles.Count, eraLevel));
            return _balancedTitles[idx - 1];
        }

        private static string PickUnused(IReadOnlyList<string> candidates, HashSet<string> used)
        {
            if (candidates == null) return null;
            for (int i = 0; i < candidates.Count; i++)
            {
                if (!used.Contains(candidates[i]))
                    return candidates[i];
            }
            return null;
        }
    }
}
