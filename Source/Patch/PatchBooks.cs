using System;
using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using NeoModLoader.General;
using NewEra2.Books;
using UnityEngine;

namespace NewEra2.Patch
{
    [HarmonyPatch]
    internal static class PatchBooks
    {
        private static readonly List<Book> _readBuffer = new List<Book>();

        [HarmonyPatch(typeof(BookManager), nameof(BookManager.removeObject))]
        [HarmonyPrefix]
        private static void OnBookRemoved(Book pObject)
        {
            (ModClass.I?.CityBooks as NativeCityBooks)?.OnExternalBookRemoved(pObject);
        }

        [HarmonyPatch(typeof(Book), nameof(Book.getHappiness))]
        [HarmonyPrefix]
        private static bool SafeGetHappiness(Book __instance, ref int __result)
        {
            if (__instance.getLanguage() != null) return true;
            __result = (int)__instance._base_stats_read_action["happiness"];
            return false;
        }

        [HarmonyPatch(typeof(Book), nameof(Book.getExperience))]
        [HarmonyPrefix]
        private static bool SafeGetExperience(Book __instance, ref int __result)
        {
            if (__instance.getLanguage() != null) return true;
            __result = (int)__instance._base_stats_read_action["experience"];
            return false;
        }

        [HarmonyPatch(typeof(City), nameof(City.hasBooksToRead))]
        [HarmonyPostfix]
        private static void HasBooksToReadPostfix(City __instance, Actor pActor, ref bool __result)
        {
            if (__result || pActor == null) return;
            var nativeBooks = ModClass.I?.CityBooks as NativeCityBooks;
            if (nativeBooks == null) return;

            _readBuffer.Clear();
            if (pActor.hasTag("can_read_any_book"))
            {
                nativeBooks.CollectReadableBooks(__instance, null, _readBuffer);
            }
            else if (pActor.hasLanguage())
            {
                nativeBooks.CollectReadableBooks(__instance, pActor.language, _readBuffer);
            }
            if (_readBuffer.Count > 0) __result = true;
            _readBuffer.Clear();
        }

        [HarmonyPatch(typeof(City), nameof(City.hasBooksOfLanguage))]
        [HarmonyPostfix]
        private static void HasBooksOfLanguagePostfix(City __instance, Language pLanguage, ref bool __result)
        {
            if (__result || pLanguage == null) return;
            var nativeBooks = ModClass.I?.CityBooks as NativeCityBooks;
            if (nativeBooks == null) return;

            _readBuffer.Clear();
            nativeBooks.CollectReadableBooks(__instance, pLanguage, _readBuffer);
            if (_readBuffer.Count > 0) __result = true;
            _readBuffer.Clear();
        }

        [HarmonyPatch(typeof(City), nameof(City.getRandomBookOfLanguage))]
        [HarmonyPostfix]
        private static void GetRandomBookOfLanguagePostfix(City __instance, Language pLanguage, ref Book __result)
        {
            if (pLanguage == null) return;
            var nativeBooks = ModClass.I?.CityBooks as NativeCityBooks;
            if (nativeBooks == null) return;

            _readBuffer.Clear();
            nativeBooks.CollectReadableBooks(__instance, pLanguage, _readBuffer);
            if (_readBuffer.Count > 0)
            {
                if (__result == null)
                {
                    __result = _readBuffer.GetRandom();
                }
                else
                {
                    int vanillaEstimate = Math.Max(1, __instance.countBooks());
                    if (Randy.randomInt(0, vanillaEstimate + _readBuffer.Count) >= vanillaEstimate)
                    {
                        __result = _readBuffer.GetRandom();
                    }
                }
            }
            _readBuffer.Clear();
        }

