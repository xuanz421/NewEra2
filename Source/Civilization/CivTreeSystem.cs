using System;
using System.Collections.Generic;
using NewEra2.Core;

namespace NewEra2.Civilization
{
    /// <summary>
    /// Yearly Civilization Tree progression engine.
    /// Enforces single-round frozen unlockable sets: all currently unlockable nodes accumulate XP
    /// in parallel during a year, completed nodes are batch-committed at the end of the tick,
    /// and newly revealed/unlockable downstream nodes begin accumulating on the following year.
    /// </summary>
    public sealed class CivTreeSystem
    {
        private readonly CivNodeLibrary _library;
        private readonly CivTreeManager _manager;
        private ICivExperienceProvider _provider;
        private Func<Culture, string, float> _feedbackProvider;

        /// <summary>Raised after a node finishes and is persisted; consumed by Plan 1.3 Kingdom Development.</summary>
        public event Action<Culture, CivNodeAsset, int> OnNodeCompleted;

        public CivTreeSystem(CivNodeLibrary library, CivTreeManager manager, ICivExperienceProvider provider)
        {
            _library = library;
            _manager = manager;
            _provider = provider ?? new DefaultCivExperienceProvider();
        }

        public void SetExperienceProvider(ICivExperienceProvider provider)
        {
            if (provider != null) _provider = provider;
        }

        internal void SetFeedbackProvider(Func<Culture, string, float> provider) => _feedbackProvider = provider;

        public void ProcessYear(int currentYear)
        {
            var cultures = World.world?.cultures?.list;
            if (cultures == null) return;

            for (int i = 0; i < cultures.Count; i++)
            {
                var culture = cultures[i];
                if (culture == null || culture.isRekt()) continue;
                ProcessCultureYear(culture, currentYear);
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

            var domainBaseXp = _provider.CollectDomainBaseXp(culture, totalPop);
            float intMult = Ne2CorePopulation.ComputeIntelligenceMultiplier(avgCoreInt);
            float globalFactor = ModClass.I != null ? ModClass.I.GetCivXpFactor() : 1f;

            // Freeze the eligible unlockable set at the start of this yearly tick.
            var visibility = _library.Graph.EvaluateVisibility(state.OwnedNodes);
            var frozenUnlockable = new List<CivNodeAsset>();
            foreach (var node in _library.Graph.TopologicalOrder)
            {
                if (visibility[node.id] == CivNodeVisibility.Unlockable)
                    frozenUnlockable.Add(node);
            }

            state.LastYearGain.Clear();
            var completedThisRound = new List<CivNodeAsset>();

            foreach (var node in frozenUnlockable)
            {
                float baseXp = ResolveNodeBaseXp(node, domainBaseXp);
                float dirMult = dominance.FocusedDomain.HasValue && dominance.FocusedDomain.Value == node.Domain
                    ? dominance.DirectionBonusMultiplier
                    : 1f;
                float libMult = dominance.LibraryBonusMultiplier;
                float divineMult = _provider.GetDivineGuidanceMultiplier(culture, node);

                float feedbackMult = _feedbackProvider?.Invoke(culture, node.id) ?? 1f;
                float gain = Math.Max(0.1f, baseXp * intMult * dirMult * libMult * divineMult * globalFactor * feedbackMult);
                state.LastYearGain[node.id] = gain;

                float nextXp = state.GetXp(node.id) + gain;
                if (nextXp >= node.BaseCost)
                {
                    completedThisRound.Add(node);
                }
                else
                {
                    state.NodeXp[node.id] = nextXp;
                }
            }

            // Batch commit all completions after XP distribution so downstream nodes unlock cleanly next year.
            for (int i = 0; i < completedThisRound.Count; i++)
            {
                var node = completedThisRound[i];
                state.OwnedNodes.Add(node.id);
                state.NodeXp.Remove(node.id);
            }

            state.LastProcessedYear = currentYear;
            state.SaveTo(culture);

            for (int i = 0; i < completedThisRound.Count; i++)
            {
                OnNodeCompleted?.Invoke(culture, completedThisRound[i], currentYear);
            }
        }

        private static float ResolveNodeBaseXp(CivNodeAsset node, Dictionary<CivDomain, float> domainBaseXp)
        {
            if (node.Kind == CivNodeKind.Core && node.CoreSourceDomains.Count > 0)
            {
                float sum = 0f;
                for (int i = 0; i < node.CoreSourceDomains.Count; i++)
                {
                    if (domainBaseXp.TryGetValue(node.CoreSourceDomains[i], out float dXp))
                        sum += dXp;
                }
                return sum / node.CoreSourceDomains.Count;
            }

            return domainBaseXp.TryGetValue(node.Domain, out float xp) ? xp : 1f;
        }
    }
}
