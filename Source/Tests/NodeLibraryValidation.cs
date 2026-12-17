#if NE2_TESTS
using System;
using System.Linq;
using NewEra2.CityResearch;
using NewEra2.Core;

namespace NewEra2.Tests
{
    internal static class NodeLibraryValidation
    {
        internal static void RunAll(NodeLibrary library)
        {
            var academy = library.Get("dev_academy_system");
            var house1 = library.Get("tech_house_1");
            var house2 = library.Get("tech_house_2");
            if (!library.IsLinked || library.Count != 318 || academy?.System != NodeSystemKind.Development ||
                house1 == null || house2 == null || !house2.Requirements.Contains(house1) || !house1.Dependents.Contains(house2))
                throw new InvalidOperationException($"Invalid shared node links (Count={library.Count}).");

            var duplicate = new NodeLibrary();
            duplicate.Add("same", NodeSystemKind.Civilization, null, Array.Empty<string>());
            ExpectInvalid(() => duplicate.Add("same", NodeSystemKind.Technology, null, Array.Empty<string>()));

            var dangling = new NodeLibrary();
            dangling.Add("tech", NodeSystemKind.Technology, null, new[] { "missing" });
            ExpectInvalid(dangling.LinkAssets);

            var cycle = new NodeLibrary();
            cycle.Add("first", NodeSystemKind.Technology, null, new[] { "second" });
            cycle.Add("second", NodeSystemKind.Technology, null, new[] { "first" });
            ExpectInvalid(cycle.LinkAssets);

            if (CityTechnologySystem.ResearchWeight(60f) <= CityTechnologySystem.ResearchWeight(120f) ||
                CityTechnologySystem.ResearchWeight(0f) != 0d || CityTechnologySystem.BreakthroughRate(null) <= 0f
                || CityTechnologySystem.EurekaChance(null) != 0f)
                throw new InvalidOperationException("Invalid breakthrough weight or unstaffed research rate.");
        }

        private static void ExpectInvalid(Action action)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("Invalid shared node graph was accepted.");
        }
    }
}
#endif
