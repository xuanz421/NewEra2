using System.Collections.Generic;
using NewEra2.History;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    internal sealed class Ne2ArchiveWindow : MonoBehaviour
    {
        internal const string WindowId = "ne2_archive";
        private static Ne2ArchiveWindow _instance;
        private ScrollWindow _window;
        private Text _hint;
        private readonly List<KeyValueField> _rows = new List<KeyValueField>();

        internal static void Open()
        {
            if (_instance == null)
            {
                var window = Ne2WindowFactory.CreatePortraitWindow(WindowId, null, "iconFavoritesList");
                _instance = window.gameObject.AddComponent<Ne2ArchiveWindow>();
                _instance._window = window;
                var content = window.transform_content;
                content.anchorMax = Vector2.one;
                content.pivot = new Vector2(0.5f, 1f);
                var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
                layout.padding = new RectOffset(8, 8, 6, 10);
                layout.spacing = 4f;
                layout.childControlWidth = layout.childControlHeight = true;
                layout.childForceExpandWidth = true;
                layout.childForceExpandHeight = false;
                content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
                _instance._hint = Ne2WindowFactory.CreateText("ArchiveHint", content, Ne2WindowFactory.GetStatRowPrefab().name_text.fontSize, Color.white);
                ScrollWindow._all_windows[WindowId] = window;
                window.create();
            }
            ScrollWindow.showWindow(WindowId);
        }

        private void OnEnable()
        {
            Ne2WindowFactory.FitPortrait((RectTransform)transform);
            _window.titleText.font = LocalizedTextManager.current_font;
            _window.titleText.text = Ne2WindowFactory.Localize(WindowId);
            var subjects = ModClass.I.HistorySystem.Archive?.Subjects;
            _hint.font = LocalizedTextManager.current_font;
            _hint.text = Ne2WindowFactory.Localize(subjects == null ? "ne2.archive.unavailable" : "ne2.archive.hint");
            int count = subjects?.Count ?? 0;
            for (int index = 0; index < count; index++)
            {
                var subject = subjects[index];
                if (_rows.Count == index)
                {
                    var row = Ne2WindowFactory.CreateStatRow(_window.transform_content, "Archive_" + index, "ui/Icons/iconFavoriteStar");
                    Ne2WindowFactory.WrapStatRow(row);
                    _rows.Add(row);
                }
                var field = _rows[index];
                field.gameObject.SetActive(true);
                string live = HistoryArchive.LiveName(subject.Type, subject.Id);
                string label = Ne2WindowFactory.Localize("ne2.history.category." + subject.Type) + " · " + (live ?? subject.Name);
                if (subject.PausedAt > 0) label += " · " + Ne2WindowFactory.Localize("ne2.archive.paused");
                if (live == null) label += " · " + Ne2WindowFactory.Localize("ne2.archive.ended");
                label += "\n" + Ne2WindowFactory.Localize("ne2.archive.added") + " Y" + subject.AddedYear;
                if (subject.FirstYear.HasValue) label += " · " + Ne2WindowFactory.Localize("ne2.archive.first") + " Y" + subject.FirstYear;
                Ne2WindowFactory.BindStatRow(field, label, "\u25B8");
                Ne2WindowFactory.MakeRowClickable(field, () => Ne2HistoryLedgerWindow.OpenScope(subject.Type, subject.Id));
            }
            for (int index = count; index < _rows.Count; index++) _rows[index].gameObject.SetActive(false);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_window.transform_content);
        }
    }
}
