#if NE2_TESTS
using System.IO;
using System.Linq;
using NewEra2.History;
using NewEra2.UI;
using UnityEngine.UI;

namespace NewEra2.Tests
{
    internal static partial class Ne2AcceptanceProbe
    {
        private static bool _historyExportOnly;
        private static string _copiedText;
        private static string _exportSubject;
        private static string ExportShot => Path.ChangeExtension(_reportPath, ".export.png");
        private static string PromptShot => Path.ChangeExtension(_reportPath, ".prompts.png");

        private static void PrepareHistoryExport(City city)
        {
            HistoryExport.CaptureCopy = value => _copiedText = value;
            HistoryExport.TestDirectory = Path.ChangeExtension(_reportPath, ".exports");
            var history = ModClass.I.HistorySystem;
            var tech = ModClass.I.CityTechnologies.Technologies.First(item => !item.IsInitialGrant);
            _exportSubject = city.name;
            history.Archive.Add(Ne2HistoryEntityType.City, city.getID(), history.Entries);
            for (int i = 0; i < 241; i++) history.OnCityTechCompleted(city, tech, i == 0 ? -11 : 40);
            history.SaveLedger();
            var data = World.world.map_stats.custom_data;
            data.get("ne2_archive_v1", out string archive, string.Empty);
            data.get("ne2_history_v1", out string recent, string.Empty);
            history.SaveLedger();
            data.get("ne2_archive_v1", out string archiveAgain, string.Empty);
            data.get("ne2_history_v1", out string recentAgain, string.Empty);
            var restored = new Ne2HistorySystem();
            bool valid = !string.IsNullOrEmpty(archive) && !string.IsNullOrEmpty(recent)
                && ReferenceEquals(archive, archiveAgain) && ReferenceEquals(recent, recentAgain)
                && restored.Archive.Find(Ne2HistoryEntityType.City, city.getID())?.FirstYear == -11
                && restored.Entries.Count == history.Entries.Count;
            Add(valid ? "PASS" : "FAIL", "export/persistence", $"Entries={restored.Entries.Count}");
        }

        private static void CheckPrompts()
        {
            if (ScrollWindow.isAnimationActive() || ++_settleFrames < SettleFrames) return;
            if (_settleFrames == SettleFrames)
            {
                var rows = ScrollWindow._current_window.GetComponentsInChildren<Button>().Where(b => b.name.StartsWith("Prompt_")).ToArray();
                bool valid = IsPortrait(Ne2PromptWindow.WindowId) && rows.Length == 5;
                foreach (var row in rows)
                {
                    _copiedText = null;
                    row.onClick.Invoke();
                    valid &= _copiedText != null && _copiedText.StartsWith(Ne2WindowFactory.Localize("ne2.prompt.common") + "\n")
                        && _copiedText.EndsWith(Ne2WindowFactory.Localize("ne2.prompt." + row.name.Substring(7) + ".body"))
                        && !_copiedText.Contains("ne2.prompt.");
                }
                Add(valid ? "PASS" : "FAIL", "export/prompts", $"Templates={rows.Length}");
                UnityEngine.ScreenCapture.CaptureScreenshot(PromptShot);
                return;
            }
            if (!File.Exists(PromptShot)) return;
            ScrollWindow.hideAllEvent(pWithAnimation: false);
            ClickWorldButton("ne2_technology_records", Stage.CheckSelection);
        }

        private static Button ExportButton(string name) => Ne2HistoryLedgerWindow.Instance.GetComponentsInChildren<Button>()
            .Single(item => item.name == name);

        private static void ExportClick(string name)
        {
            var button = ExportButton(name);
            if (!button.IsInteractable()) throw new System.InvalidOperationException("Disabled: " + name);
            button.onClick.Invoke();
        }

        private static void CheckSelection()
        {
            if (ScrollWindow.isAnimationActive() || ++_settleFrames < SettleFrames) return;
            ExportClick("ToggleExport");
            bool empty = !ExportButton("CopyRecords").IsInteractable();
            ExportClick("LedgerRow_0");
            ExportClick("NextPage");
            ExportClick("NextPage");
            ExportClick("LedgerRow_0");
            Add(empty && ExportButton("SaveRecords").IsInteractable() ? "PASS" : "FAIL", "export/select", "Pages 1 and 3");
            _copiedText = null;
            ExportClick("CopyRecords");
            Next(Stage.CheckCopy);
        }

