using System;
using System.Collections.Generic;
using NewEra2.Core;
using UnityEngine;

namespace NewEra2.Civilization
{
    public struct SpecializationGateReport
    {
        public bool IsEligible;
        public bool EraMet;
        public bool TagThresholdMet;
        public bool TopSingleTagMet;
        public int CurrentSpecCount;
        public int CurrentEraLevel;
        public float TagAmpSum;
        public float RequiredTagAmpSum;
        public float TopSingleTagAmp;
        public float RequiredTopSingleTagAmp;
        public float EffectiveXpCost;
    }

    /// <summary>
    /// Culture Era Advancement & TagAmplifiers engine:
    /// - Hidden CivScore (~62% Civ Nodes + ~22% Kingdom Dev coverage + <=16% Saturated Carriers);
    /// - 4 Core Era Advancements with mandatory interval cooldown (never regresses on score dips);
    /// - Incremental (80%) + Heritage (20%) tag-cost sampling -> Noise pruning (theta = 0.04)
    ///   -> Power sharpening (alpha = 1.65) -> TagAmplifiers[t] accumulation;
    /// - Soft Specialization Crown gate & cost scaling (BaseCost * 1.8^k).
    /// </summary>
    public static class CivEraSystem
    {
        public const int MaxEraLevel = 4;
        public const int MandatoryIntervalCooldownYears = 20;

        public const float NoiseFilterThreshold = 0.04f;
        public const float PowerSharpeningAlpha = 1.65f;
        public const float SingleEraTagCap = 0.22f;

        public const float IncrementalWeight = 0.80f;
        public const float HeritageWeight = 0.20f;

        // Soft Specialization Crown parameters (locked in 节点体系与资产库.md)
        public const int RequiredSpecEraLevel = 2;
        public const float BaseSpecTagThreshold = 0.12f; // ~45% of single era budget
        public const float SpecThresholdStepPerOwned = 0.65f;
        public const float SpecTopSingleTagMinRatio = 0.50f;
        public const float SpecCostGrowthBase = 1.80f;

        private static readonly float[] EraScoreThresholds = { 110f, 270f, 490f, 740f };
        private static readonly float[] EraBudgets = { 0.24f, 0.28f, 0.32f, 0.36f };

        public static float GetEraScoreThreshold(int targetEraLevel)
        {
            if (targetEraLevel <= 1) return EraScoreThresholds[0];
            if (targetEraLevel >= MaxEraLevel) return EraScoreThresholds[MaxEraLevel - 1];
            return EraScoreThresholds[targetEraLevel - 1];
        }

        public static float GetEraBudget(int targetEraLevel)
        {
            if (targetEraLevel <= 1) return EraBudgets[0];
            if (targetEraLevel >= MaxEraLevel) return EraBudgets[MaxEraLevel - 1];
            return EraBudgets[targetEraLevel - 1];
        }

        public static SpecializationGateReport EvaluateSpecializationGate(
            CivNodeLibrary library,
            CivTreeState state,
            CivNodeAsset specNode)
        {
            var report = new SpecializationGateReport();
            if (library == null || state == null || specNode == null) return report;

            int k = state.CountOwnedSpecializations(library);
            if (state.OwnedNodes.Contains(specNode.id) && k > 0)
                k--;

            float reqSum = BaseSpecTagThreshold * (1f + SpecThresholdStepPerOwned * k);
            float reqTop = reqSum * SpecTopSingleTagMinRatio;
            float sum = 0f;
            float top = 0f;

            for (int i = 0; i < specNode.Tags.Count; i++)
            {
                float amp = state.GetTagAmplifier(specNode.Tags[i]);
                sum += amp;
                if (amp > top) top = amp;
            }

            float costScale = (float)Math.Pow(SpecCostGrowthBase, k);
            report.CurrentSpecCount = k;
            report.CurrentEraLevel = state.EraLevel;
            report.EraMet = state.EraLevel >= RequiredSpecEraLevel;
            report.TagAmpSum = sum;
            report.RequiredTagAmpSum = reqSum;
            report.TopSingleTagAmp = top;
            report.RequiredTopSingleTagAmp = reqTop;
            report.TagThresholdMet = sum + 0.0001f >= reqSum;
            report.TopSingleTagMet = top + 0.0001f >= reqTop;
            report.EffectiveXpCost = Mathf.Round(specNode.BaseCost * costScale);
            report.IsEligible = report.EraMet && report.TagThresholdMet && report.TopSingleTagMet;
            return report;
        }

