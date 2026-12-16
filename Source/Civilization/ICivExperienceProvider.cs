using System;
using System.Collections.Generic;
using NewEra2.Core;
using NewEra2.KingdomManagement;

namespace NewEra2.Civilization
{
    public sealed class CultureDominanceInfo
    {
        public Kingdom DominantKingdom;
        public string DominantName = string.Empty;
        public bool UsedPopulationFallback;
        public float DirectionBonusMultiplier = 1f;
        public float LibraryBonusMultiplier = 1f;
        public CivDomain? FocusedDomain;
        public KingdomDirectionPolicy DominantDirectionPolicy = KingdomDirectionPolicy.Balanced;
    }

    /// <summary>
    /// Plug-in interface feeding yearly tag-driven base experience, dominant-kingdom bonuses,
    /// and divine guidance into the Civilization Tree.
    /// </summary>
    public interface ICivExperienceProvider
    {
        CultureDominanceInfo ResolveDominance(Culture culture);
        Dictionary<CivDomain, float> CollectDomainBaseXp(Culture culture, int totalPopulation);
        Dictionary<string, float> CollectTagBaseXp(Culture culture, int totalPopulation);
        float GetDivineGuidanceMultiplier(Culture culture, CivNodeAsset node);
    }

    /// <summary>
    /// Baseline native-proxy provider used during cold-start or before CareerSystem's first annual pass.
    /// Guarantees a universal population micro-floor across all 17 NodeTags so no unlockable node deadlocks at 0 XP.
    /// </summary>
    public sealed class DefaultCivExperienceProvider : ICivExperienceProvider
    {
        public const float BasePopulationFloorScale = 2.0f;

        private static readonly string[] CanonicalTags =
        {
            NodeTagLibrary.Agriculture, NodeTagLibrary.Maritime, NodeTagLibrary.Mining,
            NodeTagLibrary.Smelting, NodeTagLibrary.Craft, NodeTagLibrary.Construction,
            NodeTagLibrary.Engineering, NodeTagLibrary.Settlement, NodeTagLibrary.Hygiene,
            NodeTagLibrary.Knowledge, NodeTagLibrary.Inheritance, NodeTagLibrary.Culture,
            NodeTagLibrary.Administration, NodeTagLibrary.Diplomacy, NodeTagLibrary.Military,
            NodeTagLibrary.War, NodeTagLibrary.Lifestyle
        };

        public CultureDominanceInfo ResolveDominance(Culture culture)
        {
            var info = new CultureDominanceInfo();
            if (culture == null || culture.isRekt()) return info;

            var metrics = Ne2AnnualWorldCache.GetOrComputeCultureMetrics(culture);
            if (metrics.Kingdoms.Count == 0) return info;

            bool anyLibrary = metrics.AnyKingdomLibrary;
            Kingdom best = null;
            int bestLibs = 0;
            float bestScore = -1f;

            for (int i = 0; i < metrics.Kingdoms.Count; i++)
            {
                var slice = metrics.Kingdoms[i];
                var kingdom = slice.Kingdom;
                float score = anyLibrary ? slice.Population * (1f + slice.Libraries * 0.35f) : slice.Population;
                if (score > bestScore || (Math.Abs(score - bestScore) < 0.001f && best != null && kingdom.getID() < best.getID()))
                {
                    bestScore = score;
                    best = kingdom;
                    bestLibs = slice.Libraries;
                }
            }

            info.DominantKingdom = best;
            info.DominantName = best != null ? best.name : string.Empty;
            info.UsedPopulationFallback = !anyLibrary;
            info.DirectionBonusMultiplier = 1f;
            info.LibraryBonusMultiplier = anyLibrary && best != null && bestLibs > 0
                ? 1f + Math.Min(0.25f, bestLibs * 0.05f)
                : 1f;
            return info;
        }

