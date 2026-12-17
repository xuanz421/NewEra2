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
    public sealed partial class Ne2HistoryLedgerWindow : MonoBehaviour
    {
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
        private int _nativeFontSize = 7;
        private Sprite _innerSlicedSprite;

        private readonly Dictionary<Ne2HistoryEntityType, FilterChipVisual> _categories = new Dictionary<Ne2HistoryEntityType, FilterChipVisual>();
        private RectTransform _categoryBar;
        private RectTransform _archiveBar;
        private FilterChipVisual _archiveAction;
        private FilterChipVisual _deleteArchive;
        private FilterChipVisual _cancelRemoval;
        private bool _confirmRemoval;
        private RectTransform _tagBar;
        private FilterChipVisual _tagCycleChip;
        private RectTransform _periodBar;
        private FilterChipVisual _olderPeriod;
        private FilterChipVisual _periodLabel;
        private FilterChipVisual _newerPeriod;
        private RectTransform _pageBar;
        private FilterChipVisual _previousPage;
        private FilterChipVisual _nextPage;
        private Text _pageLabel;
        private readonly List<Ne2HistoryEntry> _matches = new List<Ne2HistoryEntry>();
        private readonly List<long> _periods = new List<long>();
        private readonly HashSet<long> _periodSet = new HashSet<long>();
        private long? _period;
        private int _page;
        private float _returnPosition = 1f;
        private KeyValueField _summaryRow;
        private RectTransform _rowsHost;
        private readonly List<LedgerRowVisual> _rowPool = new List<LedgerRowVisual>(32);

        private bool _technologyOnly;
        private int _selectedTagIndex = -1;     // -1 = All, 0..16 = NodeTagLibrary index
        private Ne2HistoryEntityType _scope;
        private long _scopeId = -1L;
        private int _visibleCount;

        internal int VisibleEntryCount => _visibleCount;
#if NE2_TESTS
        internal bool ContainsEntry(Ne2HistoryEntry entry) => _rowPool.Exists(row => row.Root.activeSelf && row.Entry == entry);
#endif

        internal static void OpenWorld() => Open(Ne2HistoryEntityType.Kingdom, -1L, false);
        internal static void OpenTechnology() => Open(Ne2HistoryEntityType.City, -1L, true);

        internal static void OpenScope(Ne2HistoryEntityType scope, long id)
        {
            if (scope == Ne2HistoryEntityType.None || id < 0L) return;
            Open(scope, id, false);
        }

        private static void Open(Ne2HistoryEntityType scope, long id, bool technologyOnly)
        {
            if (Instance == null) Create();
            Instance.ResetSelection();
            Instance._scope = scope;
            Instance._scopeId = id;
            Instance._confirmRemoval = false;
            Instance._selectedTagIndex = -1;
            Instance._technologyOnly = technologyOnly;
            Instance._period = null;
            Instance._page = 0;
            Instance._returnPosition = 1f;
            bool wasActive = Instance.isActiveAndEnabled;
            ScrollWindow.showWindow(Ne2Const.HistoryLedgerWindowId);
            if (wasActive || !Instance.isActiveAndEnabled) Instance.Refresh();
            Instance._window.scrollRect.verticalNormalizedPosition = 1f;
        }

        private static void Create()
        {
            var window = Ne2WindowFactory.CreatePortraitWindow(Ne2Const.HistoryLedgerWindowId, "world_history", "iconBooks");

            var inst = window.gameObject.AddComponent<Ne2HistoryLedgerWindow>();
            Instance = inst;
            inst._window = window;

            var rowSample = Ne2WindowFactory.GetStatRowPrefab();
            if (rowSample?.name_text != null) inst._nativeFontSize = rowSample.name_text.fontSize;
            inst._innerSlicedSprite = SpriteTextureLoader.getSprite("ui/special/windowInnerSliced");

            inst.BuildLayout(window);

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

            _categoryBar = CreateHorizontalBar("HistoryCategories", content, 18f, 3f);
            AddCategory(Ne2HistoryEntityType.Kingdom);
            AddCategory(Ne2HistoryEntityType.City);
            AddCategory(Ne2HistoryEntityType.Culture);
            AddCategory(Ne2HistoryEntityType.Clan);
            _archiveBar = CreateHorizontalBar("ArchiveBar", content, 18f, 3f);
            _archiveAction = CreateChip("ArchiveAction", _archiveBar, ToggleArchive);
            _archiveAction.Button.GetComponent<LayoutElement>().flexibleWidth = 3f;
            _deleteArchive = CreateChip("DeleteArchive", _archiveBar, DeleteArchive);
            _cancelRemoval = CreateChip("CancelRemoval", _archiveBar, () =>
            {
                _confirmRemoval = false;
                Refresh();
            });
            _periodBar = CreateHorizontalBar("PeriodBar", content, 18f, 3f);
            _olderPeriod = CreateChip("OlderPeriod", _periodBar, () => MovePeriod(-1));
            _periodLabel = CreateChip("AllPeriods", _periodBar, () => SetPeriod(null));
            _periodLabel.Button.GetComponent<LayoutElement>().flexibleWidth = 2f;
            _newerPeriod = CreateChip("NewerPeriod", _periodBar, () => MovePeriod(1));
            _tagBar = CreateHorizontalBar("TagBar", content, 16f, 4f);
            _tagCycleChip = CreateChip("TagFilterChip", _tagBar, () =>
            {
                var tags = ModClass.I?.NodeTags;
                int count = tags != null ? tags.Count : 0;
                _selectedTagIndex = count > 0 ? (_selectedTagIndex + 1 >= count ? -1 : _selectedTagIndex + 1) : -1;
                SetPeriod(null);
            });

            BuildExportBar(content);
            _summaryRow = Ne2WindowFactory.CreateStatRow(content, "LedgerSummaryRow");
            Ne2WindowFactory.CreateDivider(content, "LedgerDivider");

            _rowsHost = Ne2WindowFactory.CreateRect("LedgerRowsHost", content);
            var rowsLayout = _rowsHost.gameObject.AddComponent<VerticalLayoutGroup>();
            rowsLayout.spacing = 2f;
            rowsLayout.childControlWidth = true;
            rowsLayout.childForceExpandWidth = true;
            rowsLayout.childControlHeight = true;
            rowsLayout.childForceExpandHeight = false;
            _pageBar = CreateHorizontalBar("PageBar", content, 19f, 3f);
            _previousPage = CreateChip("PreviousPage", _pageBar, () => SetPage(_page - 1));
            _pageLabel = Ne2WindowFactory.CreateText("PageNumber", _pageBar, _nativeFontSize, Color.white, TextAnchor.MiddleCenter);
            _pageLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            _nextPage = CreateChip("NextPage", _pageBar, () => SetPage(_page + 1));
        }

        private void ToggleArchive()
        {
            var history = ModClass.I.HistorySystem;
            var archive = history.Archive;
            if (archive == null || _scopeId < 0) return;
            var subject = archive.Find(_scope, _scopeId);
            if (subject == null) archive.Add(_scope, _scopeId, history.Entries);
            else archive.ToggleTracking(subject, history.Entries);
            _confirmRemoval = false;
            Refresh();
        }

        private void DeleteArchive()
        {
            var archive = ModClass.I.HistorySystem.Archive;
            if (archive?.Find(_scope, _scopeId)?.PausedAt is not > 0) return;
            if (_confirmRemoval) archive.DeleteArchive(_scope, _scopeId);
            _confirmRemoval = !_confirmRemoval;
            Refresh();
        }

        private void AddCategory(Ne2HistoryEntityType category)
        {
            _categories[category] = CreateChip("History_" + category, _categoryBar, () =>
            {
                _scope = category;
                _selectedTagIndex = -1;
                SetPeriod(null);
            });
        }

        private void MovePeriod(int direction)
        {
            int index = _period.HasValue ? _periods.IndexOf(_period.Value) + direction : _periods.Count - 1;
            if (index >= 0 && index < _periods.Count) SetPeriod(_periods[index]);
        }

        private void SetPeriod(long? period)
        {
            ResetSelection();
            _period = period;
            SetPage(0);
        }

        private void SetPage(int page)
        {
            _page = page;
            _returnPosition = 1f;
            if (_selecting) ShowPage();
            else Refresh();
            _window.scrollRect.StopMovement();
            _window.scrollRect.verticalNormalizedPosition = 1f;
        }

        private static long Decade(int year) => (long)Math.Floor(year / 10d) * 10L;

        private void UpdatePeriodBar()
        {
            _periods.Sort();
            if (_period.HasValue && !_periodSet.Contains(_period.Value)) _period = null;
            _periodBar.gameObject.SetActive(_periods.Count > 1 || _period.HasValue);
            int index = _period.HasValue ? _periods.IndexOf(_period.Value) : _periods.Count;
            UpdateChipVisual(_olderPeriod, Ne2WindowFactory.Localize(_period.HasValue ? "ne2.history.older" : "ne2.history.latest"), false);
            UpdateChipVisual(_newerPeriod, Ne2WindowFactory.Localize("ne2.history.newer"), false);
            _olderPeriod.Button.interactable = index > 0;
            _newerPeriod.Button.interactable = index < _periods.Count - 1;
            _newerPeriod.Label.color = _newerPeriod.Button.interactable ? InactiveText : Ne2WindowFactory.MutedColor;
            _olderPeriod.Label.color = _olderPeriod.Button.interactable ? InactiveText : Ne2WindowFactory.MutedColor;
            string all = Ne2WindowFactory.Localize("ne2.history.all_years");
            UpdateChipVisual(_periodLabel, _period.HasValue ? $"Y{_period.Value}–{_period.Value + 9} · {all}" : all, _period.HasValue);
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
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 5;
            label.resizeTextMaxSize = label.fontSize;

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
            Ne2WindowFactory.FitPortrait((RectTransform)transform);
            Refresh();
            _window.scrollRect.verticalNormalizedPosition = _returnPosition;
        }

        internal void Refresh()
        {
            var mod = ModClass.I;
            var history = mod?.HistorySystem;
            if (mod == null || history == null || _window == null) return;

            _window.titleText.font = LocalizedTextManager.current_font;
            bool world = _scopeId < 0L && !_technologyOnly;
            var archive = history.Archive;
            var subject = _scopeId >= 0 ? archive?.Find(_scope, _scopeId) : null;
            _archiveBar.gameObject.SetActive(_scopeId >= 0);
            if (_scopeId >= 0)
            {
                string live = HistoryArchive.LiveName(_scope, _scopeId);
                bool paused = subject != null && subject.PausedAt > 0;
                if (!paused) _confirmRemoval = false;
                string action = archive == null ? "ne2.archive.unavailable" : subject == null ? "ne2.archive.add"
                    : paused ? "ne2.archive.resume" : "ne2.archive.remove";
                _archiveAction.Button.gameObject.SetActive(!_confirmRemoval);
                _deleteArchive.Button.gameObject.SetActive(paused);
                _deleteArchive.Button.GetComponent<LayoutElement>().flexibleWidth = _confirmRemoval ? 3f : 2f;
                UpdateChipVisual(_deleteArchive, Ne2WindowFactory.Localize(_confirmRemoval ? "ne2.archive.confirm" : "ne2.archive.delete"), _confirmRemoval);
                _archiveAction.Button.interactable = archive != null && (subject != null || !string.IsNullOrEmpty(live));
                UpdateChipVisual(_archiveAction, Ne2WindowFactory.Localize(action), subject != null && !paused);
                _cancelRemoval.Button.gameObject.SetActive(_confirmRemoval);
                UpdateChipVisual(_cancelRemoval, Ne2WindowFactory.Localize("ne2.archive.cancel"), false);
            }
            _categoryBar.gameObject.SetActive(world);
            _tagBar.gameObject.SetActive(_technologyOnly || _scope == Ne2HistoryEntityType.Culture);
            foreach (var category in _categories)
                UpdateChipVisual(category.Value, Ne2WindowFactory.Localize("ne2.history.category." + category.Key), category.Key == _scope);
            string titleKey = _scope switch
            {
                Ne2HistoryEntityType.Kingdom => "ne2.admin.sub_history",
                Ne2HistoryEntityType.City => "ne2.history.city",
                Ne2HistoryEntityType.Culture => "ne2.history.culture",
                Ne2HistoryEntityType.Clan => "ne2.clan.history",
                Ne2HistoryEntityType.Actor => "ne2.history.actor",
                _ => "ne2_world_records"
            };
            _window.titleText.text = Ne2WindowFactory.Localize(world ? "ne2_world_records" : _technologyOnly ? "ne2_technology_records" : titleKey);

            string activeTagId = null;
            string tagText = Ne2WindowFactory.LocalizeOr("ne2.history.tag_all", "Tag: All");
            if (_selectedTagIndex >= 0 && mod.NodeTags != null && _selectedTagIndex < mod.NodeTags.Count)
            {
                var tag = mod.NodeTags.List[_selectedTagIndex];
                activeTagId = tag.Id;
                tagText = $"{Ne2WindowFactory.LocalizeOr("ne2.history.tag_prefix", "Tag")}: {Ne2WindowFactory.LocalizeOr(tag.LocaleKey, tag.Id)}";
            }
            UpdateChipVisual(_tagCycleChip, tagText, activeTagId != null);

            if (_selecting) ResetSelection();
            var entries = history.Entries;
            _matches.Clear();
            _periods.Clear();
            _periodSet.Clear();
            void Collect(IReadOnlyList<Ne2HistoryEntry> source)
            {
                for (int index = source.Count - 1; index >= 0; index--)
                {
                    var entry = source[index];
                    if (!MatchesFilter(entry, activeTagId)) continue;
                    _matches.Add(entry);
                    long period = Decade(entry.Year);
                    if (_periodSet.Add(period)) _periods.Add(period);
                }
            }
            Collect(entries);
            if (archive != null) Collect(archive.Retained);
            UpdatePeriodBar();
            if (_period.HasValue) _matches.RemoveAll(entry => Decade(entry.Year) != _period.Value);
            ShowPage();
        }

        private void ShowPage()
        {
            var subject = _scopeId >= 0 ? ModClass.I.HistorySystem.Archive?.Find(_scope, _scopeId) : null;
            UpdateExportBar();
            int matchedTotal = _matches.Count;
            int pages = Mathf.Max(1, (matchedTotal + MaxDisplayRows - 1) / MaxDisplayRows);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            _pageBar.gameObject.SetActive(pages > 1);
            _pageLabel.font = LocalizedTextManager.current_font;
            _pageLabel.text = $"{_page + 1} / {pages}";
            UpdateChipVisual(_previousPage, Ne2WindowFactory.Localize("ne2.history.previous"), false);
            UpdateChipVisual(_nextPage, Ne2WindowFactory.Localize("ne2.history.next"), false);
            _previousPage.Button.interactable = _page > 0;
            _nextPage.Button.interactable = _page + 1 < pages;
            int start = _page * MaxDisplayRows;
            int shown = 0;
            while (shown < MaxDisplayRows && start + shown < matchedTotal)
            {
                var e = _matches[start + shown];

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
                subject?.Name ?? Ne2WindowFactory.LocalizeOr("ne2.history.row_total", "Records"),
                pages == 1 ? shown.ToString() : $"{start + 1}–{start + shown} / {matchedTotal}");

            LayoutRebuilder.ForceRebuildLayoutImmediate(_window.transform_content);
        }

        private bool MatchesFilter(Ne2HistoryEntry entry, string activeTagId)
        {
            if (_technologyOnly && entry.System != NodeSystemKind.Technology) return false;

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

            if (_scopeId < 0L) return entry.EntityType == _scope;
            return HistoryArchive.Matches(entry, _scope, _scopeId);
        }

        private LedgerRowVisual CreateRowVisual(int index)
        {
            var field = Ne2WindowFactory.CreateStatRow(_rowsHost, "LedgerRow_" + index);
            Ne2WindowFactory.WrapStatRow(field);
            var visual = new LedgerRowVisual { Root = field.gameObject, Field = field };
            visual.Button = Ne2WindowFactory.MakeRowClickable(field, () =>
            {
                if (_selecting)
                {
                    if (_exporting || visual.Entry == null) return;
                    if (!_selected.Add(visual.Entry)) _selected.Remove(visual.Entry);
                    BindRowVisual(visual, visual.Entry);
                    UpdateExportBar();
                    return;
                }
                _returnPosition = _window.scrollRect.verticalNormalizedPosition;
                NavigateToEntity(visual.Entry);
            });
            return visual;
        }

        private void BindRowVisual(LedgerRowVisual visual, Ne2HistoryEntry entry)
        {
            Sprite icon;
            if (entry.ClanEvent != null) icon = Ne2WindowFactory.LoadIconSprite("ui/Icons/iconClan");
            else if (entry.Diplomacy != null || entry.Territory != null) icon = Ne2WindowFactory.LoadIconSprite("ui/Icons/iconCrown");
            else if (entry.Office != null) icon = Ne2WindowFactory.LoadIconSprite("ui/Icons/iconHumans");
            else if (entry.SubCategory == "era") icon = Ne2WindowFactory.LoadIconSprite("ui/Icons/iconFavoriteStar");
            else icon = Ne2WindowFactory.ResolveNodeSprite(entry.System, entry.NodeId);
            Ne2WindowFactory.SetRowSprite(visual.Field, icon);
            var (label, date) = Describe(entry, true);
            if (_selecting) label = (_selected.Contains(entry) ? "[+] " : "[  ] ") + label;
            else if (entry.ClanEvent == null) date += " ▸";
            Ne2WindowFactory.BindStatRow(visual.Field, label, date);
        }

        internal static (string Label, string Date) Describe(Ne2HistoryEntry entry, bool colored)
        {
            string date = $"Y{entry.Year}";
            string subject = colored ? Toolbox.coloredText(entry.EntityName, entry.ColorHex) : entry.EntityName;
            if (entry.SubCategory is "kingdom_created" or "kingdom_ended" or "city_created" or "city_ended")
                return ($"{subject} · {Ne2WindowFactory.Localize(entry.TitleKey)}", date);
            if (entry.ClanEvent != null)
            {
                var milestone = entry.ClanEvent;
                string label = $"{entry.EntityName} · {Ne2WindowFactory.Localize(entry.TitleKey)}";
                if (milestone.ActorId >= 0)
                {
                    label += " · ";
                    if (milestone.PreviousChiefId >= 0) label += milestone.PreviousChiefName + " → ";
                    label += milestone.ActorName;
                }
                return (label, date);
            }
            if (entry.Diplomacy != null)
            {
                var diplomacy = entry.Diplomacy;
                var parties = diplomacy.KingdomNames;
                int split = diplomacy.AttackerCount;
                string names = split > 0 && split < parties.Length
                    ? string.Join(", ", parties, 0, split) + " / " + string.Join(", ", parties, split, parties.Length - split)
                    : string.Join(", ", parties);
                return ($"{Ne2WindowFactory.Localize(entry.TitleKey)} · {names}", date);
            }
            if (entry.Territory != null)
            {
                var change = entry.Territory;
                return ($"{subject} · {Ne2WindowFactory.Localize(entry.TitleKey)} · {change.FromName} → {change.ToName}", date);
            }
            if (entry.Office != null)
            {
                var office = entry.Office;
                string role = Ne2WindowFactory.Localize(entry.TitleKey);
                string label = $"{subject} · {role} · {office.ActorName}";
                if (!string.IsNullOrEmpty(office.RecommenderName))
                    label += " · " + Ne2WindowFactory.Localize("ne2.history.recommended_by") + " " + office.RecommenderName;
                if (office.FoundedClan)
                {
                    label += " · " + Ne2WindowFactory.Localize("ne2.history.founded_clan") + " " + office.ClanName;
                    if (entry.SubCategory == "clan_founded") return (label, date);
                    if (office.ClanFoundedYear.HasValue) label += $" Y{office.ClanFoundedYear.Value}";
                }
                string end = office.EndYear?.ToString() ?? Ne2WindowFactory.Localize("ne2.history.in_office");
                return (label, $"{date}–{end}");
            }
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
            string left = $"[{badge}] {subject} · {nodeTitle}";
            if (entry.System == NodeSystemKind.Management && !string.IsNullOrEmpty(entry.DetailText))
            {
                left += " · " + Ne2WindowFactory.Localize("ne2.history." + entry.DetailText);
                if (!string.IsNullOrEmpty(entry.DecisionMakerName)) left += " " + entry.DecisionMakerName;
            }
            if (entry.System == NodeSystemKind.Technology && !string.IsNullOrEmpty(entry.DetailText))
            {
                left += " · " + entry.DetailText;
                if (entry.Eureka) left += " · " + Ne2WindowFactory.LocalizeOr("ne2.city_technology.eureka", "Eureka");
            }
            return (left, date);
        }

        private static void NavigateToEntity(Ne2HistoryEntry entry)
        {
            if (entry == null || entry.EntityId < 0L || ScrollWindow.isAnimationActive()) return;
            long actorId = entry.Office?.ActorId ?? (entry.DecisionMakerId >= 0 ? entry.DecisionMakerId : entry.ResearcherId);
            var actor = actorId >= 0 ? World.world?.units?.get(actorId) : null;
            if (actor != null && !actor.isRekt() && actor.isAlive())
            {
                SelectedUnit.select(actor);
                ScrollWindow.showWindow("unit");
                return;
            }
            switch (entry.EntityType)
            {
                case Ne2HistoryEntityType.Clan:
                    var clan = World.world?.clans?.get(entry.EntityId);
                    if (clan != null && !clan.isRekt())
                    {
                        SelectedMetas.selected_clan = clan;
                        ScrollWindow.showWindow("clan");
                    }
                    break;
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