        public static float GetEffectiveNodeCost(CivNodeLibrary library, CivTreeState state, CivNodeAsset node)
        {
            if (node == null) return 0f;
            if (node.Kind != CivNodeKind.Specialization || library == null || state == null)
                return node.BaseCost;
            return EvaluateSpecializationGate(library, state, node).EffectiveXpCost;
        }

        internal static void CommitSpecializations(
            CivNodeLibrary library,
            CivTreeState state,
            List<CivNodeAsset> candidates,
            List<CivNodeAsset> completed)
        {
            if (candidates.Count > 1)
            {
                candidates.Sort((left, right) =>
                {
                    float leftWeight = EvaluateSpecializationGate(library, state, left).TagAmpSum;
                    float rightWeight = EvaluateSpecializationGate(library, state, right).TagAmpSum;
                    int weightOrder = rightWeight.CompareTo(leftWeight);
                    return weightOrder != 0 ? weightOrder : string.CompareOrdinal(left.id, right.id);
                });
            }

            foreach (var node in candidates)
            {
                var gate = EvaluateSpecializationGate(library, state, node);
                if (!gate.IsEligible || state.GetXp(node.id) < gate.EffectiveXpCost || !state.OwnedNodes.Add(node.id))
                    continue;

                state.NodeXp.Remove(node.id);
                completed.Add(node);
            }
        }

        public static float ComputeCivScore(
            Culture culture,
            CivNodeLibrary civLibrary,
            CivTreeState state,
            int totalPopulation,
            float averageCoreInt)
        {
            if (civLibrary == null || state == null) return 0f;

            // 1. Civilization Cognition Score (~62% weight, up to ~640 pts)
            float civPoints = 0f;
            foreach (string id in state.OwnedNodes)
            {
                var node = civLibrary.Get(id);
                if (node == null || node.Kind == CivNodeKind.Root) continue;
                civPoints += node.BaseCost * 0.026f;
                if (node.Kind == CivNodeKind.Core)
                    civPoints += 6.5f;
            }
            civPoints = Math.Min(650f, civPoints);

            // 2. Institutional Conversion Score (~22% weight, up to 220 pts)
            var metrics = Ne2AnnualWorldCache.GetOrComputeCultureMetrics(culture);
            float devPoints = 0f;
            int totalRegularResearchable = ModClass.I?.KingdomDevLibrary?.RegularResearchableCount ?? 0;
            if (totalRegularResearchable > 0 && metrics.UnionRegularDevCount > 0)
            {
                float ratio = Mathf.Clamp01((float)metrics.UnionRegularDevCount / totalRegularResearchable);
                devPoints = 220f * ratio;
            }

            // 3. Saturated Carrier Score (<= 160 pts total via Cap * x / (x + K))
            float pop = Math.Max(0, totalPopulation);
            float popCarrier = 45f * (pop / (pop + 180f));

            float excessInt = Math.Max(0f, averageCoreInt - 4f);
            float intCarrier = 35f * (excessInt / (excessInt + 10f));

            float bldgCarrier = 45f * (metrics.CivicBuildings / (metrics.CivicBuildings + 12f));
            float bookCarrier = 35f * (metrics.ExtantLocalVolumes / (metrics.ExtantLocalVolumes + 18f));
            float carrierPoints = popCarrier + intCarrier + bldgCarrier + bookCarrier;

            return civPoints + devPoints + carrierPoints;
        }

