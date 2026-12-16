using System;
using System.Collections.Generic;
using NewEra2.Careers;
using NewEra2.Core;
using NewEra2.KingdomManagement;

namespace NewEra2.Civilization
{
    /// <summary>
    /// Yearly Civilization Tree & Culture Era Advancement engine:
    /// - Enforces single-round frozen unlockable sets (parallel accumulation, batch commit at year end);
    /// - Tag-driven base XP + Dominant Kingdom policy & Royal Library multipliers + City Culture Feedback;
    /// - Soft Specialization Crown gates & exponential XP cost scaling (BaseCost * 1.8^k);
    /// - Culture Era Advancements (CivScore -> incremental/heritage tag sampling -> sharpening -> TagAmplifiers);
    /// - Native culture_divide split takeover (strips specializations & ~35% outer leaves, resets era & sets cooldown).
    /// </summary>
    public sealed class CivTreeSystem
    {
        public const float CultureDivideLeafPruneRatio = 0.35f;

        private readonly CivNodeLibrary _library;
        private readonly CivTreeManager _manager;
        private ICivExperienceProvider _provider;
        private IEraTitleResolver _eraTitleResolver;
        private Func<Culture, string, float> _feedbackProvider;
        private readonly Dictionary<string, CivNodeVisibility> _visibilityScratch = new Dictionary<string, CivNodeVisibility>(128, StringComparer.Ordinal);
        private readonly List<CivNodeAsset> _frozenUnlockableScratch = new List<CivNodeAsset>(32);
        private readonly List<CivNodeAsset> _completedRoundScratch = new List<CivNodeAsset>(16);
        private readonly List<CivNodeAsset> _specializationRoundScratch = new List<CivNodeAsset>(9);

        /// <summary>Raised after a civilization node finishes and is persisted.</summary>
        public event Action<Culture, CivNodeAsset, int> OnNodeCompleted;

        /// <summary>Raised after a culture achieves an Era Advancement: (culture, eraLevel, titleKey, deltaAmps, year).</summary>
        public event Action<Culture, int, string, Dictionary<string, float>, int> OnEraAdvanced;

        public IEraTitleResolver EraTitleResolver => _eraTitleResolver;

        public CivTreeSystem(
            CivNodeLibrary library,
            CivTreeManager manager,
            ICivExperienceProvider provider,
            IEraTitleResolver eraTitleResolver = null)
        {
            _library = library;
            _manager = manager;
            _provider = provider ?? new DefaultCivExperienceProvider();
            _eraTitleResolver = eraTitleResolver ?? new EraTitleLibrary();
        }

        public void SetExperienceProvider(ICivExperienceProvider provider)
        {
            if (provider != null) _provider = provider;
        }

        public void SetEraTitleResolver(IEraTitleResolver resolver)
        {
            if (resolver != null) _eraTitleResolver = resolver;
        }

        internal void SetFeedbackProvider(Func<Culture, string, float> provider) => _feedbackProvider = provider;

        public Dictionary<string, CivNodeVisibility> EvaluateCultureVisibility(Culture culture)
        {
            var state = _manager.Get(culture);
            if (state == null)
                return _library.Graph.EvaluateVisibility(new HashSet<string> { CivNodeLibrary.RootNodeId });
            return _library.Graph.EvaluateVisibility(state.OwnedNodes, node => IsExternalConditionMet(culture, state, node));
        }

        public bool IsExternalConditionMet(Culture culture, CivTreeState state, CivNodeAsset node)
        {
            if (node == null || string.IsNullOrEmpty(node.ExternalConditionId))
                return true;

            switch (node.ExternalConditionId)
            {
                case CivNodeAsset.ExternalAdvancedComm:
                    return HasAdvancedCommunication(culture);
                case CivNodeAsset.ExternalSpecTagGate:
                    return CivEraSystem.EvaluateSpecializationGate(_library, state, node).IsEligible;
                default:
                    return true;
            }
        }