        public Dictionary<string, float> CollectTagBaseXp(Culture culture, int totalPopulation)
        {
            var xp = new Dictionary<string, float>(NodeTagLibrary.CanonicalTagCount, StringComparer.Ordinal);
            float floor = totalPopulation > 0
                ? BasePopulationFloorScale * (float)Math.Log(totalPopulation + 2d)
                : 0f;

            for (int i = 0; i < CanonicalTags.Length; i++)
                xp[CanonicalTags[i]] = floor;

            if (culture == null || culture.isRekt() || totalPopulation <= 0) return xp;

            int warriors = 0;
            int leadersAndKings = 0;
            int civilians = 0;

            if (culture.units != null)
            {
                for (int i = 0; i < culture.units.Count; i++)
                {
                    var actor = culture.units[i];
                    if (actor == null || actor.isRekt()) continue;
                    if (actor.isKing() || actor.isCityLeader()) leadersAndKings++;
                    else if (actor.isWarrior()) warriors++;
                    else civilians++;
                }
            }

            var m = Ne2AnnualWorldCache.GetOrComputeCultureMetrics(culture);
            int totalStoneAndWood = m.StoredStone + m.StoredWood;

            float civFactor = (float)Math.Sqrt(civilians + 1);
            float warFactor = (float)Math.Sqrt(warriors + 1);

            xp[NodeTagLibrary.Agriculture] += civFactor * (1.2f + m.Windmills * 0.8f) + Math.Min(5f, m.StoredFood * 0.02f);
            xp[NodeTagLibrary.Maritime] += civFactor * (0.5f + m.Docks * 1.3f) + Math.Min(4f, m.StoredFish * 0.03f);
            xp[NodeTagLibrary.Mining] += civFactor * (0.8f + m.Mines * 1.1f) + Math.Min(4f, totalStoneAndWood * 0.02f);
            xp[NodeTagLibrary.Smelting] += civFactor * (0.7f + m.Mines * 0.9f) + Math.Min(5f, m.StoredMetals * 0.03f);
            xp[NodeTagLibrary.Craft] += civFactor * 0.95f + Math.Min(4f, m.StoredMetals * 0.02f);
            xp[NodeTagLibrary.Construction] += civFactor * 1.0f + m.Halls * 0.9f + Math.Min(4f, totalStoneAndWood * 0.015f);
            xp[NodeTagLibrary.Engineering] += civFactor * (0.65f + m.Windmills * 0.5f + m.Docks * 0.5f);
            xp[NodeTagLibrary.Settlement] += civFactor * 1.0f + m.Halls * 1.2f;
            xp[NodeTagLibrary.Hygiene] += civFactor * 0.8f + Math.Min(3f, m.StoredFood * 0.01f);
            xp[NodeTagLibrary.Knowledge] += leadersAndKings * 1.8f + m.Libraries * 2.8f + civFactor * 0.5f;
            xp[NodeTagLibrary.Inheritance] += leadersAndKings * 1.2f + m.Libraries * 2.5f + civFactor * 0.35f;
            xp[NodeTagLibrary.Culture] += leadersAndKings * 1.4f + m.Halls * 1.0f + civFactor * 0.6f;
            xp[NodeTagLibrary.Administration] += leadersAndKings * 2.4f + m.Halls * 1.5f;
            xp[NodeTagLibrary.Diplomacy] += leadersAndKings * 1.8f + m.Halls * 0.8f + m.Docks * 0.5f;
            xp[NodeTagLibrary.Military] += warFactor * 2.2f + m.Barracks * 1.5f;
            xp[NodeTagLibrary.War] += warFactor * 1.8f + m.Barracks * 1.1f;
            xp[NodeTagLibrary.Lifestyle] += civFactor * 1.1f + Math.Min(3f, (m.StoredFood + m.StoredFish) * 0.015f);

            return xp;
        }

        public Dictionary<CivDomain, float> CollectDomainBaseXp(Culture culture, int totalPopulation)
        {
            var tagXp = CollectTagBaseXp(culture, totalPopulation);
            float floor = totalPopulation > 0
                ? BasePopulationFloorScale * (float)Math.Log(totalPopulation + 2d)
                : 0f;

            return new Dictionary<CivDomain, float>
            {
                [CivDomain.Origin] = floor,
                [CivDomain.Agriculture] = tagXp[NodeTagLibrary.Agriculture],
                [CivDomain.Metallurgy] = (tagXp[NodeTagLibrary.Smelting] + tagXp[NodeTagLibrary.Mining] + tagXp[NodeTagLibrary.Craft]) / 3f,
                [CivDomain.Civic] = (tagXp[NodeTagLibrary.Administration] + tagXp[NodeTagLibrary.Settlement] + tagXp[NodeTagLibrary.Construction]) / 3f,
                [CivDomain.Knowledge] = (tagXp[NodeTagLibrary.Knowledge] + tagXp[NodeTagLibrary.Inheritance]) * 0.5f,
                [CivDomain.Military] = (tagXp[NodeTagLibrary.Military] + tagXp[NodeTagLibrary.War]) * 0.5f,
                [CivDomain.Maritime] = tagXp[NodeTagLibrary.Maritime],
                [CivDomain.Core] = floor
            };
        }

        public float GetDivineGuidanceMultiplier(Culture culture, CivNodeAsset node)
        {
            return ModClass.I != null ? ModClass.I.GetDivineGuidanceFactor() : 1f;
        }
    }
}
