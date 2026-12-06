using System;
using System.Collections.Generic;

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
    }

    /// <summary>
    /// Plug-in interface feeding yearly base experience, dominant-kingdom bonuses,
    /// and divine guidance into the Civilization Tree.
    /// Plan 1.1 provides a lightweight native-proxy stub; Plan 1.3/1.5/2.3 swap in full implementations.
    /// </summary>
    public interface ICivExperienceProvider
    {
        CultureDominanceInfo ResolveDominance(Culture culture);
        Dictionary<CivDomain, float> CollectDomainBaseXp(Culture culture, int totalPopulation);
        float GetDivineGuidanceMultiplier(Culture culture, CivNodeAsset node);
    }

    /// <summary>
    /// Plan 1.1 stub provider:
    /// - Population micro-floor ensures no unlockable node deadlocks at 0 XP.
    /// - Uses native actor roles/professions and city building/resource proxies until Plan 2.3's full career system lands.
    /// - Resolves Dominant Kingdom by (population + library presence), smoothly falling back to highest same-culture population when no libraries exist.
    /// </summary>
    public sealed class DefaultCivExperienceProvider : ICivExperienceProvider
    {
        public const float BasePopulationFloorScale = 2.0f;

        public CultureDominanceInfo ResolveDominance(Culture culture)
        {
            var info = new CultureDominanceInfo();
            if (culture == null || culture.isRekt() || World.world?.cities == null) return info;

            var popByKingdom = new Dictionary<Kingdom, int>();
            var libraryCountByKingdom = new Dictionary<Kingdom, int>();
            bool anyLibrary = false;

            foreach (var city in World.world.cities.list)
            {
                if (city == null || city.isRekt() || city.kingdom == null || city.kingdom.isRekt()) continue;
                if (city.culture != culture) continue;

                var kingdom = city.kingdom;
                int cityPop = city.units != null ? city.units.Count : 0;
                popByKingdom.TryGetValue(kingdom, out int existingPop);
                popByKingdom[kingdom] = existingPop + cityPop;

                int libs = CountLibraries(city);
                if (libs > 0)
                {
                    anyLibrary = true;
                    libraryCountByKingdom.TryGetValue(kingdom, out int existingLib);
                    libraryCountByKingdom[kingdom] = existingLib + libs;
                }
            }

            if (popByKingdom.Count == 0) return info;

            Kingdom best = null;
            float bestScore = -1f;
            foreach (var pair in popByKingdom)
            {
                var kingdom = pair.Key;
                int pop = pair.Value;
                libraryCountByKingdom.TryGetValue(kingdom, out int libs);

                // Cold-start degradation: when no same-culture city has a library yet, rank purely by population.
                float score = anyLibrary ? pop * (1f + libs * 0.35f) : pop;
                if (score > bestScore || (Math.Abs(score - bestScore) < 0.001f && best != null && kingdom.getID() < best.getID()))
                {
                    bestScore = score;
                    best = kingdom;
                }
            }

            info.DominantKingdom = best;
            info.DominantName = best != null ? best.name : string.Empty;
            info.UsedPopulationFallback = !anyLibrary;
            info.DirectionBonusMultiplier = 1f; // Hooked up in Plan 1.3 (Civil Affairs / Direction Policy)
            info.LibraryBonusMultiplier = anyLibrary && best != null && libraryCountByKingdom.TryGetValue(best, out int bestLibs) && bestLibs > 0
                ? 1f + Math.Min(0.25f, bestLibs * 0.05f) // Placeholder until Plan 1.5 Royal Library
                : 1f;
            return info;
        }

        public Dictionary<CivDomain, float> CollectDomainBaseXp(Culture culture, int totalPopulation)
        {
            var xp = new Dictionary<CivDomain, float>
            {
                [CivDomain.Origin] = 0f,
                [CivDomain.Agriculture] = 0f,
                [CivDomain.Metallurgy] = 0f,
                [CivDomain.Civic] = 0f,
                [CivDomain.Knowledge] = 0f,
                [CivDomain.Military] = 0f,
                [CivDomain.Maritime] = 0f,
                [CivDomain.Core] = 0f
            };

            if (culture == null || culture.isRekt() || totalPopulation <= 0) return xp;

            // Universal micro-floor so no unlockable node can deadlock at 0 XP
            float floor = BasePopulationFloorScale * (float)Math.Log(totalPopulation + 2d);
            foreach (CivDomain domain in Enum.GetValues(typeof(CivDomain)))
                xp[domain] = floor;

            int warriors = 0;
            int leadersAndKings = 0;
            int civilians = 0;

            if (culture.units != null)
            {
                foreach (var actor in culture.units)
                {
                    if (actor == null || actor.isRekt()) continue;
                    if (actor.isKing() || actor.isCityLeader()) leadersAndKings++;
                    else if (actor.isWarrior()) warriors++;
                    else civilians++;
                }
            }

            // Lightweight native proxies (replaced by Plan 2.3 full career proficiency system)
            int windmills = 0;
            int mines = 0;
            int docks = 0;
            int libraries = 0;
            int halls = 0;
            int barracks = 0;
            int storedFood = 0;
            int storedMetals = 0;

            if (World.world?.cities != null)
            {
                foreach (var city in World.world.cities.list)
                {
                    if (city == null || city.isRekt() || city.culture != culture) continue;
                    if (city.buildings != null)
                    {
                        foreach (var b in city.buildings)
                        {
                            if (b == null || b.asset == null || b.isUnderConstruction()) continue;
                            string type = b.asset.type;
                            if (type == "type_windmill") windmills++;
                            else if (type == "type_mine") mines++;
                            else if (type == "type_docks") docks++;
                            else if (type == "type_library") libraries++;
                            else if (type == "type_hall") halls++;
                            else if (type == "type_barracks") barracks++;
                        }
                    }

                    // Micro resource-output proxy
                    storedFood += city.getResourcesAmount("wheat") + city.getResourcesAmount("bread");
                    storedMetals += city.getResourcesAmount("common_metals") + city.getResourcesAmount("stone");
                }
            }

            float civFactor = (float)Math.Sqrt(civilians + 1);
            xp[CivDomain.Agriculture] += civFactor * (1.2f + windmills * 0.8f) + Math.Min(6f, storedFood * 0.02f);
            xp[CivDomain.Metallurgy] += civFactor * (0.9f + mines * 1.1f) + Math.Min(6f, storedMetals * 0.03f);
            xp[CivDomain.Maritime] += civFactor * (0.6f + docks * 1.3f);
            xp[CivDomain.Military] += (float)Math.Sqrt(warriors + 1) * 2.2f + barracks * 1.5f;
            xp[CivDomain.Civic] += (leadersAndKings * 2.5f) + halls * 1.6f;
            xp[CivDomain.Knowledge] += (leadersAndKings * 1.8f) + libraries * 3.0f + civFactor * 0.5f;

            return xp;
        }

        public float GetDivineGuidanceMultiplier(Culture culture, CivNodeAsset node)
        {
            return ModClass.I != null ? ModClass.I.GetDivineGuidanceFactor() : 1f;
        }

        private static int CountLibraries(City city)
        {
            if (city?.buildings == null) return 0;
            int count = 0;
            foreach (var b in city.buildings)
            {
                if (b != null && b.asset != null && !b.isUnderConstruction() && b.asset.type == "type_library")
                    count++;
            }
            return count;
        }
    }
}