        public static bool HasAdvancedCommunication(Culture culture)
        {
            if (culture == null || culture.units == null || culture.units.Count == 0)
                return true;

            bool anySubspeciesSeen = false;
            for (int i = 0; i < culture.units.Count; i++)
            {
                var actor = culture.units[i];
                if (actor == null || actor.isRekt() || !actor.isAlive()) continue;
                if (actor.subspecies != null)
                {
                    anySubspeciesSeen = true;
                    if (actor.subspecies.has_advanced_communication)
                        return true;
                }
            }

            return !anySubspeciesSeen;
        }

        public void ProcessYear(int currentYear)
        {
            var cultures = World.world?.cultures?.list;
            if (cultures == null || cultures.Count == 0) return;

            try
            {
                Ne2AnnualWorldCache.BeginAnnualBatch();
                for (int i = 0; i < cultures.Count; i++)
                {
                    var culture = cultures[i];
                    if (culture == null || culture.isRekt()) continue;
                    ProcessCultureYear(culture, currentYear);
                }
            }
            finally
            {
                Ne2AnnualWorldCache.EndAnnualBatch();
            }
        }

        public void ProcessCultureYear(Culture culture, int currentYear)
        {
            var state = _manager.Get(culture);
            if (state == null) return;
            if (state.LastProcessedYear >= currentYear) return;

            float avgCoreInt = Ne2CorePopulation.ComputeCoreIntelligence(culture, out int totalPop, out int corePop);
            state.LastTotalPopulation = totalPop;
            state.LastCorePopulation = corePop;
            state.LastAverageCoreIntelligence = avgCoreInt;

            if (totalPop <= 0)
            {
                state.LastProcessedYear = currentYear;
                state.SaveTo(culture);
                return;
            }

            var dominance = _provider.ResolveDominance(culture);
            state.LastDominantKingdomName = dominance.DominantName;
            state.LastDominantUsedPopulationFallback = dominance.UsedPopulationFallback;

            var tagBaseXp = _provider.CollectTagBaseXp(culture, totalPop);
            Dictionary<CivDomain, float> domainFallbackXp = null;
            float intMult = Ne2CorePopulation.ComputeIntelligenceMultiplier(avgCoreInt);
            float globalFactor = ModClass.I != null ? ModClass.I.GetCivXpFactor() : 1f;

            // Freeze the eligible unlockable set (including external conditions & soft specialization gates) at start of tick.
            _library.Graph.EvaluateVisibilityInto(
                state.OwnedNodes,
                _visibilityScratch,
                node => IsExternalConditionMet(culture, state, node));

            _frozenUnlockableScratch.Clear();
            var topo = _library.Graph.TopologicalOrder;
            for (int i = 0; i < topo.Count; i++)
            {
                var node = topo[i];
                if (_visibilityScratch[node.id] == CivNodeVisibility.Unlockable)
                    _frozenUnlockableScratch.Add(node);
            }

            state.LastYearGain.Clear();
            _completedRoundScratch.Clear();
            _specializationRoundScratch.Clear();

            for (int i = 0; i < _frozenUnlockableScratch.Count; i++)
            {
                var node = _frozenUnlockableScratch[i];
                float baseXp = ResolveNodeBaseXp(node, tagBaseXp, ref domainFallbackXp, culture, totalPop);
                float dirMult = MatchesDominantDirection(node, dominance)
                    ? dominance.DirectionBonusMultiplier
                    : 1f;
                float libMult = dominance.LibraryBonusMultiplier;
                float divineMult = _provider.GetDivineGuidanceMultiplier(culture, node);
                float feedbackMult = _feedbackProvider?.Invoke(culture, node.id) ?? 1f;

                float gain = Math.Max(0.1f, baseXp * intMult * dirMult * libMult * divineMult * globalFactor * feedbackMult);
                state.LastYearGain[node.id] = gain;

                float reqCost = CivEraSystem.GetEffectiveNodeCost(_library, state, node);
                float nextXp = state.GetXp(node.id) + gain;
                state.NodeXp[node.id] = nextXp;
                if (nextXp >= reqCost)
                {
                    if (node.IsSpecialization)
                        _specializationRoundScratch.Add(node);
                    else
                        _completedRoundScratch.Add(node);
                }
            }

            // Commit after XP distribution so downstream nodes unlock cleanly next year.
            for (int i = 0; i < _completedRoundScratch.Count; i++)
            {
                var node = _completedRoundScratch[i];
                state.OwnedNodes.Add(node.id);
                state.NodeXp.Remove(node.id);
            }
            CivEraSystem.CommitSpecializations(_library, state, _specializationRoundScratch, _completedRoundScratch);

            bool anyStatsCompleted = false;
            if (_completedRoundScratch.Count > 0)
            {
                anyStatsCompleted = _completedRoundScratch.Exists(node => node.BaseStats != null && !node.BaseStats.isEmpty());
                state.InvalidateContinuousCache();
            }

            // Update hidden CivScore & check Culture Era Advancement (at most 1 advancement per cooldown window)
            state.LastCivScore = CivEraSystem.ComputeCivScore(culture, _library, state, totalPop, avgCoreInt);
            bool eraAdvanced = CivEraSystem.TryAdvanceEra(
                _library,
                state,
                currentYear,
                _eraTitleResolver,
                out int newEraLevel,
                out string newTitleKey,
                out var deltaAmps);
            if (eraAdvanced)
                state.InvalidateContinuousCache();

            state.LastProcessedYear = currentYear;
            state.SaveTo(culture);

            if (anyStatsCompleted)
                culture.recalcBaseStats();

            if (OnNodeCompleted != null && _completedRoundScratch.Count > 0)
            {
                var emitted = _completedRoundScratch.ToArray();
                for (int i = 0; i < emitted.Length; i++)
                    OnNodeCompleted.Invoke(culture, emitted[i], currentYear);
            }

            if (eraAdvanced)
            {
                OnEraAdvanced?.Invoke(culture, newEraLevel, newTitleKey, deltaAmps, currentYear);
            }
        }

