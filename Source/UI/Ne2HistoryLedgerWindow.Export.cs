using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NewEra2.History;
using UnityEngine;
using UnityEngine.UI;
using static NewEra2.UI.Ne2WindowFactory;

namespace NewEra2.UI
{
    public sealed partial class Ne2HistoryLedgerWindow
    {
        private readonly HashSet<Ne2HistoryEntry> _selected = new HashSet<Ne2HistoryEntry>();
        private bool _selecting;
        private bool _exporting;
        private int _selectionVersion;
        private FilterChipVisual _toggleExport, _selectAll, _clearSelection, _copy, _save, _folder;
        private RectTransform _actions;
        private Text _exportStatus;

        private void BuildExportBar(Transform content)
        {
            var bar = CreateHorizontalBar("ExportBar", content, 18f, 3f);
            _toggleExport = CreateChip("ToggleExport", bar, () =>
            {
                if (_selecting) ResetSelection();
                else _selecting = true;
                _confirmRemoval = false;
                _cancelRemoval.Button.gameObject.SetActive(false);
                _archiveAction.Button.gameObject.SetActive(true);
                ShowPage();
            });
            _selectAll = CreateChip("SelectMatches", bar, () =>
            {
                _selected.UnionWith(_matches);
                ShowPage();
            });
            _clearSelection = CreateChip("ClearSelection", bar, () =>
            {
                _selected.Clear();
                ShowPage();
            });
            _actions = CreateHorizontalBar("ExportActions", content, 18f, 3f);
            _copy = CreateChip("CopyRecords", _actions, () => Export(false));
            _save = CreateChip("SaveRecords", _actions, () => Export(true));
            _folder = CreateChip("OpenExports", _actions, OpenExports);
            _exportStatus = CreateText("ExportStatus", content, _nativeFontSize, GoldAccentColor, TextAnchor.MiddleCenter);
            _exportStatus.supportRichText = false;
        }

        private void ResetSelection()
        {
            _selectionVersion++;
            _selecting = _exporting = false;
            _selected.Clear();
        }

        private void OnDisable()
        {
            ResetSelection();
            _confirmRemoval = false;
            _matches.Clear();
            foreach (var row in _rowPool) row.Entry = null;
        }

        private void UpdateExportBar()
        {
            _archiveBar.gameObject.SetActive(!_selecting && _scopeId >= 0);
            _actions.gameObject.SetActive(_selecting);
            _exportStatus.gameObject.SetActive(_selecting);
            _selectAll.Button.gameObject.SetActive(_selecting);
            _clearSelection.Button.gameObject.SetActive(_selecting);
            UpdateChipVisual(_toggleExport, Localize(_selecting ? "ne2.export.done" : "ne2.export.start"), _selecting);
            if (!_selecting) return;
            UpdateChipVisual(_selectAll, Localize("ne2.export.all"), false);
            UpdateChipVisual(_clearSelection, Localize("ne2.export.clear"), false);
            UpdateChipVisual(_copy, Localize("ne2.export.copy"), false);
            UpdateChipVisual(_save, Localize("ne2.export.save"), false);
            UpdateChipVisual(_folder, Localize("ne2.export.folder"), false);
            _copy.Button.interactable = _save.Button.interactable = _clearSelection.Button.interactable = !_exporting && _selected.Count > 0;
            _selectAll.Button.interactable = !_exporting && _selected.Count < _matches.Count;
            _exportStatus.font = LocalizedTextManager.current_font;
            string key = _exporting ? "ne2.export.busy" : _matches.Count == 0 ? "ne2.export.empty" : "ne2.export.hint";
            _exportStatus.text = $"{_selected.Count} / {_matches.Count} · {Localize(key)}";
        }

        private void OpenExports()
        {
            try
            {
                string folder = HistoryExport.Folder;
                Directory.CreateDirectory(folder);
                Application.OpenURL(new Uri(folder).AbsoluteUri);
            }
            catch (Exception error)
            {
                Debug.LogWarning("[NewEra2] Cannot open export directory: " + error.Message);
                _exportStatus.text = Localize("ne2.export.failed");
            }
        }

        private static readonly Regex ColorTag = new Regex(@"</?color(?:=[^>]+)?>", RegexOptions.IgnoreCase);

        private async void Export(bool save)
        {
            if (_exporting || !_selecting || _selected.Count == 0) return;
            int version = _selectionVersion;
            var world = World.world?.map_stats;
            _exporting = true;
            UpdateExportBar();
            string status = Localize("ne2.export.failed");
            try
            {
                string title = Localize("ne2.export.records");
                var lines = new List<(int Year, string Text)>(_selected.Count);
                // Keep game objects and localization on Unity's thread. Restore registration order for ties.
                for (int i = _matches.Count - 1; i >= 0; i--)
                {
                    var entry = _matches[i];
                    if (_selected.Contains(entry))
                    {
                        var (label, date) = Describe(entry, false);
                        lines.Add((entry.Year, $"- {date} · {label}"));
                    }
                    if (i > 0 && i % 128 == 0)
                    {
                        await Task.Yield();
                        if (version != _selectionVersion || world != World.world?.map_stats) return;
                    }
                }
                string folder = save ? HistoryExport.Folder : null;
                string result = await Task.Run(() =>
                {
                    var ordered = lines.OrderBy(line => line.Year).Select(line =>
                        ColorTag.Replace(line.Text, string.Empty).Replace('\r', ' ').Replace('\n', ' '));
                    string text = "# " + title + "\n\n" + string.Join("\n", ordered) + "\n";
                    return save ? HistoryExport.Save(folder, text) : text;
                });
                if (version != _selectionVersion || world != World.world?.map_stats) return;
                status = save ? Localize("ne2.export.saved") + " · " + result : Localize(HistoryExport.Copy(result));
            }
            catch (Exception error)
            {
                Debug.LogWarning("[NewEra2] Export failed: " + error.Message);
            }
            finally
            {
                if (version == _selectionVersion && this != null)
                {
                    _exporting = false;
                    UpdateExportBar();
                    _exportStatus.text = status;
                }
            }
        }
    }
}
