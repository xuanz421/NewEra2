using System;
using System.Collections.Generic;

namespace NewEra2.Core
{
    /// <summary>
    /// Core wise-population sampling and intelligence multiplier for the civilization tree.
    /// Follows the 1.x monotonic core-share curve so population growth never removes core thinkers.
    /// </summary>
    public static class Ne2CorePopulation
    {
        public const float ReferenceIntelligence = 8f;

        private static readonly int[,] CorePopulationCurve =
        {
            { 10, 100 }, { 50, 70 }, { 100, 50 }, { 200, 30 }, { 300, 20 }
        };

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
            totalPop = 0;
            corePop = 0;
            if (culture == null || culture.isRekt() || culture.units == null) return 0f;

            var intelligences = new List<float>();
            foreach (var actor in culture.units)
            {
                if (actor == null || actor.isRekt()) continue;
                totalPop++;
                intelligences.Add(Math.Max(0f, actor.intelligence));
            }

            if (totalPop == 0) return 0f;
            corePop = GetCoreCount(totalPop);
            intelligences.Sort((a, b) => b.CompareTo(a));

            float sum = 0f;
            for (int i = 0; i < corePop; i++) sum += intelligences[i];
            return sum / corePop;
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