        public void ApplyCultureBaseStats(Culture culture)
        {
            if (culture == null || culture.base_stats == null) return;
            var state = _manager.Get(culture);
            if (state == null || state.OwnedNodes.Count == 0) return;

            bool mergedAny = false;
            foreach (string id in state.OwnedNodes)
            {
                var node = _library.Get(id);
                if (node?.BaseStats == null || node.BaseStats.isEmpty()) continue;
                culture.base_stats.mergeStats(node.BaseStats);
                mergedAny = true;
            }

            if (mergedAny)
                culture.setUnitStatsDirty();
        }

        /// <summary>
        /// Returns the sum of tag-amplified continuous modifiers matching modKey owned by this culture:
        /// Sum(mod.Value * (1 + TagAmplifiers[mod.TagId])).
        /// </summary>
        public float GetContinuousBonus(Culture culture, string modKey)
        {
            if (culture == null || culture.isRekt() || string.IsNullOrEmpty(modKey)) return 0f;
            var state = _manager.Get(culture);
            if (state == null || state.OwnedNodes.Count == 0) return 0f;

            if (!state.IsContinuousCacheValid)
            {
                state.ContinuousBonusCache.Clear();
                foreach (string id in state.OwnedNodes)
                {
                    var node = _library.Get(id);
                    if (node == null || node.ContinuousModifiers.Count == 0) continue;
                    for (int i = 0; i < node.ContinuousModifiers.Count; i++)
                    {
                        var mod = node.ContinuousModifiers[i];
                        float amp = state.GetTagAmplifier(mod.TagId);
                        state.ContinuousBonusCache.TryGetValue(mod.Key, out float cur);
                        state.ContinuousBonusCache[mod.Key] = cur + mod.Value * (1f + amp);
                    }
                }
                state.MarkContinuousCacheValid();
            }

            return state.ContinuousBonusCache.TryGetValue(modKey, out float val) ? val : 0f;
        }

