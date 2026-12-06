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
            var crafts = library.Get("tech_local_crafts");
            var tools = library.Get("tech_field_tools");
            if (!library.IsLinked || academy?.System != NodeSystemKind.Development ||
                tools == null || crafts == null || !tools.Requirements.Contains(crafts) || !crafts.Dependents.Contains(tools))
                throw new InvalidOperationException("Invalid shared node links for city research.");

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

            if (CityTechnologySystem.ResearchWeight(60f, 30f) <= CityTechnologySystem.ResearchWeight(120f, 30f) ||
                CityTechnologySystem.ResearchWeight(60f, 0f) != 0d)
                throw new InvalidOperationException("City research weight must favor shorter durations.");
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