        [HarmonyPatch(typeof(City), nameof(City.getRandomBook))]
        [HarmonyPostfix]
        private static void GetRandomBookPostfix(City __instance, ref Book __result)
        {
            var nativeBooks = ModClass.I?.CityBooks as NativeCityBooks;
            if (nativeBooks == null) return;

            _readBuffer.Clear();
            nativeBooks.CollectReadableBooks(__instance, null, _readBuffer);
            if (_readBuffer.Count > 0)
            {
                if (__result == null)
                {
                    __result = _readBuffer.GetRandom();
                }
                else
                {
                    int vanillaEstimate = Math.Max(1, __instance.countBooks());
                    if (Randy.randomInt(0, vanillaEstimate + _readBuffer.Count) >= vanillaEstimate)
                    {
                        __result = _readBuffer.GetRandom();
                    }
                }
            }
            _readBuffer.Clear();
        }

        [HarmonyPatch(typeof(TooltipLibrary), nameof(TooltipLibrary.showBook))]
        [HarmonyPostfix]
        private static void ShowBookTooltipPostfix(Tooltip pTooltip, TooltipData pData)
        {
            var book = pData?.book;
            if (book == null || book.isRekt()) return;

            var nativeBooks = ModClass.I?.CityBooks as NativeCityBooks;
            if (nativeBooks == null || !nativeBooks.TryGetTrackedBook(book.id, out _, out var section, out var snap))
                return;

            var asset = book.getAsset();
            string firstVol = snap.Volumes.Count > 0 ? snap.Volumes[0].Id : null;
            var edition = snap.Volumes.Count > 0 ? snap.Volumes[0].Edition : null;
            string title = edition != null ? Ne2BookTypes.EditionTitle(edition) : Ne2BookTypes.FormatBookTitle(snap.Kind, snap.GroupId, firstVol, snap.Id);
            if (asset != null)
            {
                pTooltip.setTitle(title, asset.getLocaleID(), asset.color_text);
            }

            var sb = new StringBuilder();
            string baseDesc = asset != null ? asset.getDescriptionTranslated() : string.Empty;
            if (!string.IsNullOrEmpty(baseDesc))
            {
                sb.AppendLine(baseDesc);
                sb.AppendLine();
            }

            string shelfLabel;
            if (section == BookSection.Scattered)
            {
                shelfLabel = L("ne2.book.shelf_scattered", "Spread Shelf");
                if (edition == null) shelfLabel += $" · {Mathf.RoundToInt(snap.Strength * 100f)}%";
            }
            else if (snap.Source == BookSource.CapitalCopy)
            {
                shelfLabel = L("ne2.book.shelf_royal", "Royal Archive");
            }
            else if (snap.Kind == BookKind.Development)
            {
                shelfLabel = L("ne2.book.shelf_compendium", "Development Compendium");
            }
            else
            {
                shelfLabel = L("ne2.book.shelf_local", "Local Authored");
            }
            sb.AppendLine(Toolbox.coloredText(shelfLabel, "#FFE066"));

            if (edition != null)
            {
                for (int index = 0; index < edition.Supporting.Count; index++)
                {
                    string topic = Ne2BookTypes.FormatVolumeTitle(BookKind.Technology, edition.Supporting[index]);
                    sb.AppendLine($"· {topic} {edition.Shares[index]:0.#%}");
                }
                sb.AppendLine($"{L("ne2.book.origin_bonus", "Original yield bonus")} +{edition.Bonus:0.##%}");
                var career = ModClass.I.CareerLibrary.Get(edition.CareerId);
                sb.AppendLine($"{L(career.NameKey, career.Id)} · {L("ne2.book.practice", "Practice gain")} +{edition.PracticePercent}%");
                pTooltip.setDescription(sb.ToString().TrimEnd());
                return;
            }

            sb.AppendLine($"{L("ne2.book.volumes_header", "Volumes")} ({snap.Volumes.Count}):");
            for (int i = 0; i < snap.Volumes.Count; i++)
            {
                string volName = Ne2BookTypes.FormatVolumeTitle(snap.Kind, snap.Volumes[i].Id);
                sb.Append("· ").AppendLine(volName);
            }

            pTooltip.setDescription(sb.ToString().TrimEnd());
        }

        private static string L(string key, string fallback) => LM.Has(key) ? LM.Get(key) : fallback;
    }
}
