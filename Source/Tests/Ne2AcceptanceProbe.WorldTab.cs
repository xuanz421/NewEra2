#if NE2_TESTS
using System.IO;
using System.Linq;
using NewEra2.Const;
using NewEra2.Core;
using NewEra2.History;
using NewEra2.Civilization;
using NewEra2.UI;
using UnityEngine.UI;

namespace NewEra2.Tests
{
    internal static partial class Ne2AcceptanceProbe
    {
        private static string CityIndexPath => Path.ChangeExtension(_reportPath, ".city-index.png");
        private static string WorldTabPath => Path.ChangeExtension(_reportPath, ".world-tab.png");

        private static bool IsPortrait(string id)
        {
            var window = ScrollWindow._current_window;
            return window != null && window.screen_id == id && window._bg_rect.rect.height > window._bg_rect.rect.width
                && !window.scrollRect.horizontal && window.scrollRect.vertical
                && window.transform_content.rect.width <= window.transform_viewport.rect.width + 1f;
        }

        private static void StepWorldTab()
        {
            if (ScrollWindow.isAnimationActive()) return;
            var tab = Ne2PowerTab.Tab;
            if (tab == null)
            {
                Fail("ui/world-tab", "Missing world tab");
                return;
            }
            if (_settleFrames++ == 0)
            {
                ScrollWindow.hideAllEvent(pWithAnimation: false);
                LocalizedTextManager.instance.setLanguage("cz");
                var entry = UnityEngine.Resources.FindObjectsOfTypeAll<Button>()
                    .Single(item => item.name == "Button_NewEra2" && item.gameObject.activeInHierarchy);
                entry.onClick.Invoke();
                return;
            }
            if (_settleFrames < SettleFrames) return;
            var buttons = tab.GetComponentsInChildren<PowerButton>().Where(button => button.name.StartsWith("ne2_")).ToArray();
            bool valid = PowersTab.getActiveTab() == tab && buttons.Length == 6 && buttons.All(button => button.icon.sprite != null)
                && buttons.Select(button => button.name).Distinct().Count() == 6 && buttons.Any(button => button.name == Ne2PromptWindow.WindowId);
            Add(valid ? "PASS" : "FAIL", "ui/world-tab", string.Join("/", buttons.Select(button => button.name)));
            UnityEngine.ScreenCapture.CaptureScreenshot(WorldTabPath);
            Next(Stage.WaitWorldTab);
        }

        private static void ClickWorldButton(string id, Stage next)
        {
            var button = Ne2PowerTab.Tab.GetComponentsInChildren<PowerButton>(true).Single(item => item.name == id).GetComponent<Button>();
            button.onClick.Invoke();
            Next(next);
        }

        private static void StepInspectCity()
        {
            var button = ScrollWindow._current_window.transform_content.GetComponentsInChildren<Button>().First(item => item.name == "City_0");
            button.onClick.Invoke();
            Next(Stage.CheckCity);
        }

        private static void StepCheckCity()
        {
            if (ScrollWindow.isAnimationActive() || ++_settleFrames < SettleFrames) return;
            var window = ScrollWindow._current_window;
            bool opened = window?.screen_id == "city" && CityTechnologyPanel.Find(window)?.isActiveAndEnabled == true;
            Add(opened ? "PASS" : "FAIL", "ui/city-index-jump", $"Window={window?.screen_id}, city={SelectedMetas.selected_city?.name}");
            ScrollWindow.hideAllEvent(pWithAnimation: false);
            var tech = ModClass.I.CityTechnologies.Technologies.First(item => !item.IsInitialGrant);
            ModClass.I.HistorySystem.OnCityTechCompleted(World.world.cities.get(_originalCapitalId), tech, Date.getCurrentYear());
            ModClass.I.HistorySystem.OnCultureEraAdvanced(World.world.cultures.get(_targetCultureId), 1, "ne2.era_title.balanced.1", null, Date.getCurrentYear());
            ClickWorldButton("ne2_technology_records", Stage.CheckTechnology);
        }

        private static void StepCheckRecords(bool technology)
        {
            if (ScrollWindow.isAnimationActive() || ++_settleFrames < SettleFrames) return;
            var ledger = Ne2HistoryLedgerWindow.Instance;
            var entries = ModClass.I.HistorySystem.Entries;
            int expected = entries.Count(entry => technology ? entry.System == NodeSystemKind.Technology : entry.EntityType == Ne2HistoryEntityType.Kingdom);
            bool valid = expected > 0 && IsPortrait(Ne2Const.HistoryLedgerWindowId) && ledger.VisibleEntryCount == expected;
            if (!technology)
            {
                foreach (var category in new[] { Ne2HistoryEntityType.City, Ne2HistoryEntityType.Clan, Ne2HistoryEntityType.Culture, Ne2HistoryEntityType.Kingdom })
                {
                    ledger.GetComponentsInChildren<Button>().Single(button => button.name == "History_" + category).onClick.Invoke();
                    valid &= entries.All(entry => ledger.ContainsEntry(entry) == (entry.EntityType == category));
                }
            }
            Add(valid ? "PASS" : "FAIL", technology ? "ui/technology-records" : "ui/world-records", $"Visible={ledger.VisibleEntryCount}, expected={expected}");
            if (!technology) CheckHistoryPaging(ledger);
            ScrollWindow.hideAllEvent(pWithAnimation: false);
            if (technology) ClickWorldButton("ne2_world_records", Stage.CheckWorldHistory);
            else ClickWorldButton(Ne2ArchiveWindow.WindowId, Stage.CheckArchive);
        }

