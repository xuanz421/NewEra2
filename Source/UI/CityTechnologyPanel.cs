using System.Collections.Generic;
using System.Linq;
using System.Text;
using HarmonyLib;
using NeoModLoader.General;
using NewEra2.CityResearch;
using NewEra2.History;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Native WorldBox-styled City Technology tab:
    /// - Annual research experience row with icon;
    /// - Compact active research project slot(s) with tech icon + native progress bar;
    /// - 24x24 pixel icon wall of mastered technologies (warm gold frame = Local practice,
    ///   silver-blue frame with mini book badge = Kingdom spread) with native WorldBox tooltips.
    /// </summary>
    public sealed class CityTechnologyPanel : MonoBehaviour
    {
        internal const string TabName = "Technology";
        private const string ContentName = "NewEra2CityTechnology";
        private const string TechTooltipId = "ne2_city_tech";
        private static readonly string EmptyValue = "\u2014";
        private static readonly Color PositiveColor = new Color(0.66f, 0.93f, 0.55f, 1f);
        private static bool _tooltipRegistered;
        private static City _tooltipCity;

        private sealed class TechIconSlotVisual
        {
            public string TechId;
            public bool IsLocal;
            public bool IsScattered;
            public GameObject Root;
            public Image Plate;
            public Outline Outline;
            public Image Icon;
            public GameObject SpreadBadge;
        }

        private readonly List<ProjectRow> _projectRows = new List<ProjectRow>();
        private int _openSlot = -1;
        private readonly List<string> _foundationTopics = new List<string>();
        private string _foundationId;
        private RectTransform _foundationPanel;
        private Ne2StoneBanner _foundationBanner;
        private Text _foundationName;
        private Text _foundationValue;
        private Text _foundationToggle;
        private RectTransform _foundationControls;
        private Text _foundationReset;
        private Text _foundationInfo;
        private Text _foundationLimits;
        private readonly List<TechIconSlotVisual> _techSlots = new List<TechIconSlotVisual>();
        private CityWindow _owner;
        private LayoutElement _size;
        private Sprite _innerSlicedSprite;
        private int _nativeFontSize = 7;
        private KeyValueField _annualExperience;
        private Ne2StoneBanner _projectsBanner;
        private RectTransform _projects;
        private Text _improvements;
        private Text _historyLabel;
        private Ne2StoneBanner _technologiesBanner;
        private GameObject _technologiesBox;
        private RectTransform _technologiesGrid;
        private Text _technologiesEmpty;
        private float _refreshAt;
        private long _lastCityId = -1L;
        private int _lastWorldYear = int.MinValue;
        private int _lastResearchYear = int.MinValue;
        private int _lastBookRevision = -1;
        private float _lastAnnualExp = -1f;

        internal int RenderedTechIconCount { get; private set; }

        internal static CityTechnologyPanel Find(ScrollWindow window)
        {
            return window?.transform_content?.Find(ContentName)?.GetComponent<CityTechnologyPanel>();
        }

        internal static void Ensure(CityWindow owner)
        {
            var window = owner.scroll_window;
            var tab = window?.tabs?._tabs.Find(item => item != null && item.name == TabName);
            if (tab == null) return;

            Ne2WindowFactory.SetTabIcon(tab, "ui/Icons/iconKnowledge");
            Ne2WindowFactory.SetTabTooltip(tab, "ne2.city_technology.tab_name", "ne2.city_technology.tab_desc");

            var panel = Find(window);
            if (panel == null)
            {
                int index = tab.tab_elements.FindIndex(item => item != null && item.name == "content_technology");
                if (index < 0) return;

                EnsureTechTooltipRegistered();

                var placeholder = tab.tab_elements[index];
                var root = CreateList(ContentName, window.transform_content, new RectOffset(7, 7, 4, 10), 8f);
                root.gameObject.SetActive(false);
                root.SetSiblingIndex(placeholder.GetSiblingIndex());
                panel = root.gameObject.AddComponent<CityTechnologyPanel>();
                panel._owner = owner;
                panel._innerSlicedSprite = SpriteTextureLoader.getSprite("ui/special/windowInnerSliced");
                var rowSample = Ne2WindowFactory.GetStatRowPrefab();
                if (rowSample?.name_text != null) panel._nativeFontSize = rowSample.name_text.fontSize;
                panel.Build(root);

                tab.tab_elements[index] = root;
                bool visible = placeholder.gameObject.activeSelf;
                placeholder.gameObject.SetActive(false);
                window.tabs.refillTabsWithContent();
                root.gameObject.SetActive(visible);
                return;
            }

            if (panel.isActiveAndEnabled) panel.Refresh();
        }

        private void Build(RectTransform root)
        {
            _size = root.gameObject.AddComponent<LayoutElement>();
            SyncWidth(root);

            var research = CreateList("Research", root, new RectOffset(), 2f);
            _projectsBanner = Ne2WindowFactory.CreateStoneBanner(research, "ResearchBanner", _nativeFontSize, "ui/Icons/iconKnowledge");
            _projectsBanner.RightText.color = Color.white;
            _annualExperience = Ne2WindowFactory.CreateStatRow(research, "AnnualExperience");
            _annualExperience.background.enabled = false;
            _projects = CreateList("ResearchProjects", research, new RectOffset(), 2f);
            _improvements = Ne2WindowFactory.CreateText("Improvements", research, Mathf.Max(5, _nativeFontSize - 1), Color.white, TextAnchor.MiddleLeft);

            _foundationPanel = CreateList("Foundation", root, new RectOffset(), 2f);
            _foundationBanner = Ne2WindowFactory.CreateStoneBanner(_foundationPanel, "FoundationBanner", _nativeFontSize, "ui/Icons/iconAnvil");
            _foundationToggle = AddButton(_foundationBanner.Root.transform, "Edit", 40f, () =>
            {
                SetFoundationEditor(!_foundationControls.gameObject.activeSelf);
                RebuildLayout();
                if (_foundationControls.gameObject.activeSelf) RevealSection(_foundationPanel);
            });
            _foundationToggle.transform.parent.GetComponent<LayoutElement>().minHeight = 16f;
            var selector = CreateRow("Selector", _foundationPanel, 18f);
            AddButton(selector, "<", 18f, () => CycleFoundation(-1));
            _foundationName = Ne2WindowFactory.CreateText("Technology", selector, _nativeFontSize, Color.white, TextAnchor.MiddleLeft);
            _foundationName.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            _foundationName.resizeTextForBestFit = true;
            _foundationName.resizeTextMinSize = 5;
            _foundationName.resizeTextMaxSize = _nativeFontSize;
            _foundationValue = Ne2WindowFactory.CreateText("Strength", selector, _nativeFontSize, Color.white, TextAnchor.MiddleRight);
            _foundationValue.horizontalOverflow = HorizontalWrapMode.Overflow;
            AddButton(selector, ">", 18f, () => CycleFoundation(1));
            _foundationControls = CreateRow("Controls", _foundationPanel, 18f);
            _foundationControls.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = true;
            AddButton(_foundationControls, "-10", 36f, () => AdjustFoundation(-10));
            AddButton(_foundationControls, "+10", 36f, () => AdjustFoundation(10));
            _foundationReset = AddButton(_foundationControls, "Reset", 52f, () => AdjustFoundation(0));
            _foundationInfo = Ne2WindowFactory.CreateText("Practice", _foundationPanel, Mathf.Max(5, _nativeFontSize - 1), Ne2WindowFactory.MutedColor, TextAnchor.MiddleCenter);
            _foundationLimits = Ne2WindowFactory.CreateText("Thresholds", _foundationPanel, Mathf.Max(5, _nativeFontSize - 1), Ne2WindowFactory.MutedColor, TextAnchor.MiddleCenter);
            _foundationInfo.gameObject.AddComponent<LayoutElement>().minHeight = 12f;
            _foundationLimits.gameObject.AddComponent<LayoutElement>().minHeight = 12f;
            SetFoundationEditor(false);

            var knowledge = CreateList("Knowledge", root, new RectOffset(), 2f);
            _technologiesBanner = Ne2WindowFactory.CreateStoneBanner(knowledge, "TechnologiesBanner", _nativeFontSize, "ui/Icons/iconAnvil");

            var gridBox = new GameObject("KnownTechnologiesBox", typeof(RectTransform), typeof(Image), typeof(GridLayoutGroup));
            gridBox.transform.SetParent(knowledge, false);
            var bg = gridBox.GetComponent<Image>();
            bg.sprite = _innerSlicedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, 0.46f);
            bg.raycastTarget = false;

            var grid = gridBox.GetComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(24f, 24f);
            grid.spacing = new Vector2(3f, 3f);
            grid.padding = new RectOffset(5, 5, 5, 5);
            grid.childAlignment = TextAnchor.UpperLeft;

            _technologiesBox = gridBox;
            _technologiesGrid = (RectTransform)gridBox.transform;

            _technologiesEmpty = Ne2WindowFactory.CreateText("KnownEmpty", knowledge, Mathf.Max(6, _nativeFontSize - 1), Ne2WindowFactory.MutedColor, TextAnchor.MiddleCenter);
            var emptyLe = _technologiesEmpty.gameObject.AddComponent<LayoutElement>();
            emptyLe.minHeight = 14f;
            emptyLe.preferredHeight = 14f;
            _technologiesEmpty.gameObject.SetActive(false);
            _historyLabel = Ne2WindowFactory.CreateSortActionButton(root, "OpenCityHistoryBtn",
                Ne2WindowFactory.Localize("ne2.history.city"), _size.preferredWidth - 12f,
                () => Ne2HistoryLedgerWindow.OpenScope(Ne2HistoryEntityType.City, _owner.meta_object?.getID() ?? -1L), _nativeFontSize).Text;
        }

        private Text AddButton(Transform parent, string label, float width, UnityEngine.Events.UnityAction click)
        {
            var image = Ne2WindowFactory.CreateImage(label, parent);
            image.raycastTarget = true;
            image.gameObject.AddComponent<LayoutElement>().preferredWidth = width;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = new Color(0.16f, 0.18f, 0.15f, 1f);
            colors.highlightedColor = new Color(0.32f, 0.36f, 0.28f, 1f);
            colors.pressedColor = new Color(0.39f, 0.33f, 0.19f, 1f);
            colors.selectedColor = colors.normalColor;
            colors.disabledColor = Ne2WindowFactory.DividerColor;
            button.colors = colors;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(click);
            var text = Ne2WindowFactory.CreateText("Label", image.transform, _nativeFontSize, Color.white, TextAnchor.MiddleCenter);
            Ne2WindowFactory.Stretch(text.rectTransform, Vector2.zero, Vector2.zero);
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 5;
            text.resizeTextMaxSize = _nativeFontSize;
            text.text = label;
            return text;
        }

        private void SetFoundationEditor(bool visible)
        {
            _foundationControls.gameObject.SetActive(visible);
            _foundationLimits.gameObject.SetActive(visible);
            _foundationToggle.font = LocalizedTextManager.current_font;
            _foundationToggle.text = visible ? L("close_picker", "Close") : L("foundation_edit", "Adjust");
        }

        private void BindFoundations(City city)
        {
            _foundationTopics.Clear();
            var system = ModClass.I.CityTechnologySystem;
            var state = system.GetState(city);
            if (state != null)
            {
                foreach (var tech in ModClass.I.CityTechnologies.Technologies)
                {
                    if (tech.IsLegacyOnly || tech.DecayYears == 0) continue;
                    if (state.Learned.ContainsKey(tech.Id) || state.Foundations.ContainsKey(tech.Id)
                        || state.Accumulation.ContainsKey(tech.Id) || system.IsEligible(city, state, tech, _lastWorldYear))
                        _foundationTopics.Add(tech.Id);
                }
            }
            _foundationPanel.gameObject.SetActive(_foundationTopics.Count > 0);
            if (_foundationTopics.Count == 0) return;
            if (!_foundationTopics.Contains(_foundationId))
            {
                _foundationId = _foundationTopics[0];
                SetFoundationEditor(false);
            }
            _foundationBanner.Set(L("foundation", "Foundation"), "", "ui/Icons/iconAnvil");
            _foundationReset.font = _foundationLimits.font = LocalizedTextManager.current_font;
            _foundationReset.text = L("foundation_reset", "Reset");
            _foundationLimits.text = L("foundation_limits", "Forget below 20 · Loss below 40 · Boost at 70");
            CycleFoundation(0);
        }

        private void CycleFoundation(int direction)
        {
            if (_foundationTopics.Count == 0 || _owner.meta_object != _lastCity) return;
            int index = (_foundationTopics.IndexOf(_foundationId) + direction + _foundationTopics.Count) % _foundationTopics.Count;
            _foundationId = _foundationTopics[index];
            var state = ModClass.I.CityTechnologySystem.GetState(_lastCity);
            if (state == null) return;
            state.Foundations.TryGetValue(_foundationId, out var foundation);
            float strength = foundation?.Strength ?? TechnologyFoundation.DefaultStrength;
            SetFoundationEditor(direction == 0 && _foundationControls.gameObject.activeSelf);
            _foundationName.font = _foundationValue.font = _foundationInfo.font = LocalizedTextManager.current_font;
            _foundationName.text = TechnologyName(_foundationId);
            _foundationValue.text = $"{strength:0.#}/100";
            _foundationValue.color = strength < CityTechnologySystem.LossThreshold ? Ne2WindowFactory.AlertColor
                : strength >= CityTechnologySystem.GrowthThreshold ? PositiveColor : Color.white;
            bool pending = foundation?.Practiced == true || foundation?.RelatedActivity == true;
            var source = pending ? foundation.PendingSource : foundation?.LastSource ?? PracticeSource.None;
            bool activity = pending ? !foundation.Practiced : foundation != null && foundation.LastActivity > foundation.LastPractice;
            string key = activity ? "activity" : source.ToString().ToLowerInvariant();
            string description = L("foundation_" + key, key);
            if (pending) description += " · " + L("foundation_pending", "Pending");
            else if (foundation != null && (activity || source != PracticeSource.None))
                description += $" · Y{(activity ? foundation.LastActivity : foundation.LastPractice)}";
            float change = foundation?.LastChange ?? 0f;
            _foundationInfo.text = change == 0f ? description : $"{description} · {change:+0.#;-0.#}";
        }

        private void AdjustFoundation(int delta)
        {
            if (_owner.meta_object != _lastCity || _foundationId == null) return;
            var research = ModClass.I.CityTechnologySystem;
            var state = research.GetState(_lastCity);
            if (state == null) return;
            state.Foundations.TryGetValue(_foundationId, out var current);
            float value = delta == 0 ? TechnologyFoundation.DefaultStrength : (current?.Strength ?? TechnologyFoundation.DefaultStrength) + delta;
            if (!research.SetFoundation(_lastCity, _foundationId, value)) return;
            _bound = false;
            Refresh();
        }

        private void SyncWidth(RectTransform root)
        {
            var window = _owner.scroll_window;
            float width = window.transform_viewport.rect.width;
            if (width <= 1f) width = window._bg_rect.rect.width;
            float contentWidth = width > 120f ? Mathf.Max(160f, width - 14f) : 202f;
            root.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, contentWidth);
            _size.minWidth = _size.preferredWidth = contentWidth;
            _size.flexibleWidth = 0f;
        }

        private City _lastCity;
        private CityResearchOverview _lastOverview;
        private string _lastLanguage;
        private Font _lastFont;
        private bool _bound;

        private void OnEnable()
        {
            _openSlot = -1;
            SetFoundationEditor(false);
            _bound = false;
            Refresh();
        }

        private void ShowTopics(int index)
        {
            int focus = index >= 0 ? index : _openSlot;
            _openSlot = index;
            SetFoundationEditor(false);
            _bound = false;
            Refresh();
            if (focus >= 0 && focus < _projectRows.Count && _projectRows[focus].Root.activeInHierarchy)
                RevealSection((RectTransform)_projectRows[focus].Root.transform);
        }

        private void RevealSection(RectTransform section)
        {
            var window = _owner.scroll_window;
            var scroll = window.scrollRect;
            var viewport = window.transform_viewport;
            scroll.StopMovement();
            float range = scroll.content.rect.height - viewport.rect.height;
            if (range <= 0f) return;
            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(viewport, section);
            float top = viewport.rect.yMax - 4f;
            float bottom = viewport.rect.yMin + 4f;
            float shift = bounds.max.y > top || bounds.size.y > top - bottom
                ? top - bounds.max.y : Mathf.Max(0f, bottom - bounds.min.y);
            scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition - shift / range);
        }

        private static bool SameOverview(CityResearchOverview a, CityResearchOverview b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.AnnualExperience != b.AnnualExperience ||
                a.Projects.Count != b.Projects.Count || a.Technologies.Count != b.Technologies.Count) return false;
            for (int i = 0; i < a.Projects.Count; i++)
            {
                var x = a.Projects[i]; var y = b.Projects[i];
                if (x.TechnologyId != y.TechnologyId || x.Experience != y.Experience || x.RequiredExperience != y.RequiredExperience
                    || x.Breakthrough != y.Breakthrough || x.Locked != y.Locked || x.Paused != y.Paused
                    || x.Researcher != y.Researcher || x.EurekaChance != y.EurekaChance
                    || x.ReferenceActive != y.ReferenceActive || x.RemainingYears != y.RemainingYears
                    || !x.SupportingTechnologies.SequenceEqual(y.SupportingTechnologies)) return false;
            }
            for (int i = 0; i < a.Technologies.Count; i++)
            {
                var x = a.Technologies[i]; var y = b.Technologies[i];
                if (x.TechnologyId != y.TechnologyId || x.IsLocal != y.IsLocal || x.IsScattered != y.IsScattered) return false;
            }
            return true;
        }

        private void Update()
        {
            if (Time.unscaledTime < _refreshAt) return;
            _refreshAt = Time.unscaledTime + 0.5f;

            var city = _owner != null ? _owner.meta_object : null;
            long cityId = city != null && !city.isRekt() ? city.getID() : -1L;
            int worldYear = World.world?.map_stats != null ? Date.getCurrentYear() : int.MinValue;
            string lang = LocalizedTextManager.current_language?.id;
            var state = cityId >= 0 ? ModClass.I?.CityTechnologySystem?.GetState(city) : null;
            float annualExp = state != null ? state.AnnualExperience : -1f;

            if (_bound
                && cityId == _lastCityId
                && worldYear == _lastWorldYear
                && _lastResearchYear == (state?.LastYear ?? int.MinValue)
                && _lastBookRevision == (ModClass.I?.CityBooks?.GetRevision(city) ?? -1)
                && string.Equals(lang, _lastLanguage, System.StringComparison.Ordinal)
                && Mathf.Abs(annualExp - _lastAnnualExp) < 0.001f)
            {
                return;
            }

            Refresh();
        }

        internal void Refresh()
        {
            _refreshAt = Time.unscaledTime + 0.5f;
            var rootRect = (RectTransform)transform;
            SyncWidth(rootRect);

            var city = _owner.meta_object;
            int researchYear = ModClass.I?.CityTechnologySystem?.GetState(city)?.LastYear ?? int.MinValue;
            int bookRevision = ModClass.I?.CityBooks?.GetRevision(city) ?? -1;
            if (researchYear != _lastResearchYear || bookRevision != _lastBookRevision) _bound = false;
            _lastBookRevision = bookRevision;
            _lastResearchYear = researchYear;
            _lastCityId = city != null && !city.isRekt() ? city.getID() : -1L;
            _lastWorldYear = World.world?.map_stats != null ? Date.getCurrentYear() : int.MinValue;

            var overview = city != null && !city.isRekt() ? ModClass.I.CityTechnologySystem?.GetOverview(city) : null;
            _lastAnnualExp = overview != null ? overview.AnnualExperience : -1f;
            var language = LocalizedTextManager.current_language?.id;
            var font = LocalizedTextManager.current_font;
            if (_bound && ReferenceEquals(city, _lastCity) && string.Equals(_lastLanguage, language, System.StringComparison.Ordinal) && _lastFont == font && SameOverview(_lastOverview, overview)) return;

            _bound = true;
            if (!ReferenceEquals(_lastCity, city))
            {
                _foundationId = null;
                _openSlot = -1;
            }
            _lastCity = city;
            _lastLanguage = language;
            _lastFont = font;
            _lastOverview = overview;
            _historyLabel.font = font;
            _historyLabel.text = Ne2WindowFactory.Localize("ne2.history.city");

            Ne2WindowFactory.BindStatRow(
                _annualExperience,
                L("annual_experience", "Annual experience"),
                overview == null ? EmptyValue : overview.AnnualExperience.ToString("+0.##;-0.##;0"),
                overview?.AnnualExperience > 0f ? PositiveColor : Ne2WindowFactory.MutedColor);

            int projectCount = overview?.Projects.Count ?? 0;
            if (_openSlot >= projectCount) _openSlot = -1;
            int technologyCount = overview?.Technologies.Count ?? 0;
            RenderedTechIconCount = technologyCount;
            BindFoundations(city);

            int occupied = 0;
            for (int index = 0; index < projectCount; index++)
                if (!string.IsNullOrEmpty(overview.Projects[index].TechnologyId)) occupied++;
            _projectsBanner.Set(
                L("research", "Research"),
                projectCount > 0 ? $"{L("occupied", "In use")} {occupied}/{projectCount}" : L("no_slots", "No research slots"),
                "ui/Icons/iconKnowledge");
            _projects.gameObject.SetActive(projectCount > 0);

            for (int i = 0; i < projectCount; i++)
            {
                if (i == _projectRows.Count) _projectRows.Add(new ProjectRow(this, i, _projects, _nativeFontSize));
                _projectRows[i].Bind(city, overview.Projects[i], _openSlot == i);
            }
            for (int i = projectCount; i < _projectRows.Count; i++)
                _projectRows[i].Root.gameObject.SetActive(false);
            BindImprovements(city);

            _technologiesBanner.Set(
                L("known", "Active technologies"),
                technologyCount.ToString(),
                "ui/Icons/iconAnvil");

            _technologiesBox.SetActive(technologyCount > 0);
            _technologiesEmpty.font = LocalizedTextManager.current_font;
            _technologiesEmpty.text = L("none_known", "None yet");
            _technologiesEmpty.gameObject.SetActive(technologyCount == 0);

            for (int i = 0; i < technologyCount; i++)
            {
                if (i == _techSlots.Count) _techSlots.Add(CreateTechIconSlot(_techSlots.Count));
                BindTechIconSlot(_techSlots[i], overview.Technologies[i], city);
            }
            for (int i = technologyCount; i < _techSlots.Count; i++)
                _techSlots[i].Root.SetActive(false);

            RebuildLayout();
        }

        private static string Formula(string main, IEnumerable<string> supporting) =>
            TechnologyName(main) + " + " + string.Join(" + ", supporting.Select(TechnologyName));

        private void BindImprovements(City city)
        {
            var state = ModClass.I.CityTechnologySystem.GetState(city);
            _improvements.gameObject.SetActive(state != null && state.Improvements.Count > 0);
            if (!_improvements.gameObject.activeSelf) return;
            var text = new StringBuilder(L("improvement", "Local improvements"));
            foreach (var pair in state.Improvements)
            {
                var result = pair.Value;
                text.AppendLine().Append(Formula(pair.Key, result.Supporting)).Append(" · ");
                text.Append(CityTechnologySystem.ActiveImprovement(state, pair.Key) != null
                    ? $"{result.Bonus:+0.##%}" : L("paused", "Paused"));
            }
            _improvements.font = LocalizedTextManager.current_font;
            _improvements.text = text.ToString();
        }

        private void RebuildLayout()
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)transform);
            if (_owner?.scroll_window?.transform_content is RectTransform contentRect)
                LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
        }

        private TechIconSlotVisual CreateTechIconSlot(int index)
        {
            var go = new GameObject("TechSlot_" + index, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(_technologiesGrid, false);

            var plate = go.GetComponent<Image>();
            plate.sprite = _innerSlicedSprite;
            plate.type = Image.Type.Sliced;
            plate.raycastTarget = true;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = plate;
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };

            var outline = go.AddComponent<Outline>();
            outline.effectDistance = new Vector2(0.75f, -0.75f);

            var icon = Ne2WindowFactory.CreateImage("Icon", go.transform);
            icon.preserveAspect = true;
            Ne2WindowFactory.Stretch(icon.rectTransform, new Vector2(3f, 3f), new Vector2(-3f, -3f));

            var badge = Ne2WindowFactory.CreateImage("SpreadBadge", go.transform);
            badge.sprite = Ne2WindowFactory.LoadIconSprite("ui/Icons/iconBooks");
            badge.preserveAspect = true;
            badge.rectTransform.anchorMin = new Vector2(1f, 0f);
            badge.rectTransform.anchorMax = new Vector2(1f, 0f);
            badge.rectTransform.pivot = new Vector2(1f, 0f);
            badge.rectTransform.sizeDelta = new Vector2(9f, 9f);
            badge.rectTransform.anchoredPosition = new Vector2(-1f, 1f);
            badge.gameObject.SetActive(false);

            var visual = new TechIconSlotVisual
            {
                Root = go,
                Plate = plate,
                Outline = outline,
                Icon = icon,
                SpreadBadge = badge.gameObject
            };

            btn.onClick.AddListener(() =>
            {
                if (!_foundationTopics.Contains(visual.TechId)) return;
                SetFoundationEditor(false);
                _foundationId = visual.TechId;
                CycleFoundation(0);
                RebuildLayout();
                RevealSection(_foundationPanel);
            });
            AddTechTooltip(go, () => visual.TechId, visual);
            return visual;
        }

        private void AddTechTooltip(GameObject target, System.Func<string> getId, TechIconSlotVisual visual = null)
        {
            var tip = target.AddComponent<TipButton>();
            tip.type = TechTooltipId;
            tip.showOnClick = false;
            tip.hoverAction = null;
            tip.setHoverAction(() =>
            {
                string id = getId();
                if (string.IsNullOrEmpty(id)) return;
                _tooltipCity = _owner != null ? _owner.meta_object : null;
                Tooltip.show(target, TechTooltipId, new TooltipData
                {
                    custom_data_string = new CustomDataContainer<string>
                    {
                        ["tech_id"] = id,
                        ["local"] = visual?.IsLocal == true ? "1" : "0",
                        ["scattered"] = visual?.IsScattered == true ? "1" : "0"
                    }
                });
            });
        }

        private static void BindTechIconSlot(TechIconSlotVisual slot, CityTechnologyEntry entry, City city)
        {
            slot.TechId = entry.TechnologyId;
            slot.IsLocal = entry.IsLocal;
            slot.IsScattered = entry.IsScattered;
            slot.Root.name = "Tech_" + entry.TechnologyId;
            slot.Icon.sprite = Ne2WindowFactory.ResolveTechSprite(entry.TechnologyId);
            slot.Icon.color = Color.white;

            if (entry.IsLocal)
            {
                slot.Plate.color = new Color(1f, 0.98f, 0.90f, 0.88f);
                slot.Outline.effectColor = Toolbox.makeColor("#D8BD75");
                slot.Outline.enabled = true;
                slot.SpreadBadge.SetActive(false);
            }
            else
            {
                slot.Plate.color = new Color(0.80f, 0.90f, 1f, 0.78f);
                slot.Outline.effectColor = Toolbox.makeColor("#6CA6D8");
                slot.Outline.enabled = true;
                slot.SpreadBadge.SetActive(entry.IsScattered);
            }

            slot.Root.SetActive(true);
        }

        private static void EnsureTechTooltipRegistered()
        {
            if (_tooltipRegistered || AssetManager.tooltips == null) return;
            if (AssetManager.tooltips.get(TechTooltipId) == null)
            {
                AssetManager.tooltips.add(new TooltipAsset
                {
                    id = TechTooltipId,
                    prefab_id = "tooltips/tooltip_normal",
                    callback = ShowCityTechTooltip
                });
            }
            _tooltipRegistered = true;
        }

        private static void ShowCityTechTooltip(Tooltip pTooltip, string pType, TooltipData pData)
        {
            string techId = null;
            string localStr = null;
            string scatteredStr = null;
            pData?.custom_data_string?.TryGetValue("tech_id", out techId);
            pData?.custom_data_string?.TryGetValue("local", out localStr);
            pData?.custom_data_string?.TryGetValue("scattered", out scatteredStr);
            if (string.IsNullOrEmpty(techId)) return;

            var mod = ModClass.I;
            var asset = mod?.CityTechnologies?.Get(techId);
            bool isLocal = localStr == "1";
            bool isScattered = scatteredStr == "1";

            var sb = new StringBuilder();
            var sources = new List<string>(2);
            if (isLocal)
            {
                string localTag = L("source_local", "Local practice");
                if (asset != null && asset.DecayYears > 0 && _tooltipCity != null && !_tooltipCity.isRekt())
                {
                    var state = mod.CityTechnologySystem?.GetState(_tooltipCity);
                    if (state != null && state.Foundations.TryGetValue(techId, out var foundation))
                        localTag = $"{localTag} · {L("foundation", "Foundation")} {foundation.Strength:0}/100";
                }
                sources.Add(localTag);
            }
            if (isScattered)
                sources.Add(L("source_scattered", "Kingdom spread"));

            if (sources.Count > 0)
                sb.Append('[').Append(string.Join(" · ", sources)).Append(']');

            if (asset != null && !string.IsNullOrEmpty(asset.CodexGroupId))
            {
                string codexName = Ne2WindowFactory.LocalizeOr("ne2_" + asset.CodexGroupId + "_name", asset.CodexGroupId);
                sb.AppendLine().Append(codexName);
            }

            string descKey = "ne2_tech_" + techId + "_desc";
            if (LM.Has(descKey))
                sb.AppendLine().Append(LM.Get(descKey));

            pTooltip.setTitle(TechnologyName(techId));
            pTooltip.setDescription(sb.ToString());
        }

        private static RectTransform CreateRow(string name, Transform parent, float height)
        {
            var row = Ne2WindowFactory.CreateRect(name, parent);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 4f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = false;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = true;
            row.gameObject.AddComponent<LayoutElement>().minHeight = height;
            return row;
        }

        private static RectTransform CreateList(string name, Transform parent, RectOffset padding, float spacing)
        {
            var root = Ne2WindowFactory.CreateRect(name, parent);
            var layout = root.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = padding;
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            return root;
        }

        private static string TechnologyName(string id) => Ne2WindowFactory.LocalizeOr("ne2_tech_" + id + "_name", id);
        private static string L(string key, string fallback) => Ne2WindowFactory.LocalizeOr("ne2.city_technology." + key, fallback);

        private sealed class ProjectRow
        {
            internal readonly GameObject Root;
            private readonly Image _icon;
            private readonly Text _name;
            private readonly Text _status;
            private readonly Ne2ResearchBar _progress;
            private readonly Text _details;
            private readonly Text _action;
            private readonly RectTransform _picker;
            private readonly Text _hint;
            private readonly Text _bonus;
            private readonly Text _automatic;
            private readonly Text _improvementHint;
            private readonly List<Text> _formulas = new List<Text>();
            private List<(string Main, string[] Supporting)> _options;
            private readonly List<(Text Name, Text Amount)> _choices = new List<(Text, Text)>();
            private readonly CityTechnologyPanel _panel;
            private readonly int _index;
            private City _city;
            private List<CityTechnologyAsset> _topics;

            internal ProjectRow(CityTechnologyPanel panel, int index, Transform parent, int fontSize)
            {
                _panel = panel;
                _index = index;
                var card = new GameObject("ResearchSlot", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
                card.transform.SetParent(parent, false);
                var bg = card.GetComponent<Image>();
                bg.color = new Color(0f, 0f, 0f, 0.12f);
                bg.raycastTarget = false;

                var v = card.GetComponent<VerticalLayoutGroup>();
                v.padding = new RectOffset(5, 5, 4, 4);
                v.spacing = 2f;
                v.childControlWidth = true;
                v.childForceExpandWidth = true;
                v.childControlHeight = true;
                v.childForceExpandHeight = false;

                var top = CreateRow("Top", card.transform, 18f);
                var number = Ne2WindowFactory.CreateText("SlotNumber", top, fontSize, Ne2WindowFactory.MutedColor, TextAnchor.MiddleCenter);
                number.gameObject.AddComponent<LayoutElement>().minWidth = 12f;
                number.text = (index + 1).ToString();

                _icon = Ne2WindowFactory.CreateImage("Icon", top);
                _icon.preserveAspect = true;
                var iLe = _icon.gameObject.AddComponent<LayoutElement>();
                iLe.minWidth = 14f;
                iLe.preferredWidth = 14f;
                iLe.minHeight = 14f;
                iLe.preferredHeight = 14f;

                _name = Ne2WindowFactory.CreateText("TechName", top, fontSize, Color.white, TextAnchor.MiddleLeft);
                _name.resizeTextForBestFit = true;
                _name.resizeTextMinSize = 5;
                _name.resizeTextMaxSize = fontSize;
                var nLe = _name.gameObject.AddComponent<LayoutElement>();
                nLe.flexibleWidth = 1f;
                nLe.minHeight = 13f;

                _status = Ne2WindowFactory.CreateText("SlotTag", top, Mathf.Max(5, fontSize - 1), Ne2WindowFactory.MutedColor, TextAnchor.MiddleRight);
                _status.horizontalOverflow = HorizontalWrapMode.Overflow;
                var sLe = _status.gameObject.AddComponent<LayoutElement>();
                sLe.minHeight = 13f;
                _action = panel.AddButton(top, "Choose", 48f, () =>
                {
                    if (_panel._owner.meta_object == _city) _panel.ShowTopics(_panel._openSlot == _index ? -1 : _index);
                });
                _action.transform.parent.GetComponent<LayoutElement>().minHeight = 18f;

                _progress = Ne2WindowFactory.CreateResearchBar("ResearchProgress", card.transform, 12f);
                _details = Ne2WindowFactory.CreateText("Researcher", card.transform, Mathf.Max(5, fontSize - 1), Color.white, TextAnchor.MiddleCenter);
                _details.gameObject.AddComponent<LayoutElement>().minHeight = 13f;
                _picker = CreateList("TopicPicker", card.transform, new RectOffset(), 2f);
                _automatic = panel.AddButton(_picker, "Release", 0f, () => Apply(null));
                _automatic.transform.parent.GetComponent<LayoutElement>().minHeight = 18f;
                var instruction = CreateRow("Instruction", _picker, 13f);
                _hint = Ne2WindowFactory.CreateText("Hint", instruction, Mathf.Max(5, fontSize - 1), Ne2WindowFactory.MutedColor, TextAnchor.MiddleLeft);
                _hint.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
                _bonus = Ne2WindowFactory.CreateText("Bonus", instruction, Mathf.Max(5, fontSize - 1), PositiveColor, TextAnchor.MiddleRight);
                _bonus.horizontalOverflow = HorizontalWrapMode.Overflow;
                _improvementHint = Ne2WindowFactory.CreateText("ImprovementHint", _picker, Mathf.Max(5, fontSize - 1), Ne2WindowFactory.GoldAccentColor, TextAnchor.MiddleLeft);
                _improvementHint.gameObject.AddComponent<LayoutElement>().minHeight = 14f;
                Root = card;
            }

            private void BindTopics(CityResearchProject project)
            {
                var research = ModClass.I.CityTechnologySystem;
                var state = research.GetState(_city);
                _topics = research.AvailableTopics(_city, _index);
                if (project.Locked) _topics.RemoveAll(topic => topic.Id == project.TechnologyId);
                _automatic.transform.parent.gameObject.SetActive(project.Locked);
                _automatic.font = _hint.font = _bonus.font = LocalizedTextManager.current_font;
                _automatic.text = L("release", "Resume auto research");
                _hint.text = _topics.Count == 0 ? L("no_topics", "No other regular topics available")
                    : L("choose_hint", "Click a topic to focus");
                _bonus.gameObject.SetActive(_topics.Count > 0);
                _bonus.text = $"{L("accumulation", "Accumulation")} ×{CityTechnologySystem.FocusMultiplier:0.#}";
                for (int index = 0; index < _topics.Count; index++)
                {
                    if (index == _choices.Count) AddChoice(index);
                    var topic = _topics[index];
                    var choice = _choices[index];
                    choice.Name.transform.parent.gameObject.SetActive(true);
                    choice.Name.font = choice.Amount.font = LocalizedTextManager.current_font;
                    choice.Name.text = TechnologyName(topic.Id);
                    float cost = research.RequiredAccumulation(_city, topic);
                    float experience = state.ExperienceFor(topic.Id);
                    choice.Amount.color = experience >= cost ? PositiveColor : Ne2WindowFactory.MutedColor;
                    choice.Amount.text = experience >= cost ? L("ready", "Ready")
                        : $"{L("accumulation", "Accumulation")} {Mathf.FloorToInt(experience / cost * 100f)}%";
                }
                for (int index = _topics.Count; index < _choices.Count; index++)
                    _choices[index].Name.transform.parent.gameObject.SetActive(false);
                BindImprovements(state, research);
            }

            private void BindImprovements(CityResearchState state, CityTechnologySystem research)
            {
                var assigned = new HashSet<string>(state.Slots.Where((slot, position) => slot != null && position != _index)
                    .Select(slot => slot.TechnologyId));
                _options = CityTechnologySystem.ImprovementOptions(state, assigned);
                _improvementHint.font = LocalizedTextManager.current_font;
                int completed = state.CompletedResearch.Count;
                int threshold = CityTechnologySystem.ImprovementThreshold;
                string title = L("improvement", "Local improvements");
                _improvementHint.text = $"{title} · {L("completed", "Researched")} {completed}/{threshold}";
                if (completed >= threshold)
                {
                    int tags = research.CountTaggedVolumes(_city);
                    string availability = _options.Count == 0 ? L("needs_materials", "No available pairs")
                        : $"{L("auto_chance", "Auto chance")} {CityTechnologySystem.ImprovementChance(tags):0%}";
                    _improvementHint.text = $"{title} · {L("completed", "Researched")} {completed} · {L("tagged", "Volumes")} {tags} · {availability}";
                }
                for (int index = 0; index < _options.Count; index++)
                {
                    if (index == _formulas.Count)
                    {
                        int position = index;
                        var row = _panel.AddButton(_picker, "Improvement_" + index, 0f, () => ApplyImprovement(position));
                        row.transform.parent.GetComponent<LayoutElement>().minHeight = 18f;
                        _formulas.Add(row);
                    }
                    var option = _options[index];
                    var label = _formulas[index];
                    label.transform.parent.gameObject.SetActive(true);
                    label.font = LocalizedTextManager.current_font;
                    label.text = Formula(option.Main, option.Supporting);
                    if (state.ImprovementProjects.TryGetValue(option.Main, out var pending))
                        label.text += pending.Supporting.SequenceEqual(option.Supporting) ? $" · {pending.Progress:0%}" : " · " + L("restart", "Restart");
                }
                for (int index = _options.Count; index < _formulas.Count; index++)
                    _formulas[index].transform.parent.gameObject.SetActive(false);
            }

            private void ApplyImprovement(int position)
            {
                if (_panel._owner.meta_object != _city || _panel._openSlot != _index || position >= _options.Count) return;
                var option = _options[position];
                bool assigned = ModClass.I.CityTechnologySystem.SetImprovement(_city, _index, option.Main, option.Supporting);
                _panel.ShowTopics(assigned ? -1 : _index);
            }

            private void AddChoice(int index)
            {
                var label = _panel.AddButton(_picker, "Topic_" + index, 0f, () => Apply(_topics[index].Id));
                var row = label.transform.parent;
                row.SetSiblingIndex(_improvementHint.transform.GetSiblingIndex());
                row.GetComponent<LayoutElement>().minHeight = 18f;
                var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                layout.padding = new RectOffset(6, 5, 0, 0);
                layout.spacing = 5f;
                layout.childControlWidth = true;
                layout.childForceExpandWidth = false;
                layout.childControlHeight = true;
                layout.childForceExpandHeight = true;
                label.alignment = TextAnchor.MiddleLeft;
                label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
                var amount = Ne2WindowFactory.CreateText("Amount", row, Mathf.Max(5, _panel._nativeFontSize - 1), Color.white, TextAnchor.MiddleRight);
                amount.horizontalOverflow = HorizontalWrapMode.Overflow;
                var arrow = Ne2WindowFactory.CreateText("Arrow", row, _panel._nativeFontSize, Color.white, TextAnchor.MiddleRight);
                arrow.text = ">";
                arrow.gameObject.AddComponent<LayoutElement>().minWidth = 7f;
                _panel.AddTechTooltip(row.gameObject, () => _topics[index].Id);
                _choices.Add((label, amount));
            }

            private void Apply(string id)
            {
                if (_panel._owner.meta_object != _city || _panel._openSlot != _index) return;
                bool assigned = ModClass.I.CityTechnologySystem.SetTopic(_city, _index, id);
                _panel.ShowTopics(assigned ? -1 : _index);
            }

            internal void Bind(City city, CityResearchProject project, bool choosing)
            {
                _city = city;
                bool active = !string.IsNullOrEmpty(project.TechnologyId);
                _icon.gameObject.SetActive(active);
                if (active) _icon.sprite = Ne2WindowFactory.ResolveTechSprite(project.TechnologyId);
                _name.font = LocalizedTextManager.current_font;
                _name.text = active ? TechnologyName(project.TechnologyId) : L("waiting", "Waiting for auto selection");
                _name.color = active ? Color.white : Ne2WindowFactory.MutedColor;
                _status.font = LocalizedTextManager.current_font;
                _status.gameObject.SetActive(active);
                _status.color = project.Paused ? Ne2WindowFactory.AlertColor : Ne2WindowFactory.MutedColor;
                _status.text = project.Paused ? L("paused", "Paused") : project.Locked ? L("locked", "Locked") : L("auto", "Auto");
                _action.font = _details.font = LocalizedTextManager.current_font;
                _action.text = choosing ? L("close_picker", "Close") : active ? L("manage", "Manage") : L("choose", "Choose");
                _picker.gameObject.SetActive(choosing);
                if (choosing) BindTopics(project);

                _progress.Root.SetActive(active);
                _details.gameObject.SetActive(active && !project.Paused);
                if (active)
                {
                    float ratio = project.RequiredExperience > 0f ? project.Experience / project.RequiredExperience : 0f;
                    if (ratio >= 1f)
                    {
                        string reference = project.ReferenceActive ? $" · {L("reference", "Reference")} ×{CityTechnologySystem.ReferenceMultiplier:0.#}" : string.Empty;
                        _progress.Set(project.Breakthrough, $"{L("breakthrough", "Breakthrough")} {project.Breakthrough:0%}{reference}");
                        if (project.IsImprovement)
                        {
                            _name.text = L("improvement", "Local improvement") + " · " + TechnologyName(project.TechnologyId);
                            _progress.Set(project.Breakthrough, $"{string.Join(" + ", project.SupportingTechnologies.Select(TechnologyName))} · {project.Breakthrough:0%}");
                        }
                        _details.text = $"{project.Researcher ?? EmptyValue} · {L("eureka", "Eureka")} {project.EurekaChance:0.#%} · {project.RemainingYears}{L("years", "y")}";
                    }
                    else
                    {
                        _progress.Set(ratio, $"{L("accumulation", "Accumulation")} {project.Experience:0.#} / {project.RequiredExperience:0.#}");
                        _details.text = $"{L("foundation", "Foundation")} {FoundationStrength(city, project.TechnologyId):0}/100";
                    }
                }
                Root.SetActive(true);
            }

            private static float FoundationStrength(City city, string id)
                => ModClass.I.CityTechnologySystem.GetState(city).Foundations.TryGetValue(id, out var value) ? value.Strength : TechnologyFoundation.DefaultStrength;
        }
    }

    [HarmonyPatch(typeof(CityWindow), nameof(CityWindow.showTopPartInformation))]
    internal static class PatchCityTechnologyWindow
    {
        private static void Postfix(CityWindow __instance) => CityTechnologyPanel.Ensure(__instance);
    }
}
