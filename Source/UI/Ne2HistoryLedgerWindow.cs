using System;
using System.Collections.Generic;
using NeoModLoader.General;
using NewEra2.Const;
using NewEra2.Core;
using NewEra2.History;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Track-2 multi-dimensional evolution ledger window (Plan 2.4).
    /// Supports filtering by system (All/Civ/Dev/Mgt/Tech), tag (All + 17 tags), and entity scope,
    /// using pooled native WorldBox pixel rows with click-to-inspect entity navigation.
    /// </summary>
    public sealed class Ne2HistoryLedgerWindow : MonoBehaviour
    {
        private const float DesignWidth = 460f;
        private const float DesignHeight = 336f;
        private const int MaxDisplayRows = 120;

        internal static Ne2HistoryLedgerWindow Instance { get; private set; }

        private sealed class FilterChipVisual
        {
            public Button Button;
            public Image Background;
            public Text Label;
        }

        private sealed class LedgerRowVisual
        {
            public GameObject Root;
            public KeyValueField Field;
            public Button Button;
            public Ne2HistoryEntry Entry;
        }

        private static readonly Color ActiveBg = new Color(1f, 0.96f, 0.82f, 0.45f);
        private static readonly Color InactiveBg = new Color(0.15f, 0.17f, 0.15f, 0.25f);
        private static readonly Color ActiveText = new Color(1f, 0.94f, 0.74f, 1f);
        private static readonly Color InactiveText = new Color(0.74f, 0.76f, 0.70f, 1f);

        private ScrollWindow _window;
        private RectTransform _rect;
        private float _frameMargin;
        private int _nativeFontSize = 7;
        private Sprite _innerSlicedSprite;

        private readonly Dictionary<int, FilterChipVisual> _sysChips = new Dictionary<int, FilterChipVisual>();
        private FilterChipVisual _tagCycleChip;
        private FilterChipVisual _scopeToggleChip;
        private KeyValueField _summaryRow;
        private RectTransform _rowsHost;
        private readonly List<LedgerRowVisual> _rowPool = new List<LedgerRowVisual>(32);

        private int _selectedSystemFilter = -1; // -1 = All, 0..3 = NodeSystemKind
        private int _selectedTagIndex = -1;     // -1 = All, 0..16 = NodeTagLibrary index
        private bool _filterSelectedEntityOnly;
        private int _visibleCount;

        internal int VisibleEntryCount => _visibleCount;

        internal static void Open(int initialSystemFilter = -1)
        {
            if (Instance == null) Create();
            Instance._selectedSystemFilter = initialSystemFilter;
            bool wasActive = Instance.isActiveAndEnabled;
            ScrollWindow.showWindow(Ne2Const.HistoryLedgerWindowId);
            if (wasActive || !Instance.isActiveAndEnabled) Instance.Refresh();
        }

        private static void Create()
        {
            float frameMargin = Mathf.Max(16f, Ne2WindowFactory.GetBackOverhang() + 8f);
            var window = Ne2WindowFactory.CreateWideWindow(
                Ne2Const.HistoryLedgerWindowId,
                "world_history",
                "iconBooks",
                DesignWidth,
                DesignHeight);

            var inst = window.gameObject.AddComponent<Ne2HistoryLedgerWindow>();
            Instance = inst;
            inst._window = window;
            inst._rect = (RectTransform)window.transform;
            inst._frameMargin = frameMargin;
            Ne2WindowFactory.FitWindowToCanvas(inst._rect, DesignWidth, DesignHeight, frameMargin);

            var rowSample = Ne2WindowFactory.GetStatRowPrefab();
            if (rowSample?.name_text != null) inst._nativeFontSize = rowSample.name_text.fontSize;
            inst._innerSlicedSprite = SpriteTextureLoader.getSprite("ui/special/windowInnerSliced");

            inst.BuildLayout(window);
            Ne2WindowFactory.ConfigureVerticalScrollOnly(window);

            ScrollWindow._all_windows[Ne2Const.HistoryLedgerWindowId] = window;
            window.create();
        }

        private void BuildLayout(ScrollWindow window)
        {
            var content = window.transform_content;
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = Vector2.zero;

            var vLayout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vLayout.padding = new RectOffset(8, 8, 6, 8);
            vLayout.spacing = 4f;
            vLayout.childControlWidth = true;
            vLayout.childForceExpandWidth = true;
            vLayout.childControlHeight = true;
            vLayout.childForceExpandHeight = false;

            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Row 1: System filter chips
            var sysBar = CreateHorizontalBar("SystemFilterBar", content, 17f, 3f);
            AddSysChip(sysBar, -1, "ne2.history.filter_all");
            AddSysChip(sysBar, (int)NodeSystemKind.Civilization, "ne2.history.filter_civ");
            AddSysChip(sysBar, (int)NodeSystemKind.Development, "ne2.history.filter_dev");
            AddSysChip(sysBar, (int)NodeSystemKind.Management, "ne2.history.filter_mgt");
            AddSysChip(sysBar, (int)NodeSystemKind.Technology, "ne2.history.filter_tech");

            // Row 2: Tag filter cycler + Entity scope toggle
            var subBar = CreateHorizontalBar("SubFilterBar", content, 16f, 4f);
            _tagCycleChip = CreateChip("TagFilterChip", subBar, () =>
            {
                var tags = ModClass.I?.NodeTags;
                int count = tags != null ? tags.Count : 0;
                _selectedTagIndex = count > 0 ? (_selectedTagIndex + 1 >= count ? -1 : _selectedTagIndex + 1) : -1;
                Refresh();
            });
            _scopeToggleChip = CreateChip("ScopeFilterChip", subBar, () =>
            {
                _filterSelectedEntityOnly = !_filterSelectedEntityOnly;
                Refresh();
            });

            _summaryRow = Ne2WindowFactory.CreateStatRow(content, "LedgerSummaryRow");
            Ne2WindowFactory.CreateDivider(content, "LedgerDivider");

            _rowsHost = Ne2WindowFactory.CreateRect("LedgerRowsHost", content);
            var rowsLayout = _rowsHost.gameObject.AddComponent<VerticalLayoutGroup>();
            rowsLayout.spacing = 2f;
            rowsLayout.childControlWidth = true;
            rowsLayout.childForceExpandWidth = true;
            rowsLayout.childControlHeight = true;
            rowsLayout.childForceExpandHeight = false;
        }

        private void AddSysChip(Transform parent, int filterId, string localeKey)
        {
            _sysChips[filterId] = CreateChip("Sys_" + filterId, parent, () =>
            {
                _selectedSystemFilter = filterId;
                Refresh();
            });
        }

        private FilterChipVisual CreateChip(string name, Transform parent, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);

            var bg = go.GetComponent<Image>();
            bg.sprite = _innerSlicedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = InactiveBg;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bg;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(onClick);

            var le = go.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minHeight = 16f;
            le.preferredHeight = 16f;

            var label = Ne2WindowFactory.CreateText("Label", go.transform, Mathf.Max(6, _nativeFontSize - 1), InactiveText, TextAnchor.MiddleCenter);
            Ne2WindowFactory.Stretch(label.rectTransform, new Vector2(2f, 1f), new Vector2(-2f, -1f));
            label.horizontalOverflow = HorizontalWrapMode.Overflow;

            return new FilterChipVisual { Button = btn, Background = bg, Label = label };
        }

        private static RectTransform CreateHorizontalBar(string name, Transform parent, float height, float spacing)
        {
            var rect = Ne2WindowFactory.CreateRect(name, parent);
            var hLayout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            hLayout.spacing = spacing;
            hLayout.childControlWidth = true;
            hLayout.childForceExpandWidth = true;
            hLayout.childControlHeight = true;
            hLayout.childForceExpandHeight = true;
            var le = rect.gameObject.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            return rect;
        }

        private void OnEnable()
        {
            Ne2WindowFactory.FitWindowToCanvas(_rect, DesignWidth, DesignHeight, _frameMargin);
            Refresh();
        }

        internal void Refresh()
        {
            var mod = ModClass.I;
            var history = mod?.HistorySystem;
            if (mod == null || history == null || _window == null) return;

            _window.titleText.font = LocalizedTextManager.current_font;
            _window.titleText.text = Ne2WindowFactory.LocalizeOr("ne2.history.window_title", "Evolution Ledger");

            UpdateSysChip(-1, "ne2.history.filter_all");
            UpdateSysChip((int)NodeSystemKind.Civilization, "ne2.history.filter_civ");
            UpdateSysChip((int)NodeSystemKind.Development, "ne2.history.filter_dev");
            UpdateSysChip((int)NodeSystemKind.Management, "ne2.history.filter_mgt");
            UpdateSysChip((int)NodeSystemKind.Technology, "ne2.history.filter_tech");

            string activeTagId = null;
            string tagText = Ne2WindowFactory.LocalizeOr("ne2.history.tag_all", "Tag: All");
            if (_selectedTagIndex >= 0 && mod.NodeTags != null && _selectedTagIndex < mod.NodeTags.Count)
            {
                var tag = mod.NodeTags.List[_selectedTagIndex];
                activeTagId = tag.Id;
                tagText = $"{Ne2WindowFactory.LocalizeOr("ne2.history.tag_prefix", "Tag")}: {Ne2WindowFactory.LocalizeOr(tag.LocaleKey, tag.Id)}";
            }
            UpdateChipVisual(_tagCycleChip, tagText, activeTagId != null);

            string scopeText = Ne2WindowFactory.LocalizeOr(
                _filterSelectedEntityOnly ? "ne2.history.scope_selected" : "ne2.history.scope_world",
                _filterSelectedEntityOnly ? "Scope: Selected" : "Scope: World");
            UpdateChipVisual(_scopeToggleChip, scopeText, _filterSelectedEntityOnly);

            var entries = history.Entries;
            int shown = 0;
            int matchedTotal = 0;

            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var e = entries[i];
                if (!MatchesFilter(e, activeTagId)) continue;
                matchedTotal++;
                if (shown >= MaxDisplayRows) continue;

                while (_rowPool.Count <= shown)
                    _rowPool.Add(CreateRowVisual(_rowPool.Count));

                var visual = _rowPool[shown++];
                visual.Entry = e;
                visual.Root.SetActive(true);
                BindRowVisual(visual, e);
            }

            for (int i = shown; i < _rowPool.Count; i++)
                _rowPool[i].Root.SetActive(false);

            _visibleCount = shown;
            Ne2WindowFactory.BindStatRow(
                _summaryRow,
                Ne2WindowFactory.LocalizeOr("ne2.history.row_total", "Records"),
                $"{matchedTotal} / {entries.Count}");

            LayoutRebuilder.ForceRebuildLayoutImmediate(_window.transform_content);
        }

        private bool MatchesFilter(Ne2HistoryEntry entry, string activeTagId)
        {
            if (_selectedSystemFilter >= 0 && (int)entry.System != _selectedSystemFilter)
                return false;

            if (!string.IsNullOrEmpty(activeTagId))
            {
                bool hasTag = false;
                if (entry.Tags != null)
                {
                    for (int i = 0; i < entry.Tags.Length; i++)
                    {
                        if (entry.Tags[i] == activeTagId)
                        {
                            hasTag = true;
                            break;
                        }
                    }
                }
                if (!hasTag) return false;
            }

            if (_filterSelectedEntityOnly)
            {
                switch (entry.EntityType)
                {
                    case Ne2HistoryEntityType.Culture:
                        if (SelectedMetas.selected_culture == null || SelectedMetas.selected_culture.getID() != entry.EntityId) return false;
                        break;
                    case Ne2HistoryEntityType.Kingdom:
                        if (SelectedMetas.selected_kingdom == null || SelectedMetas.selected_kingdom.getID() != entry.EntityId) return false;
                        break;
                    case Ne2HistoryEntityType.City:
                        if (SelectedMetas.selected_city == null || SelectedMetas.selected_city.getID() != entry.EntityId) return false;
                        break;
                }
            }

            return true;
        }

        private LedgerRowVisual CreateRowVisual(int index)
        {
            var field = Ne2WindowFactory.CreateStatRow(_rowsHost, "LedgerRow_" + index);
            var visual = new LedgerRowVisual { Root = field.gameObject, Field = field };
            visual.Button = Ne2WindowFactory.MakeRowClickable(field, () => NavigateToEntity(visual.Entry));
            return visual;
        }

        private static void BindRowVisual(LedgerRowVisual visual, Ne2HistoryEntry entry)
        {
            Sprite icon = entry.SubCategory == "era"
                ? Ne2WindowFactory.LoadIconSprite("ui/Icons/iconFavoriteStar")
                : Ne2WindowFactory.ResolveNodeSprite(entry.System, entry.NodeId);
            Ne2WindowFactory.SetRowSprite(visual.Field, icon);

            string badge = entry.System switch
            {
                NodeSystemKind.Civilization => Ne2WindowFactory.LocalizeOr("ne2.history.badge_civ", "Civ"),
                NodeSystemKind.Development => Ne2WindowFactory.LocalizeOr("ne2.history.badge_dev", "Dev"),
                NodeSystemKind.Management => Ne2WindowFactory.LocalizeOr("ne2.history.badge_mgt", "Mgt"),
                _ => Ne2WindowFactory.LocalizeOr("ne2.history.badge_tech", "Tech")
            };
            string nodeTitle = !string.IsNullOrEmpty(entry.TitleKey)
                ? Ne2WindowFactory.LocalizeOr(entry.TitleKey, entry.NodeId)
                : entry.NodeId;
            string left = $"[{badge}] {Toolbox.coloredText(entry.EntityName, entry.ColorHex)} · {nodeTitle}";
            string right = $"Y{entry.Year} \u25B8";
            Ne2WindowFactory.BindStatRow(visual.Field, left, right);
        }

        private static void NavigateToEntity(Ne2HistoryEntry entry)
        {
            if (entry == null || entry.EntityId < 0L || ScrollWindow.isAnimationActive()) return;
            switch (entry.EntityType)
            {
                case Ne2HistoryEntityType.Culture:
                    var cul = World.world?.cultures?.get(entry.EntityId);
                    if (cul != null && !cul.isRekt())
                    {
                        SelectedMetas.selected_culture = cul;
                        ScrollWindow.showWindow("culture");
                    }
                    break;
                case Ne2HistoryEntityType.Kingdom:
                    var k = World.world?.kingdoms?.get(entry.EntityId);
                    if (k != null && !k.isRekt())
                    {
                        SelectedMetas.selected_kingdom = k;
                        ScrollWindow.showWindow("kingdom");
                    }
                    break;
                case Ne2HistoryEntityType.City:
                    var c = World.world?.cities?.get(entry.EntityId);
                    if (c != null && !c.isRekt())
                    {
                        SelectedMetas.selected_city = c;
                        ScrollWindow.showWindow("city");
                    }
                    break;
            }
        }

        private void UpdateSysChip(int filterId, string localeKey)
        {
            if (_sysChips.TryGetValue(filterId, out var chip))
                UpdateChipVisual(chip, Ne2WindowFactory.LocalizeOr(localeKey, localeKey), _selectedSystemFilter == filterId);
        }

        private static void UpdateChipVisual(FilterChipVisual chip, string text, bool active)
        {
            if (chip == null) return;
            chip.Label.font = LocalizedTextManager.current_font;
            chip.Label.text = text;
            chip.Background.color = active ? ActiveBg : InactiveBg;
            chip.Label.color = active ? ActiveText : InactiveText;
        }
    }
}
