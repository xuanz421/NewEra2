using System;
using System.Collections.Generic;

namespace NewEra2.Core
{
    /// <summary>
    /// Core wise-population sampling and intelligence multiplier for the civilization tree and kingdom development.
    /// Uses an O(N) zero-allocation integer-bucket top-K accumulator instead of O(N log N) per-tick list sorting.
    /// </summary>
    public static class Ne2CorePopulation
    {
        public const float ReferenceIntelligence = 8f;
        private const int MaxBucketIntelligence = 128;

        private static readonly int[,] CorePopulationCurve =
        {
            { 10, 100 }, { 50, 70 }, { 100, 50 }, { 200, 30 }, { 300, 20 }
        };

        private static readonly int[] IntBuckets = new int[MaxBucketIntelligence + 1];
        private static readonly List<int> HighIntOverflow = new List<int>(16);

        public static int GetCoreCount(int population)
        {
            if (population <= 0) return 0;
            int lowerPopulation = 0;
            double lowerCount = 0d;
            for (int i = 0; i < CorePopulationCurve.GetLength(0); i++)
            {
                int upperPopulation = CorePopulationCurve[i, 0];
                double upperCount = upperPopulation * CorePopulationCurve[i, 1] / 100d;
                if (population <= upperPopulation)
                {
                    double count = lowerCount + (upperCount - lowerCount)
                        * (population - lowerPopulation) / (upperPopulation - lowerPopulation);
                    return Math.Min(population, Math.Max(1, (int)Math.Floor(count)));
                }
                lowerPopulation = upperPopulation;
                lowerCount = upperCount;
            }
            int last = CorePopulationCurve.GetLength(0) - 1;
            return Math.Min(population, Math.Max(1, (int)((long)population * CorePopulationCurve[last, 1] / 100)));
        }

        public static float ComputeCoreIntelligence(Culture culture, out int totalPop, out int corePop)
        {
            if (culture == null || culture.isRekt() || culture.units == null)
            {
                totalPop = 0;
                corePop = 0;
                return 0f;
            }
            return ComputeTopCoreIntelligence(culture.units, out totalPop, out corePop, minUnitIntelligence: 0);
        }

        /// <summary>
        /// Computes the exact average intelligence of the top corePop units in O(N) time with zero heap allocations.
        /// </summary>
        public static float ComputeTopCoreIntelligence(
            IList<Actor> units,
            out int totalPop,
            out int corePop,
            int minUnitIntelligence = 0)
        {
            totalPop = 0;
            corePop = 0;
            if (units == null || units.Count == 0) return 0f;

            HighIntOverflow.Clear();
            int maxBucketSeen = -1;

            int count = units.Count;
            for (int i = 0; i < count; i++)
            {
                var actor = units[i];
                if (actor == null || actor.isRekt()) continue;

                totalPop++;
                int val = actor.intelligence;
                if (val < minUnitIntelligence) val = minUnitIntelligence;

                if (val <= MaxBucketIntelligence)
                {
                    IntBuckets[val]++;
                    if (val > maxBucketSeen) maxBucketSeen = val;
                }
                else
                {
                    HighIntOverflow.Add(val);
                }
            }

            if (totalPop == 0) return 0f;

            corePop = GetCoreCount(totalPop);
            int remaining = corePop;
            long sum = 0L;

            if (HighIntOverflow.Count > 0)
            {
                if (HighIntOverflow.Count > 1)
                    HighIntOverflow.Sort((a, b) => b.CompareTo(a));

                int takeOverflow = Math.Min(remaining, HighIntOverflow.Count);
                for (int i = 0; i < takeOverflow; i++)
                    sum += HighIntOverflow[i];
                remaining -= takeOverflow;
                HighIntOverflow.Clear();
            }

            for (int b = maxBucketSeen; b >= 0; b--)
            {
                int bucketCount = IntBuckets[b];
                if (bucketCount == 0) continue;
                IntBuckets[b] = 0;

                if (remaining > 0)
                {
                    int take = remaining < bucketCount ? remaining : bucketCount;
                    sum += (long)take * b;
                    remaining -= take;
                }
            }

            return (float)sum / corePop;
        }

        public static float ComputeIntelligenceMultiplier(float averageCoreIntelligence)
        {
            if (averageCoreIntelligence <= 0f || float.IsNaN(averageCoreIntelligence) || float.IsInfinity(averageCoreIntelligence))
                return 0.25f;
            float ratio = averageCoreIntelligence / ReferenceIntelligence;
            return Math.Max(0.25f, (float)Math.Sqrt(ratio));
        }
    }
}
