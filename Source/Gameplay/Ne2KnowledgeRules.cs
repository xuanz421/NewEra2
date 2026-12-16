using System;
using System.Collections.Generic;
using NewEra2.Const;
using UnityEngine;

namespace NewEra2.Gameplay
{
    /// <summary>
    /// BookType writing progression gates, citizen writing/reading research feedback,
    /// and relocated vanilla learning/culture effects.
    /// </summary>
    public static class Ne2KnowledgeRules
    {
        public const float ScholarshipBookXpBase = 2.0f;
        public const float ScholarshipBookXpYearlyCap = 20.0f;
        public const float GrandLecturesReadingXpCap = 5.0f;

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
                        HasRequiredDev(actor, reqDev) && (original == null || original(actor, typeAsset));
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

        public static bool CanWriteAnyBook(Actor actor) => HasRequiredDev(actor, "dev_writing_lib_plan");

        public static bool CanWriteBookType(Actor actor, string bookTypeId)
        {
            if (string.IsNullOrEmpty(bookTypeId)) return CanWriteAnyBook(actor);
            if (!BookTypeRequiredDev.TryGetValue(bookTypeId, out string reqDev)) return true;
            return HasRequiredDev(actor, reqDev);
        }

        public static bool HasRequiredDev(Actor actor, string devId)
        {
            var kingdom = actor?.kingdom;
            if (kingdom == null || kingdom.isRekt() || !kingdom.isCiv()) return true;
            var admin = ModClass.I?.KingdomAdminSystem;
            return admin == null || admin.HasDevelopment(kingdom, devId);
        }

        public static void OnBookWritten(Actor actor, Book book)
        {
            if (actor == null || book == null || SmoothLoader.isLoading()) return;
            var kingdom = actor.kingdom;
            var mod = ModClass.I;
            if (kingdom == null || kingdom.isRekt() || !kingdom.isCiv() || mod?.KingdomAdminSystem == null) return;
            if (!mod.KingdomAdminSystem.HasDevelopment(kingdom, "dev_scholarship")) return;

            float reward = ScholarshipBookXpBase;
            if (mod.KingdomAdminSystem.HasDevelopment(kingdom, "dev_spec_grand_lectures"))
                reward *= 1.5f;

            AwardBookFeedback(kingdom, Date.getCurrentYear(), reward, isReading: false);
        }

        public static void OnBookRead(Actor reader)
        {
            if (reader == null || SmoothLoader.isLoading()) return;
            var kingdom = reader.kingdom;
            var mod = ModClass.I;
            if (kingdom == null || kingdom.isRekt() || !kingdom.isCiv() || mod?.KingdomAdminSystem == null) return;
            if (!mod.KingdomAdminSystem.HasDevelopment(kingdom, "dev_spec_grand_lectures")) return;

            AwardBookFeedback(kingdom, Date.getCurrentYear(), 1.0f, isReading: true);
        }

        private static void AwardBookFeedback(Kingdom kingdom, int year, float reward, bool isReading)
        {
            var state = ModClass.I?.KingdomAdminManager?.Get(kingdom);
            if (state == null || string.IsNullOrEmpty(state.SlotNodeId) || state.SlotRequiredXp <= 0f) return;

            kingdom.data.get(Ne2Const.DataKingdomBookXpYear, out int recordedYear, int.MinValue);
            kingdom.data.get(Ne2Const.DataKingdomBookXpTotal, out float awarded, 0f);
            kingdom.data.get(Ne2Const.DataKingdomBookReadXp, out float readAwarded, 0f);

            if (recordedYear != year)
            {
                awarded = 0f;
                readAwarded = 0f;
            }

            if (isReading)
                reward = Mathf.Min(reward, GrandLecturesReadingXpCap - readAwarded);

            float remaining = ScholarshipBookXpYearlyCap - awarded;
            float gain = Mathf.Min(reward, remaining);
            if (gain <= 0f) return;

            state.SlotXp += gain;
            kingdom.data.set(Ne2Const.DataKingdomBookXpYear, year);
            kingdom.data.set(Ne2Const.DataKingdomBookXpTotal, awarded + gain);
            kingdom.data.set(Ne2Const.DataKingdomBookReadXp, readAwarded + (isReading ? gain : 0f));
            state.SaveTo(kingdom);
        }
    }
}
