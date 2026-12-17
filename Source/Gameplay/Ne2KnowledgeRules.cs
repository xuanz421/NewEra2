using System;
using System.Collections.Generic;
using NewEra2.Civilization;

namespace NewEra2.Gameplay
{
    public static class Ne2KnowledgeRules
    {
        private static bool _bookGatesInstalled;

        private static readonly Dictionary<string, string> BookTypeRequiredDev = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["family_story"] = "dev_writing_lib_plan",
            ["love_story"] = "dev_writing_lib_plan",
            ["friendship_story"] = "dev_writing_lib_plan",
            ["bad_story_about_king"] = "dev_writing_lib_plan",
            ["fable"] = "dev_writing_lib_plan",
            ["stewardship_manual"] = "dev_scholarship",
            ["economy_manual"] = "dev_scholarship",
            ["diplomacy_manual"] = "dev_scholarship",
            ["history_book"] = "dev_chronicles",
            ["biology_book"] = "dev_chronicles",
            ["mathbook"] = "dev_academy_system",
            ["warfare_manual"] = "dev_academy_system"
        };

        public static void InstallVanillaBookGates()
        {
            if (_bookGatesInstalled) return;
            _bookGatesInstalled = true;

            var bookTypes = AssetManager.book_types;
            if (bookTypes != null)
            {
                foreach (var pair in BookTypeRequiredDev)
                {
                    var asset = bookTypes.get(pair.Key);
                    if (asset == null) continue;
                    string reqDev = pair.Value;
                    var original = asset.requirement_check;
                    asset.requirement_check = (actor, typeAsset) =>
                        CanWrite(actor, reqDev) && (original == null || original(actor, typeAsset));
                }
            }

            var newBookPlot = AssetManager.plots_library?.get("new_book");
            if (newBookPlot != null)
            {
                var origPossible = newBookPlot.check_is_possible;
                var origForced = newBookPlot.check_can_be_forced;
                var origContinue = newBookPlot.check_should_continue;
                newBookPlot.check_is_possible = actor => CanWriteAnyBook(actor) && (origPossible == null || origPossible(actor));
                newBookPlot.check_can_be_forced = actor => CanWriteAnyBook(actor) && (origForced == null || origForced(actor));
                newBookPlot.check_should_continue = actor => CanWriteAnyBook(actor) && (origContinue == null || origContinue(actor));
            }
        }

        public static bool CanWriteAnyBook(Actor actor) => CanWrite(actor, "dev_writing_lib_plan");

        public static bool CanWriteBookType(Actor actor, string bookTypeId)
        {
            if (string.IsNullOrEmpty(bookTypeId)) return CanWriteAnyBook(actor);
            if (!BookTypeRequiredDev.TryGetValue(bookTypeId, out string reqDev)) return true;
            return CanWrite(actor, reqDev);
        }

        private static bool CanWrite(Actor actor, string legacyId)
        {
            var kingdom = actor?.kingdom;
            var mod = ModClass.I;
            if (kingdom == null || kingdom.isRekt() || !kingdom.isCiv() || mod?.KingdomAdminSystem == null) return true;
            if (mod.KingdomAdminSystem.HasLegacyPermission(kingdom, legacyId)) return true;
            var city = actor.city;
            if (city == null || city.isRekt()) return false;
            var owned = city.culture == null ? null : mod.CivTreeManager.Get(city.culture)?.OwnedNodes;
            string requirement = legacyId == "dev_writing_lib_plan" ? CivNodeLibrary.CoreScriptRitesId : CivNodeLibrary.CoreScholarshipId;
            return owned?.Contains(requirement) == true;
        }
    }
}