        /// <summary>
        /// Returns 1 + average(TagAmplifiers[t]) across the given tag set, used by Kingdom Development
        /// and City Technology continuous numerical bonuses.
        /// </summary>
        public float GetTagMultiplier(Culture culture, IReadOnlyList<string> tagIds)
        {
            if (culture == null || culture.isRekt() || tagIds == null || tagIds.Count == 0)
                return 1f;
            var state = _manager.Get(culture);
            if (state == null || state.TagAmplifiers.Count == 0)
                return 1f;

            float sum = 0f;
            int count = 0;
            for (int i = 0; i < tagIds.Count; i++)
            {
                string t = tagIds[i];
                if (string.IsNullOrEmpty(t)) continue;
                sum += state.GetTagAmplifier(t);
                count++;
            }
            return count > 0 ? (1f + sum / count) : 1f;
        }

        public float GetTagMultiplier(Culture culture, string tagId)
        {
            if (culture == null || culture.isRekt() || string.IsNullOrEmpty(tagId))
                return 1f;
            var state = _manager.Get(culture);
            return state != null ? (1f + state.GetTagAmplifier(tagId)) : 1f;
        }

        public float GetCareerProficiencyBonus(Culture culture, string careerId)
        {
            if (culture == null || culture.isRekt() || string.IsNullOrEmpty(careerId))
                return 0f;

            switch (careerId)
            {
                case CareerLibrary.FarmerId:
                    return GetContinuousBonus(culture, CivContinuousModKey.ProfFarmer);
                case CareerLibrary.FisherId:
                    return GetContinuousBonus(culture, CivContinuousModKey.ProfFisher);
                case CareerLibrary.MinerId:
                    return GetContinuousBonus(culture, CivContinuousModKey.ProfMiner);
                case CareerLibrary.SmithId:
                    return GetContinuousBonus(culture, CivContinuousModKey.ProfSmith);
                case CareerLibrary.SoldierId:
                    return GetContinuousBonus(culture, CivContinuousModKey.ProfSoldier);
                case CareerLibrary.ScholarId:
                    return GetContinuousBonus(culture, CivContinuousModKey.ProfScholar);
                default:
                    return 0f;
            }
        }