        public static bool TryAdvanceEra(
            CivNodeLibrary civLibrary,
            CivTreeState state,
            int currentYear,
            IEraTitleResolver titleResolver,
            out int newEraLevel,
            out string newTitleKey,
            out Dictionary<string, float> deltaAmplifiers)
        {
            newEraLevel = state != null ? state.EraLevel : 0;
            newTitleKey = string.Empty;
            deltaAmplifiers = null;

            if (civLibrary == null || state == null) return false;
            if (state.EraLevel >= MaxEraLevel) return false;
            if (currentYear < state.NextEraEligibleYear) return false;

            int targetEra = state.EraLevel + 1;
            float threshold = GetEraScoreThreshold(targetEra);
            if (state.LastCivScore < threshold) return false;

            // 1. Sample Incremental (80%) & Heritage (20%) node-cost tag weights
            var incWeights = new Dictionary<string, float>(StringComparer.Ordinal);
            var herWeights = new Dictionary<string, float>(StringComparer.Ordinal);
            float incTotal = 0f;
            float herTotal = 0f;

            foreach (string id in state.OwnedNodes)
            {
                var node = civLibrary.Get(id);
                if (node == null || node.Tags.Count == 0) continue;
                float effectiveCost = Math.Max(10f, node.BaseCost);
                float perTag = effectiveCost / node.Tags.Count;
                bool alreadySampled = state.EraSampledNodes.Contains(id);

                for (int i = 0; i < node.Tags.Count; i++)
                {
                    string t = node.Tags[i];
                    if (alreadySampled)
                    {
                        herWeights.TryGetValue(t, out float curH);
                        herWeights[t] = curH + perTag;
                        herTotal += perTag;
                    }
                    else
                    {
                        incWeights.TryGetValue(t, out float curI);
                        incWeights[t] = curI + perTag;
                        incTotal += perTag;
                    }
                }
            }

            var combinedRaw = new Dictionary<string, float>(StringComparer.Ordinal);
            float combinedTotal = 0f;

            if (incTotal > 0f && herTotal > 0f)
            {
                foreach (var pair in incWeights)
                {
                    float v = IncrementalWeight * (pair.Value / incTotal);
                    combinedRaw[pair.Key] = v;
                    combinedTotal += v;
                }
                foreach (var pair in herWeights)
                {
                    float v = HeritageWeight * (pair.Value / herTotal);
                    combinedRaw.TryGetValue(pair.Key, out float existing);
                    combinedRaw[pair.Key] = existing + v;
                    combinedTotal += v;
                }
            }
            else
            {
                var src = incTotal > 0f ? incWeights : herWeights;
                float srcTotal = incTotal > 0f ? incTotal : herTotal;
                if (srcTotal > 0f)
                {
                    foreach (var pair in src)
                    {
                        float v = pair.Value / srcTotal;
                        combinedRaw[pair.Key] = v;
                        combinedTotal += v;
                    }
                }
            }

            if (combinedTotal <= 0f)
            {
                combinedRaw[Core.NodeTagLibrary.Lifestyle] = 0.5f;
                combinedRaw[Core.NodeTagLibrary.Settlement] = 0.5f;
                combinedTotal = 1f;
            }

            // 2. Noise filter (theta = 0.04) & Power sharpening (alpha = 1.65)
            var powered = new Dictionary<string, float>(StringComparer.Ordinal);
            float poweredSum = 0f;
            foreach (var pair in combinedRaw)
            {
                float ratio = pair.Value / combinedTotal;
                if (ratio < NoiseFilterThreshold) continue;
                float p = (float)Math.Pow(ratio, PowerSharpeningAlpha);
                powered[pair.Key] = p;
                poweredSum += p;
            }

            // Fallback if every tag fell below theta (e.g. uniform 17+ tags)
            if (poweredSum <= 0f)
            {
                foreach (var pair in combinedRaw)
                {
                    float p = (float)Math.Pow(pair.Value / combinedTotal, PowerSharpeningAlpha);
                    powered[pair.Key] = p;
                    poweredSum += p;
                }
            }

            float budget = GetEraBudget(targetEra);
            var sharpenedShares = new Dictionary<string, float>(powered.Count, StringComparer.Ordinal);
            deltaAmplifiers = new Dictionary<string, float>(powered.Count, StringComparer.Ordinal);

            foreach (var pair in powered)
            {
                float share = pair.Value / poweredSum;
                sharpenedShares[pair.Key] = share;
                float delta = Math.Min(SingleEraTagCap, budget * share);
                if (delta > 0.0001f)
                {
                    deltaAmplifiers[pair.Key] = delta;
                    state.TagAmplifiers.TryGetValue(pair.Key, out float curAmp);
                    state.TagAmplifiers[pair.Key] = curAmp + delta;
                }
            }

            // Mark all currently owned nodes as sampled so next era focuses 80% on newly unlocked nodes
            foreach (string id in state.OwnedNodes)
                state.EraSampledNodes.Add(id);

            var resolver = titleResolver ?? new EraTitleLibrary();
            newTitleKey = resolver.ResolveTitleKey(targetEra, sharpenedShares, state.EraTitleHistory);
            if (!string.IsNullOrEmpty(newTitleKey))
                state.EraTitleHistory.Add(newTitleKey);

            state.EraLevel = targetEra;
            state.NextEraEligibleYear = currentYear + MandatoryIntervalCooldownYears;
            newEraLevel = targetEra;
            return true;
        }
    }
}