        private static void StepCheckArchive()
        {
            if (ScrollWindow.isAnimationActive() || ++_settleFrames < SettleFrames) return;
            var window = ScrollWindow._current_window;
            if (_settleFrames == SettleFrames)
            {
                var archive = ModClass.I.HistorySystem.Archive;
                var clan = archive?.Find(Ne2HistoryEntityType.Clan, _historyClanId);
                bool loaded = IsPortrait(Ne2ArchiveWindow.WindowId) && clan?.FirstYear != null && !string.IsNullOrEmpty(clan.Name);
                Add(loaded ? "PASS" : "FAIL", "archive/reload", $"Clan={clan?.Name}, first={clan?.FirstYear}");
                window.GetComponentsInChildren<Button>().Single(item => item.name == "Archive_0").onClick.Invoke();
                return;
            }
            var ledger = Ne2HistoryLedgerWindow.Instance;
            void Click(string id) => ledger.GetComponentsInChildren<Button>().Single(item => item.name == id && item.IsInteractable()).onClick.Invoke();
            bool valid = IsPortrait(Ne2Const.HistoryLedgerWindowId) && ledger.VisibleEntryCount == 2;
            var history = ModClass.I.HistorySystem;
            Click("ArchiveAction");
            valid &= history.Archive.Find(Ne2HistoryEntityType.Clan, _historyClanId)?.PausedAt > 0;
            Click("DeleteArchive");
            Click("CancelRemoval");
            valid &= history.Archive.Find(Ne2HistoryEntityType.Clan, _historyClanId) != null;
            Click("ArchiveAction");
            valid &= history.Archive.Find(Ne2HistoryEntityType.Clan, _historyClanId)?.PausedAt == 0;
            Click("ArchiveAction");
            Click("DeleteArchive");
            Click("DeleteArchive");
            valid &= history.Archive.Subjects.Count == 0 && ledger.VisibleEntryCount == 2;
            Click("ArchiveAction");
            valid &= history.Archive.Subjects.Count == 1;
            Add(valid ? "PASS" : "FAIL", "archive/open-cancel-remove-add", $"Entries={ledger.VisibleEntryCount}, subjects={history.Archive.Subjects.Count}");
            ScrollWindow.hideAllEvent(pWithAnimation: false);
            Next(Stage.OpenTreeCz);
        }

        private static void CheckHistoryPaging(Ne2HistoryLedgerWindow ledger)
        {
            var history = ModClass.I.HistorySystem;
            var city = World.world.cities.list.First(item => item != null && !item.isRekt() && item.getID() != _originalCapitalId);
            var tech = ModClass.I.CityTechnologies.Technologies.First(item => !item.IsInitialGrant);
            int before = history.Entries.Count;
            history.OnCityTechCompleted(city, tech, -11);
            var oldest = history.Entries.Last();
            for (int index = 0; index < 120; index++) history.OnCityTechCompleted(city, tech, 40);
            var newest = history.Entries.Last();
            void Click(string name) => ledger.GetComponentsInChildren<Button>().Single(button => button.name == name && button.IsInteractable()).onClick.Invoke();
            Click("History_City");
            bool first = ledger.VisibleEntryCount == 120 && ledger.ContainsEntry(newest) && !ledger.ContainsEntry(oldest);
            Click("NextPage");
            bool second = ledger.ContainsEntry(oldest) && !ledger.ContainsEntry(newest);
            Click("PreviousPage");
            bool previous = ledger.ContainsEntry(newest) && !ledger.ContainsEntry(oldest);
            Click("OlderPeriod");
            bool latest = ledger.VisibleEntryCount == 120 && ledger.ContainsEntry(newest);
            for (int index = 0; index < 10 && !ledger.ContainsEntry(oldest); index++) Click("OlderPeriod");
            bool earlier = ledger.ContainsEntry(oldest) && !ledger.ContainsEntry(newest);
            Click("NewerPeriod");
            bool newer = !ledger.ContainsEntry(oldest);
            Click("AllPeriods");
            bool reset = ledger.ContainsEntry(newest) && history.Entries.Count == before + 121;
            Click("History_Kingdom");
            bool separate = !ledger.ContainsEntry(newest) && !ledger.ContainsEntry(oldest);
            Add(first && second && previous && latest && earlier && newer && reset && separate ? "PASS" : "FAIL", "ui/history-paging",
                $"First={first}, second={second}, previous={previous}, latest={latest}, earlier={earlier}, newer={newer}, reset={reset}, separate={separate}");
        }
    }
}
#endif