        /// <summary>
        /// Handles native WorldBox culture_divide plot (Culture.cloneAndEvolveOnomastics):
        /// - Inherits parent culture's trunk nodes;
        /// - Strips ALL Specialization Crown nodes and ~35% of outer non-core Ordinary leaf nodes
        ///   while strictly preserving DAG prerequisite closure and all completed Core Hubs;
        /// - Clears in-progress NodeXp;
        /// - Resets EraLevel = 0 and TagAmplifiers = empty, granting a node-count-scaled era cooldown.
        /// </summary>
        public void HandleCultureDivide(Culture childCulture, Culture parentCulture, int? explicitYear = null)
        {
            if (childCulture == null || parentCulture == null || childCulture == parentCulture)
                return;

            var parentState = _manager.Get(parentCulture);
            var childState = _manager.Get(childCulture);
            if (parentState == null || childState == null) return;

            var retained = new HashSet<string>(parentState.OwnedNodes, StringComparer.Ordinal);
            retained.Add(CivNodeLibrary.RootNodeId);

            // 1. Strip all Specialization Crown nodes
            var toRemove = new List<string>();
            foreach (string id in retained)
            {
                var node = _library.Get(id);
                if (node == null || node.Kind == CivNodeKind.Specialization)
                    toRemove.Add(id);
            }
            for (int i = 0; i < toRemove.Count; i++)
                retained.Remove(toRemove[i]);

            // 2. Iteratively prune ~35% of non-core Ordinary outer leaves (never breaking DAG closure)
            int ordinaryCount = 0;
            foreach (string id in retained)
            {
                var node = _library.Get(id);
                if (node != null && node.Kind == CivNodeKind.Ordinary)
                    ordinaryCount++;
            }

            int targetPrune = ordinaryCount >= 2
                ? Math.Max(1, (int)Math.Round(ordinaryCount * CultureDivideLeafPruneRatio))
                : 0;

            var layouts = _library.Graph.Layouts;
            var candidates = new List<CivTreeGraph.NodeLayout>();
            int pruned = 0;

            while (pruned < targetPrune)
            {
                candidates.Clear();
                foreach (string id in retained)
                {
                    if (!layouts.TryGetValue(id, out var layout) || layout.Asset.Kind != CivNodeKind.Ordinary)
                        continue;

                    bool hasRetainedChild = false;
                    for (int c = 0; c < layout.Children.Count; c++)
                    {
                        if (retained.Contains(layout.Children[c]))
                        {
                            hasRetainedChild = true;
                            break;
                        }
                    }

                    if (!hasRetainedChild)
                        candidates.Add(layout);
                }

                if (candidates.Count == 0)
                    break;

                // Peel outer frontier first (highest depth, then highest cost, then ordinal id)
                candidates.Sort((a, b) =>
                {
                    int cmpDepth = b.Depth.CompareTo(a.Depth);
                    if (cmpDepth != 0) return cmpDepth;
                    int cmpCost = b.Asset.BaseCost.CompareTo(a.Asset.BaseCost);
                    return cmpCost != 0 ? cmpCost : string.CompareOrdinal(b.Asset.id, a.Asset.id);
                });

                retained.Remove(candidates[0].Asset.id);
                pruned++;
            }

            int currentYear = explicitYear ?? (World.world?.map_stats != null ? Date.getCurrentYear() : 0);
            int cooldownYears = Math.Min(65, Math.Max(15, 12 + retained.Count / 2));

            childState.OwnedNodes.Clear();
            foreach (string id in retained)
                childState.OwnedNodes.Add(id);

            childState.NodeXp.Clear();
            childState.LastYearGain.Clear();
            childState.EraLevel = 0;
            childState.TagAmplifiers.Clear();
            childState.EraTitleHistory.Clear();
            childState.EraSampledNodes.Clear();
            childState.NextEraEligibleYear = currentYear + cooldownYears;
            childState.Initialized = true;
            childState.InvalidateContinuousCache();
            childState.SaveTo(childCulture);

            childCulture.recalcBaseStats();
        }

        private float ResolveNodeBaseXp(
            CivNodeAsset node,
            Dictionary<string, float> tagBaseXp,
            ref Dictionary<CivDomain, float> domainFallbackXp,
            Culture culture,
            int totalPop)
        {
            if (node.Tags.Count > 0 && tagBaseXp != null && tagBaseXp.Count > 0)
            {
                float sum = 0f;
                int matched = 0;
                for (int i = 0; i < node.Tags.Count; i++)
                {
                    if (tagBaseXp.TryGetValue(node.Tags[i], out float tXp))
                    {
                        sum += tXp;
                        matched++;
                    }
                }
                if (matched > 0)
                    return sum / matched;
            }

            domainFallbackXp ??= _provider.CollectDomainBaseXp(culture, totalPop);
            if (node.Kind == CivNodeKind.Core && node.CoreSourceDomains.Count > 0)
            {
                float sum = 0f;
                for (int i = 0; i < node.CoreSourceDomains.Count; i++)
                {
                    if (domainFallbackXp.TryGetValue(node.CoreSourceDomains[i], out float dXp))
                        sum += dXp;
                }
                return sum / node.CoreSourceDomains.Count;
            }

            return domainFallbackXp.TryGetValue(node.Domain, out float xp) ? xp : 1f;
        }

        private static bool MatchesDominantDirection(CivNodeAsset node, CultureDominanceInfo dominance)
        {
            if (dominance == null || dominance.DirectionBonusMultiplier <= 1.0001f)
                return false;

            if (dominance.DominantDirectionPolicy != KingdomDirectionPolicy.Balanced && node.Tags.Count > 0)
                return NodeTagLibrary.MatchesDirectionPolicy(dominance.DominantDirectionPolicy, node.Tags);

            return dominance.FocusedDomain.HasValue && dominance.FocusedDomain.Value == node.Domain;
        }
    }
}
