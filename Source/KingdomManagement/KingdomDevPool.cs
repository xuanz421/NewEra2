using System.Collections.Generic;
using UnityEngine;

namespace NewEra2.KingdomManagement
{
    /// <summary>
    /// Two-round candidate pool mirroring 1.0 EraNodePool:
    /// Round 1: uniform shortlist without replacement of up to 6 eligible nodes.
    /// Round 2: tag-policy & cost-weighted selection (Weight * minCost / Cost).
    /// </summary>
    public sealed class KingdomDevPool
    {
        public const int CandidateCount = 6;

        private struct Entry
        {
            public KingdomDevNodeAsset Node;
            public float Cost;
            public float Weight;
        }

        private readonly List<Entry> _entries = new List<Entry>();

        public int Count => _entries.Count;

        public int Build(
            Kingdom kingdom,
            KingdomDevLibrary library,
            HashSet<string> ownedCivNodes,
            HashSet<string> ownedDevNodes,
            KingdomDirectionPolicy policy,
            WartimeMobilizationMode mobilization)
        {
            _entries.Clear();
            if (library == null) return 0;

            int ownedResearchCount = KingdomAdminSystem.CountOwnedResearchNodes(library, ownedDevNodes);
            float discountMult = ownedDevNodes != null && ownedDevNodes.Contains("dev_royal_chancery") ? 0.95f : 1f;

            for (int i = 0; i < library.List.Count; i++)
            {
                var node = library.List[i];
                if (node.acquisition != KingdomDevAcquisition.Research) continue;
                if (node.pool_weight <= 0f || node.alternate_candidate) continue;
                if (!node.IsUnlocked(kingdom, ownedCivNodes, ownedDevNodes)) continue;

                float cost = Mathf.Max(1f, KingdomDevCost.Compute(node, ownedResearchCount, discountMult));
                float weight = node.pool_weight
                    * KingdomAdminSystem.GetPolicyNodeWeightMultiplier(policy, node)
                    * KingdomAdminSystem.GetMobilizationNodeWeightMultiplier(mobilization, node);

                _entries.Add(new Entry
                {
                    Node = node,
                    Cost = cost,
                    Weight = Mathf.Max(0.01f, weight)
                });
            }

            return _entries.Count;
        }

        public KingdomDevNodeAsset Draw(System.Random rng = null)
        {
            if (_entries.Count == 0) return null;
            int count = Mathf.Min(CandidateCount, _entries.Count);
            float minCost = float.MaxValue;

            // Round 1: uniform shortlist without replacement
            for (int i = 0; i < count; i++)
            {
                int index = rng != null ? rng.Next(i, _entries.Count) : Randy.rnd.Next(i, _entries.Count);
                var tmp = _entries[index];
                _entries[index] = _entries[i];
                _entries[i] = tmp;
                if (tmp.Cost < minCost) minCost = tmp.Cost;
            }

            // Round 2: weighted selection favoring shorter cost & policy-aligned tags
            float totalWeight = 0f;
            for (int i = 0; i < count; i++)
                totalWeight += _entries[i].Weight * (minCost / _entries[i].Cost);

            double sample = rng != null ? rng.NextDouble() : Randy.rnd.NextDouble();
            float roll = (float)(sample * totalWeight);
            for (int i = 0; i < count; i++)
            {
                roll -= _entries[i].Weight * (minCost / _entries[i].Cost);
                if (roll <= 0f) return ChooseAlternative(_entries[i].Node, rng);
            }

            return ChooseAlternative(_entries[count - 1].Node, rng);
        }

        private static KingdomDevNodeAsset ChooseAlternative(KingdomDevNodeAsset node, System.Random rng)
        {
            if (node.alternative == null) return node;
            bool pickAlt = rng != null ? rng.Next(2) == 1 : Randy.randomBool();
            return pickAlt ? node.alternative : node;
        }
    }
}