        private static void CheckCopy()
        {
            if (!ExportButton("CopyRecords").IsInteractable()) return;
            var rows = (_copiedText ?? "").Split('\n').Where(line => line.StartsWith("- ")).ToArray();
            bool valid = rows.Length == 2 && rows[0].StartsWith("- Y-11 ") && rows[1].StartsWith("- Y40 ")
                && rows.All(line => line.Contains(_exportSubject) && !line.Contains("<color"));
            ExportClick("OlderPeriod");
            ExportClick("ToggleExport");
            valid &= !ExportButton("CopyRecords").IsInteractable();
            ExportClick("SelectMatches");
            ExportClick("ClearSelection");
            valid &= !ExportButton("SaveRecords").IsInteractable();
            Add(valid ? "PASS" : "FAIL", "export/copy-filter", $"Rows={rows.Length}");
            ExportClick("SelectMatches");
            ExportClick("SaveRecords");
            Next(Stage.CheckFile);
        }

        private static void CheckPermanentHistory()
        {
            var history = ModClass.I.HistorySystem;
            var city = World.world.cities.list.First(item => item != null && !item.isRekt() && item.name == _exportSubject);
            long cityId = city.getID();
            long kingdomId = city.kingdom.getID();
            var tech = ModClass.I.CityTechnologies.Technologies.First(item => !item.IsInitialGrant);
            history.RecordLifecycle(Ne2HistoryEntityType.Kingdom, kingdomId, city.kingdom.name, "kingdom_ended");
            for (int i = 0; i < Ne2HistorySystem.MaxLedgerEntries + 10; i++) history.OnCityTechCompleted(city, tech, 50);
            bool before = history.Archive.Retained.Any(item => item.EntityId == cityId && item.Year == -11);
            var subject = history.Archive.Find(Ne2HistoryEntityType.City, cityId);
            history.Archive.ToggleTracking(subject, history.Entries);
            history.SaveLedger();
            history = new Ne2HistorySystem();
            bool paused = history.Archive.Find(Ne2HistoryEntityType.City, cityId)?.PausedAt > 0;
            for (int i = 0; i < Ne2HistorySystem.MaxLedgerEntries + 5; i++) history.OnCityTechCompleted(city, tech, 50);
            history.SaveLedger();
            history = new Ne2HistorySystem();
            var kept = history.Archive.Retained;
            bool preserved = kept.Any(item => item.Year == -11)
                && kept.Count(item => item.EntityId == cityId && item.Year == 50 && item.System == NewEra2.Core.NodeSystemKind.Technology) == Ne2HistorySystem.MaxLedgerEntries + 10;
            Add(paused && preserved ? "PASS" : "FAIL", "history/unfavorite", $"Paused={paused}, retained before cutoff={preserved}");
            bool removed = history.Archive.DeleteArchive(Ne2HistoryEntityType.City, cityId);
            history.SaveLedger();
            var restored = new Ne2HistorySystem();
            var archive = restored.Archive;
            bool HasOne(string category, long id) => archive.Retained.Count(item => item.SubCategory == category && item.EntityId == id) == 1;
            bool founded = HasOne("kingdom_created", kingdomId) && HasOne("city_created", cityId);
            bool ended = HasOne("kingdom_ended", kingdomId);
            bool expired = !archive.Retained.Any(item => item.Year == -11);
            bool valid = before && removed && archive.Subjects.Count == 0 && founded && ended && expired
                && restored.Entries.Count == Ne2HistorySystem.MaxLedgerEntries;
            Add(valid ? "PASS" : "FAIL", "history/permanent", $"Founded={founded}, ended={ended}, ordinary expired={expired}, removed={removed}, retained={archive.Retained.Count}");
        }

        private static void CheckFile()
        {
            if (!ExportButton("SaveRecords").IsInteractable()) return;
            if (_settleFrames++ == 0)
            {
                UnityEngine.ScreenCapture.CaptureScreenshot(ExportShot);
                return;
            }
            if (!File.Exists(ExportShot)) return;
            string path = Directory.GetFiles(HistoryExport.Folder).Single();
            var lines = File.ReadAllLines(path, new System.Text.UTF8Encoding(false, true));
            var rows = lines.Where(line => line.StartsWith("- ")).ToArray();
            bool valid = path.EndsWith(".md") && lines[0] == "# " + Ne2WindowFactory.Localize("ne2.export.records")
                && rows.Length == 240 && rows.All(line => line.StartsWith("- Y40 ") && line.Contains(_exportSubject));
            CheckPermanentHistory();
            Add(valid ? "PASS" : "FAIL", "export/file", $"Rows={rows.Length}, path={path}");
            WriteReportAndQuit();
        }
    }
}
#endif
