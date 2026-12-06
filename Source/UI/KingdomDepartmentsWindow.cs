using System.Collections.Generic;
using NeoModLoader.General;
using NewEra2.Const;
using NewEra2.KingdomManagement;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Native WorldBox-styled Kingdom Management departments window (Plan 1.2).
    /// Primary departments (Admin Center / Capital Academy / Royal Library + extension slots) render as
    /// top-level icon tabs outside a recessed native body panel; Admin Center's secondary sub-panels
    /// (Kingdom Development / Civil Affairs / Noble Politics) render inside the recessed body panel
    /// as compact underlined sub-tabs separated by a divider from the data rows.
    /// </summary>
    public sealed class KingdomDepartmentsWindow : MonoBehaviour
    {
        private const float DesignWidth = 440f;
        private const float DesignHeight = 336f;
        private const string DevNodeTooltipId = "ne2_kdev_node";
        private const string NodeButtonPrefabPath = "ui/culture_window_elements/CultureTraitButton";
        private const float DevNodeCell = 24f;
        private const float DevNodeSpacing = 2f;
        private const int DevGroupPadding = 4;

        internal static KingdomDepartmentsWindow Instance { get; private set; }

        private sealed class PrimaryTabVisual
        {
            public Image Background;
            public Image Icon;
            public Text Label;
        }

        private sealed class SubTabVisual
        {
            public Image Background;
            public Text Label;
            public Image Underline;
        }

        private ScrollWindow _window;
        private RectTransform _rect;
        private float _frameMargin;
        private int _nativeFontSize = 7;
        private Color _defaultValueColor;

        private Sprite _primarySpriteOn;
        private Sprite _primarySpriteOff;
        private Sprite _innerSlicedSprite;

        private static readonly Color MutedColor = new Color(0.70f, 0.72f, 0.65f, 1f);
        private static readonly Color PrimaryActiveTint = Color.white;
        private static readonly Color PrimaryInactiveTint = new Color(0.78f, 0.80f, 0.76f, 1f);
        private static readonly Color PrimaryActiveText = new Color(1f, 0.90f, 0.56f, 1f);
        private static readonly Color PrimaryInactiveText = new Color(0.84f, 0.86f, 0.82f, 1f);

        private static readonly Color BodyPanelTint = new Color(1f, 1f, 1f, 0.42f);
        private static readonly Color SubActiveBg = new Color(1f, 0.96f, 0.82f, 0.45f);
        private static readonly Color SubInactiveBg = new Color(0.15f, 0.17f, 0.15f, 0.25f);
        private static readonly Color SubActiveText = new Color(1f, 0.94f, 0.74f, 1f);
        private static readonly Color SubInactiveText = new Color(0.74f, 0.76f, 0.70f, 1f);
        private static readonly Color SubUnderlineColor = new Color(0.95f, 0.76f, 0.30f, 1f);
        private static readonly Color DividerColor = new Color(0.16f, 0.18f, 0.16f, 0.65f);

        private sealed class OptionChipVisual
        {
            public Button Button;
            public Image Background;
            public Text Label;
        }

        private RectTransform _deptBar;
        private RectTransform _bodyPanel;
        private RectTransform _subBar;
        private GameObject _subDivider;
        private KeyValueField _devCurrentRow;
        private Ne2ResearchBar _devXpBar;
        private RectTransform _rowsHost;
        private RectTransform _devOwnedHost;
        private RectTransform _academyOverviewHost;
        private RectTransform _libraryOverviewHost;
        private KeyValueField _rowPrefab;
        private Transform _nodeButtonPrefab;
        private GameObject _controlsDivider;
        private RectTransform _civilControlsHost;
        private Text _policyControlsLabel;
        private Text _mobControlsLabel;
        private RectTransform _nobleControlsHost;
        private Text _appointControlsLabel;
        private Text _ennobleControlsLabel;

        private readonly Dictionary<string, PrimaryTabVisual> _deptButtons = new Dictionary<string, PrimaryTabVisual>();
        private readonly Dictionary<AdminSubPanel, SubTabVisual> _subButtons = new Dictionary<AdminSubPanel, SubTabVisual>();
        private readonly Dictionary<KingdomDirectionPolicy, OptionChipVisual> _policyChips = new Dictionary<KingdomDirectionPolicy, OptionChipVisual>();
        private readonly Dictionary<WartimeMobilizationMode, OptionChipVisual> _mobChips = new Dictionary<WartimeMobilizationMode, OptionChipVisual>();
        private readonly Dictionary<AppointmentRoute, OptionChipVisual> _appointChips = new Dictionary<AppointmentRoute, OptionChipVisual>();
        private readonly Dictionary<EnnoblementRule, OptionChipVisual> _ennobleChips = new Dictionary<EnnoblementRule, OptionChipVisual>();
        private readonly List<KeyValueField> _rowPool = new List<KeyValueField>();

        private Kingdom _targetKingdom;
        private string _activeDepartmentId = KingdomDepartmentIds.AdminCenter;
        private AdminSubPanel _activeAdminSub = AdminSubPanel.KingdomDevelopment;
        private int _visibleRowCount;

        internal string ActiveDepartmentId => _activeDepartmentId;
        internal AdminSubPanel ActiveAdminSub => _activeAdminSub;
        internal int VisibleRowCount => _visibleRowCount;

        internal static void Open(Kingdom kingdom, string initialDepartmentId = KingdomDepartmentIds.AdminCenter)
        {
            if (kingdom == null || kingdom.isRekt()) return;
            if (Instance == null) Create();
            Instance._targetKingdom = kingdom;
            if (!string.IsNullOrEmpty(initialDepartmentId))
                Instance._activeDepartmentId = initialDepartmentId;
            ScrollWindow.showWindow(Ne2Const.KingdomDepartmentsWindowId);
            Instance.Refresh();
        }

        internal void SelectDepartment(string departmentId)
        {
            if (string.IsNullOrEmpty(departmentId)) return;
            _activeDepartmentId = departmentId;
            Refresh();
        }

        internal void SelectAdminSubPanel(AdminSubPanel subPanel)
        {
            _activeDepartmentId = KingdomDepartmentIds.AdminCenter;
            _activeAdminSub = subPanel;
            Refresh();
        }

        private static void Create()
        {
            float frameMargin = Mathf.Max(16f, Ne2WindowFactory.GetBackOverhang() + 8f);
            var window = Ne2WindowFactory.CreateWideWindow(
                Ne2Const.KingdomDepartmentsWindowId,
                "kingdom",
                "iconCrown",
                ResolveWidth(frameMargin),
                DesignHeight);

            var inst = window.gameObject.AddComponent<KingdomDepartmentsWindow>();
            Instance = inst;
            inst._window = window;
            inst._rect = (RectTransform)window.transform;
            inst._frameMargin = frameMargin;

            var rowSample = Resources.Load<KeyValueField>("ui/KeyValueFieldStats");
            inst._rowPrefab = rowSample;
            inst._nodeButtonPrefab = Resources.Load<Transform>(NodeButtonPrefabPath);
            inst._nativeFontSize = rowSample.name_text.fontSize;
            inst._defaultValueColor = rowSample.value.color;
            inst._primarySpriteOff = SpriteTextureLoader.getSprite("ui/tab_button_sort");
            inst._primarySpriteOn = SpriteTextureLoader.getSprite("ui/tab_button_sort_selected") ?? inst._primarySpriteOff;
            inst._innerSlicedSprite = SpriteTextureLoader.getSprite("ui/special/windowInnerSliced");

            EnsureDevTooltipRegistered();
            inst.BuildLayout(window);

            // Vertical list window does not need a bottom horizontal scrollbar
            window.scrollRect.horizontal = false;
            if (window.scrollRect.horizontalScrollbar != null)
            {
                window.scrollRect.horizontalScrollbar.gameObject.SetActive(false);
                window.scrollRect.horizontalScrollbar = null;
            }
            Ne2WindowFactory.Stretch(window.transform_scrollRect, new Vector2(8f, 8f), new Vector2(-24f, -30f));

            ScrollWindow._all_windows[Ne2Const.KingdomDepartmentsWindowId] = window;
            window.create();
        }

        private static float ResolveWidth(float frameMargin)
        {
            var canvas = (RectTransform)CanvasMain.instance.canvas_windows.rootCanvas.transform;
            return Mathf.Min(DesignWidth, canvas.rect.width - 2f * frameMargin);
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

            // 1. Primary top-level department bar (sits outside the recessed department body)
            _deptBar = CreateHorizontalBar("DepartmentBar", content, 24f, 4f);
            RebuildDepartmentButtons();

            // 2. Recessed native inner container for the active department's sub-tabs and rows
            _bodyPanel = Ne2WindowFactory.CreateRect("DepartmentBodyPanel", content);
            var bodyBg = _bodyPanel.gameObject.AddComponent<Image>();
            bodyBg.sprite = _innerSlicedSprite;
            bodyBg.type = Image.Type.Sliced;
            bodyBg.color = BodyPanelTint;
            bodyBg.raycastTarget = false;

            var bodyLayout = _bodyPanel.gameObject.AddComponent<VerticalLayoutGroup>();
            bodyLayout.padding = new RectOffset(6, 6, 5, 6);
            bodyLayout.spacing = 4f;
            bodyLayout.childControlWidth = true;
            bodyLayout.childForceExpandWidth = true;
            bodyLayout.childControlHeight = true;
            bodyLayout.childForceExpandHeight = false;

            // 2a. Secondary Admin Center sub-panel strip (visually recessed inside body panel)
            _subBar = CreateHorizontalBar("AdminSubBar", _bodyPanel, 16f, 3f);
            var subBarLayout = _subBar.GetComponent<HorizontalLayoutGroup>();
            subBarLayout.padding = new RectOffset(2, 2, 0, 0);
            AddSubButton(AdminSubPanel.KingdomDevelopment, "ne2.admin.sub_development");
            AddSubButton(AdminSubPanel.CivilAffairs, "ne2.admin.sub_civil_affairs");
            AddSubButton(AdminSubPanel.NoblePolitics, "ne2.admin.sub_noble_politics");

            // 2b. Thin pixel divider separating secondary sub-navigation from data rows
            var divImg = Ne2WindowFactory.CreateImage("SubDivider", _bodyPanel, DividerColor);
            var divLe = divImg.gameObject.AddComponent<LayoutElement>();
            divLe.minHeight = 1f;
            divLe.preferredHeight = 1f;
            _subDivider = divImg.gameObject;

            // 2b2. 1.0-style current development slot row + native Knowledge StatBar (shown only on KingdomDevelopment)
            _devCurrentRow = Ne2WindowFactory.CreateStatRow(_bodyPanel, "DevCurrentNodeRow");
            _devXpBar = Ne2WindowFactory.CreateResearchBar("DevXpBar", _bodyPanel, 14f);

            // 2c. Native KeyValueFieldStats host
            _rowsHost = Ne2WindowFactory.CreateRect("RowsHost", _bodyPanel);
            var rowsLayout = _rowsHost.gameObject.AddComponent<VerticalLayoutGroup>();
            rowsLayout.spacing = 2f;
            rowsLayout.padding = new RectOffset(0, 0, 1, 0);
            rowsLayout.childControlWidth = true;
            rowsLayout.childForceExpandWidth = true;
            rowsLayout.childControlHeight = true;
            rowsLayout.childForceExpandHeight = false;

            // 2c2. 1.0-style grouped owned development node icon grid (CultureTraitButton plates, empty tiers hidden)
            _devOwnedHost = Ne2WindowFactory.CreateRect("DevOwnedNodesHost", _bodyPanel);
            var ownedLayout = _devOwnedHost.gameObject.AddComponent<VerticalLayoutGroup>();
            ownedLayout.spacing = 3f;
            ownedLayout.padding = new RectOffset(0, 0, 2, 0);
            ownedLayout.childControlWidth = true;
            ownedLayout.childForceExpandWidth = true;
            ownedLayout.childControlHeight = true;
            ownedLayout.childForceExpandHeight = false;

            // 2d. Interactive policy / rule controls for Civil Affairs and Noble Politics
            var ctrlDiv = Ne2WindowFactory.CreateImage("ControlsDivider", _bodyPanel, DividerColor);
            var ctrlDivLe = ctrlDiv.gameObject.AddComponent<LayoutElement>();
            ctrlDivLe.minHeight = 1f;
            ctrlDivLe.preferredHeight = 1f;
            _controlsDivider = ctrlDiv.gameObject;

            BuildCivilControls(_bodyPanel);
            BuildNobleControls(_bodyPanel);

            _academyOverviewHost = CreateVerticalHost("AcademyCityOverviewHost", _bodyPanel, 3f);
            _libraryOverviewHost = CreateVerticalHost("LibraryIntegrationsHost", _bodyPanel, 3f);
        }

        private static RectTransform CreateVerticalHost(string name, Transform parent, float spacing)
        {
            var host = Ne2WindowFactory.CreateRect(name, parent);
            var layout = host.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = new RectOffset(0, 0, 2, 0);
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            return host;
        }

        private void BuildCivilControls(Transform parent)
        {
            _civilControlsHost = CreateControlsContainer("CivilControlsHost", parent);
            _policyControlsLabel = CreateControlGroupLabel("PolicyLabel", _civilControlsHost);
            var policyRow = CreateHorizontalBar("PolicyChips", _civilControlsHost, 16f, 3f);
            foreach (KingdomDirectionPolicy p in new[]
            {
                KingdomDirectionPolicy.Balanced,
                KingdomDirectionPolicy.Science,
                KingdomDirectionPolicy.Industry,
                KingdomDirectionPolicy.Governance,
                KingdomDirectionPolicy.Military
            })
            {
                var captured = p;
                _policyChips[p] = CreateOptionChip("Policy_" + p, policyRow, () =>
                {
                    if (_targetKingdom == null || ModClass.I?.KingdomAdminSystem == null) return;
                    if (ModClass.I.KingdomAdminSystem.TrySetDirectionPolicy(_targetKingdom, captured, Date.getCurrentYear(), byPlayer: true))
                        Refresh();
                });
            }

            _mobControlsLabel = CreateControlGroupLabel("MobLabel", _civilControlsHost);
            var mobRow = CreateHorizontalBar("MobChips", _civilControlsHost, 16f, 3f);
            foreach (WartimeMobilizationMode m in new[]
            {
                WartimeMobilizationMode.StandardLevy,
                WartimeMobilizationMode.TotalWar,
                WartimeMobilizationMode.WarEconomy,
                WartimeMobilizationMode.HomeDefense
            })
            {
                var captured = m;
                _mobChips[m] = CreateOptionChip("Mob_" + m, mobRow, () =>
                {
                    if (_targetKingdom == null || ModClass.I?.KingdomAdminSystem == null) return;
                    if (ModClass.I.KingdomAdminSystem.TrySetWartimeMobilization(_targetKingdom, captured))
                        Refresh();
                });
            }
        }

        private void BuildNobleControls(Transform parent)
        {
            _nobleControlsHost = CreateControlsContainer("NobleControlsHost", parent);
            _appointControlsLabel = CreateControlGroupLabel("AppointLabel", _nobleControlsHost);
            var appointRow = CreateHorizontalBar("AppointChips", _nobleControlsHost, 16f, 3f);
            foreach (AppointmentRoute r in new[]
            {
                AppointmentRoute.RoyalFirst,
                AppointmentRoute.ClanRecommendation,
                AppointmentRoute.MeritExam
            })
            {
                var captured = r;
                _appointChips[r] = CreateOptionChip("Appoint_" + r, appointRow, () =>
                {
                    if (_targetKingdom == null || ModClass.I?.KingdomAdminSystem == null) return;
                    if (ModClass.I.KingdomAdminSystem.TrySetAppointmentRoute(_targetKingdom, captured, byPlayer: true))
                        Refresh();
                });
            }

            _ennobleControlsLabel = CreateControlGroupLabel("EnnobleLabel", _nobleControlsHost);
            var ennobleRow = CreateHorizontalBar("EnnobleChips", _nobleControlsHost, 16f, 3f);
            foreach (EnnoblementRule e in new[]
            {
                EnnoblementRule.None,
                EnnoblementRule.OnAppointment,
                EnnoblementRule.OnTenure
            })
            {
                var captured = e;
                _ennobleChips[e] = CreateOptionChip("Ennoble_" + e, ennobleRow, () =>
                {
                    if (_targetKingdom == null || ModClass.I?.KingdomAdminSystem == null) return;
                    if (ModClass.I.KingdomAdminSystem.TrySetEnnoblementRule(_targetKingdom, captured))
                        Refresh();
                });
            }
        }

        private static RectTransform CreateControlsContainer(string name, Transform parent)
        {
            var host = Ne2WindowFactory.CreateRect(name, parent);
            var layout = host.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 3f;
            layout.padding = new RectOffset(2, 2, 2, 0);
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            return host;
        }

        private Text CreateControlGroupLabel(string name, Transform parent)
        {
            var text = Ne2WindowFactory.CreateText(name, parent, Mathf.Max(6, _nativeFontSize - 1), MutedColor, TextAnchor.MiddleLeft);
            var le = text.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 11f;
            le.preferredHeight = 11f;
            return text;
        }

        private OptionChipVisual CreateOptionChip(string name, Transform parent, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);

            var bg = go.GetComponent<Image>();
            bg.sprite = _innerSlicedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = SubInactiveBg;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bg;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(onClick);

            var le = go.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minHeight = 16f;
            le.preferredHeight = 16f;

            var label = Ne2WindowFactory.CreateText("Label", go.transform, Mathf.Max(6, _nativeFontSize - 1), SubInactiveText, TextAnchor.MiddleCenter);
            Ne2WindowFactory.Stretch(label.rectTransform, new Vector2(2f, 1f), new Vector2(-2f, -1f));
            label.horizontalOverflow = HorizontalWrapMode.Overflow;

            return new OptionChipVisual { Button = btn, Background = bg, Label = label };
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

        private void RebuildDepartmentButtons()
        {
            for (int i = _deptBar.childCount - 1; i >= 0; i--)
                Destroy(_deptBar.GetChild(i).gameObject);
            _deptButtons.Clear();

            var registry = ModClass.I?.KingdomDepartments;
            if (registry == null) return;

            foreach (var dept in registry.Departments)
            {
                string capturedId = dept.Id;
                var visual = CreatePrimaryDeptButton("Dept_" + dept.Id, _deptBar, dept, () => SelectDepartment(capturedId));
                _deptButtons[dept.Id] = visual;
            }
        }

        private PrimaryTabVisual CreatePrimaryDeptButton(string name, Transform parent, KingdomDepartmentDescriptor dept, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(parent, false);

            var bg = go.GetComponent<Image>();
            bg.sprite = _primarySpriteOff;
            bg.type = Image.Type.Sliced;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bg;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(onClick);

            var le = go.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minHeight = 24f;
            le.preferredHeight = 24f;

            var inner = Ne2WindowFactory.CreateRect("Content", go.transform);
            Ne2WindowFactory.Stretch(inner, new Vector2(4f, 2f), new Vector2(-4f, -2f));
            var h = inner.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.childAlignment = TextAnchor.MiddleCenter;
            h.spacing = 4f;
            h.childControlWidth = true;
            h.childControlHeight = false;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;

            Image iconImg = null;
            var sprite = !string.IsNullOrEmpty(dept.IconPath) ? SpriteTextureLoader.getSprite(dept.IconPath) : null;
            if (sprite != null)
            {
                iconImg = Ne2WindowFactory.CreateImage("Icon", inner);
                iconImg.sprite = sprite;
                iconImg.preserveAspect = true;
                iconImg.rectTransform.sizeDelta = new Vector2(13f, 13f);
                var iconLe = iconImg.gameObject.AddComponent<LayoutElement>();
                iconLe.minWidth = 13f;
                iconLe.preferredWidth = 13f;
                iconLe.minHeight = 13f;
                iconLe.preferredHeight = 13f;
            }

            var label = Ne2WindowFactory.CreateText("Label", inner, _nativeFontSize, PrimaryInactiveText, TextAnchor.MiddleLeft);
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.rectTransform.sizeDelta = new Vector2(0f, 16f);
            label.text = GetLoc(dept.TitleKey);

            var tip = go.AddComponent<TipButton>();
            tip.type = "tip";
            tip.textOnClick = dept.TitleKey;
            tip.textOnClickDescription = dept.DescKey;
            tip.showOnClick = false;
            tip.hoverAction = null;
            tip.setHoverAction(new TooltipAction(tip.showTooltipDefault), true);

            return new PrimaryTabVisual { Background = bg, Icon = iconImg, Label = label };
        }

        private void AddSubButton(AdminSubPanel subPanel, string labelKey)
        {
            var go = new GameObject("Sub_" + subPanel, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            go.transform.SetParent(_subBar, false);

            var bg = go.GetComponent<Image>();
            bg.sprite = _innerSlicedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = SubInactiveBg;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bg;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => SelectAdminSubPanel(subPanel));

            var le = go.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.minHeight = 16f;
            le.preferredHeight = 16f;

            var label = Ne2WindowFactory.CreateText("Label", go.transform, Mathf.Max(6, _nativeFontSize - 1), SubInactiveText, TextAnchor.MiddleCenter);
            Ne2WindowFactory.Stretch(label.rectTransform, new Vector2(3f, 2f), new Vector2(-3f, -1f));
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.text = GetLoc(labelKey);

            var underline = Ne2WindowFactory.CreateImage("Underline", go.transform, SubUnderlineColor);
            underline.rectTransform.anchorMin = new Vector2(0.08f, 0f);
            underline.rectTransform.anchorMax = new Vector2(0.92f, 0f);
            underline.rectTransform.pivot = new Vector2(0.5f, 0f);
            underline.rectTransform.sizeDelta = new Vector2(0f, 1.5f);
            underline.rectTransform.anchoredPosition = new Vector2(0f, 0.5f);
            underline.enabled = false;

            _subButtons[subPanel] = new SubTabVisual
            {
                Background = bg,
                Label = label,
                Underline = underline
            };
        }

        private void OnEnable()
        {
            if (_rect != null)
                _rect.sizeDelta = new Vector2(ResolveWidth(_frameMargin), DesignHeight);
            if (_targetKingdom == null || _targetKingdom.isRekt())
                _targetKingdom = SelectedMetas.selected_kingdom;
            Refresh();
        }

        internal void Refresh()
        {
            var mod = ModClass.I;
            if (mod == null || _targetKingdom == null || _targetKingdom.isRekt() || _window == null) return;

            // Sync dynamic extension buttons if new departments were registered at runtime
            if (_deptButtons.Count != mod.KingdomDepartments.Departments.Count)
                RebuildDepartmentButtons();

            _window.titleText.font = LocalizedTextManager.current_font;
            _window.titleText.text = GetLoc("ne2.kingdom.window_title");

            // Refresh primary department button states, sprites & labels
            foreach (var dept in mod.KingdomDepartments.Departments)
            {
                if (!_deptButtons.TryGetValue(dept.Id, out var tab)) continue;
                bool active = dept.Id == _activeDepartmentId;
                tab.Background.sprite = active ? _primarySpriteOn : _primarySpriteOff;
                tab.Background.color = active ? PrimaryActiveTint : PrimaryInactiveTint;
                tab.Label.font = LocalizedTextManager.current_font;
                tab.Label.text = GetLoc(dept.TitleKey);
                tab.Label.color = active ? PrimaryActiveText : PrimaryInactiveText;
                if (tab.Icon != null)
                    tab.Icon.color = active ? Color.white : new Color(0.82f, 0.84f, 0.80f, 0.9f);
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)tab.Label.transform.parent);
            }

            bool isAdminCenter = _activeDepartmentId == KingdomDepartmentIds.AdminCenter;
            _subBar.gameObject.SetActive(isAdminCenter);
            if (_subDivider != null) _subDivider.SetActive(isAdminCenter);
            if (isAdminCenter)
            {
                RefreshSubButton(AdminSubPanel.KingdomDevelopment, "ne2.admin.sub_development");
                RefreshSubButton(AdminSubPanel.CivilAffairs, "ne2.admin.sub_civil_affairs");
                RefreshSubButton(AdminSubPanel.NoblePolitics, "ne2.admin.sub_noble_politics");
            }

            var snap = mod.KingdomDepartmentProvider.BuildSnapshot(_targetKingdom);
            int rowIndex = 0;

            if (_activeDepartmentId == KingdomDepartmentIds.AdminCenter)
            {
                PopulateAdminCenterRows(snap, ref rowIndex);
            }
            else if (_activeDepartmentId == KingdomDepartmentIds.CapitalAcademy)
            {
                PopulateAcademyRows(snap, ref rowIndex);
            }
            else if (_activeDepartmentId == KingdomDepartmentIds.RoyalLibrary)
            {
                PopulateLibraryRows(snap, ref rowIndex);
            }
            else
            {
                var extRows = mod.KingdomDepartmentProvider.BuildExtensionDepartmentRows(_targetKingdom, _activeDepartmentId);
                for (int i = 0; i < extRows.Count; i++)
                {
                    var item = extRows[i];
                    string val = item.UseLocalizedValue ? GetLoc(item.ValueText) : item.ValueText;
                    WriteRow(ref rowIndex, GetLoc(item.LabelKey), val, false);
                }
            }

            _visibleRowCount = rowIndex;
            for (int i = rowIndex; i < _rowPool.Count; i++)
                _rowPool[i].gameObject.SetActive(false);

            RefreshControlPanels(snap, isAdminCenter);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_window.transform_content);
        }

        private void RefreshControlPanels(KingdomOverviewSnapshot snap, bool isAdminCenter)
        {
            bool showDev = isAdminCenter && _activeAdminSub == AdminSubPanel.KingdomDevelopment;
            bool showCivil = isAdminCenter && _activeAdminSub == AdminSubPanel.CivilAffairs;
            bool showNoble = isAdminCenter && _activeAdminSub == AdminSubPanel.NoblePolitics;
            bool showAcademy = _activeDepartmentId == KingdomDepartmentIds.CapitalAcademy;
            bool showLibrary = _activeDepartmentId == KingdomDepartmentIds.RoyalLibrary;

            if (_devCurrentRow != null) _devCurrentRow.gameObject.SetActive(showDev);
            if (_devXpBar != null) _devXpBar.Root.SetActive(showDev);
            if (_devOwnedHost != null) _devOwnedHost.gameObject.SetActive(showDev);

            if (showDev)
            {
                RefreshDevelopmentSlotAndOwnedGrid(snap);
            }

            bool hasAcademyOverview = showAcademy && snap.CityResearchStatuses.Count > 0;
            bool hasLibraryOverview = showLibrary && snap.ActiveIntegrations.Count > 0;

            if (_controlsDivider != null)
                _controlsDivider.SetActive(showCivil || showNoble || hasAcademyOverview || hasLibraryOverview);
            if (_civilControlsHost != null) _civilControlsHost.gameObject.SetActive(showCivil);
            if (_nobleControlsHost != null) _nobleControlsHost.gameObject.SetActive(showNoble);
            if (_academyOverviewHost != null) _academyOverviewHost.gameObject.SetActive(hasAcademyOverview);
            if (_libraryOverviewHost != null) _libraryOverviewHost.gameObject.SetActive(hasLibraryOverview);

            if (hasAcademyOverview) RefreshAcademyCityOverview(snap);
            if (hasLibraryOverview) RefreshLibraryIntegrations(snap);

            if (showCivil)
            {
                _policyControlsLabel.font = LocalizedTextManager.current_font;
                string policyMode = GetLoc(snap.ManualPolicyLocked ? "ne2.ui.mode_locked" : "ne2.kingdom.mode_king_auto");
                _policyControlsLabel.text = snap.DirectionPolicyUnlocked
                    ? $"{GetLoc("ne2.civil.switch_policy")} ({policyMode})"
                    : GetLoc("ne2.civil.switch_policy_locked");

                foreach (var pair in _policyChips)
                {
                    bool active = pair.Key == snap.ActiveDirectionPolicy;
                    bool interactable = snap.DirectionPolicyUnlocked || pair.Key == KingdomDirectionPolicy.Balanced;
                    UpdateChip(pair.Value, GetLoc(KingdomAdminLocalization.GetPolicyShortKey(pair.Key)), active, interactable);
                }

                _mobControlsLabel.font = LocalizedTextManager.current_font;
                string mobMode = GetLoc(snap.ManualMobilizationLocked ? "ne2.ui.mode_locked" : "ne2.kingdom.mode_king_auto");
                _mobControlsLabel.text = snap.IsAtWar
                    ? $"{GetLoc("ne2.civil.switch_mobilization")} ({mobMode})"
                    : GetLoc("ne2.civil.switch_mobilization_peace");

                foreach (var pair in _mobChips)
                {
                    bool active = snap.IsAtWar && pair.Key == snap.ActiveMobilizationMode;
                    UpdateChip(pair.Value, GetLoc(KingdomAdminLocalization.GetMobilizationShortKey(pair.Key)), active, snap.IsAtWar);
                }
            }

            if (showNoble)
            {
                _appointControlsLabel.font = LocalizedTextManager.current_font;
                string appointMode = GetLoc(snap.ManualAppointmentLocked ? "ne2.ui.mode_locked" : "ne2.kingdom.mode_king_auto");
                _appointControlsLabel.text = $"{GetLoc("ne2.noble.switch_appointment")} ({appointMode})";
                foreach (var pair in _appointChips)
                {
                    UpdateChip(pair.Value, GetLoc(KingdomAdminLocalization.GetAppointmentKey(pair.Key)),
                        pair.Key == snap.ActiveAppointmentRoute, true);
                }

                _ennobleControlsLabel.font = LocalizedTextManager.current_font;
                string ennobleMode = GetLoc(snap.ManualEnnoblementLocked ? "ne2.ui.mode_locked" : "ne2.kingdom.mode_king_auto");
                _ennobleControlsLabel.text = $"{GetLoc("ne2.noble.switch_ennoblement")} ({ennobleMode})";
                foreach (var pair in _ennobleChips)
                {
                    UpdateChip(pair.Value, GetLoc(KingdomAdminLocalization.GetEnnoblementKey(pair.Key)),
                        pair.Key == snap.ActiveEnnoblementRule, true);
                }
            }
        }

        private static void UpdateChip(OptionChipVisual chip, string text, bool active, bool interactable)
        {
            chip.Button.interactable = interactable;
            chip.Label.font = LocalizedTextManager.current_font;
            chip.Label.text = text;
            if (active)
            {
                chip.Background.color = SubActiveBg;
                chip.Label.color = SubActiveText;
            }
            else if (interactable)
            {
                chip.Background.color = SubInactiveBg;
                chip.Label.color = SubInactiveText;
            }
            else
            {
                chip.Background.color = new Color(0.12f, 0.14f, 0.12f, 0.18f);
                chip.Label.color = new Color(0.55f, 0.57f, 0.52f, 0.72f);
            }
        }

        private void PopulateAdminCenterRows(KingdomOverviewSnapshot snap, ref int idx)
        {
            if (_activeAdminSub == AdminSubPanel.KingdomDevelopment)
            {
                WriteRow(ref idx, GetLoc("ne2.dev.row_last_gain"), snap.DevLastGain.ToString("0.##"), false);
                WriteRow(ref idx, GetLoc("ne2.dev.row_core_pop"), $"{snap.DevCorePop} / {snap.DevTotalPop}", false);
                WriteRow(ref idx, GetLoc("ne2.dev.row_unlocked"), snap.DevUnlockedCount.ToString(), snap.DevUnlockedCount == 0);
                return;
            }

            string kingText = string.IsNullOrEmpty(snap.ChiefAdminName)
                ? GetLoc("ne2.ui.vacant")
                : $"{snap.ChiefAdminName} ({snap.ChiefAdminStewardship})";
            WriteRow(ref idx, GetLoc("ne2.kingdom.row_chief_admin"), kingText, string.IsNullOrEmpty(snap.ChiefAdminName));
            WriteRow(ref idx, GetLoc("ne2.kingdom.row_capital"), string.IsNullOrEmpty(snap.CapitalName) ? GetLoc("ne2.ui.none") : snap.CapitalName, false);

            if (_activeAdminSub == AdminSubPanel.CivilAffairs)
            {
                WriteRow(ref idx, GetLoc("ne2.kingdom.row_scale"), $"{snap.CityCount} / {snap.TotalPopulation}", false);
                WriteRow(ref idx, GetLoc("ne2.kingdom.row_direction_policy"),
                    GetLoc(snap.DirectionPolicyUnlocked ? snap.ActiveDirectionPolicyKey : "ne2.status.locked"),
                    !snap.DirectionPolicyUnlocked);
                WriteRow(ref idx, GetLoc("ne2.civil.row_war_state"),
                    GetLoc(snap.IsAtWar ? "ne2.status.at_war" : "ne2.status.at_peace"), !snap.IsAtWar);
                WriteRow(ref idx, GetLoc("ne2.civil.row_mobilization"),
                    GetLoc(snap.WartimeMobilizationKey), !snap.IsAtWar);
            }
            else
            {
                WriteRow(ref idx, GetLoc("ne2.noble.row_appointment"), GetLoc(snap.AppointmentRouteKey), false);
                string loyaltyModText = snap.GlobalLoyaltyModifier >= 0f
                    ? $"+{snap.GlobalLoyaltyModifier:0}"
                    : snap.GlobalLoyaltyModifier.ToString("0");
                WriteRow(ref idx, GetLoc("ne2.noble.row_loyalty_mod"), loyaltyModText, false);
                WriteRow(ref idx, GetLoc("ne2.dev.row_efficiency"), $"x{snap.AdminEfficiencyMultiplier:0.00}", false);
                WriteRow(ref idx, GetLoc("ne2.noble.row_ennoblement"), GetLoc(snap.EnnoblementRuleKey), false);
                WriteRow(ref idx, GetLoc("ne2.noble.row_clan_count"), snap.ClanCount.ToString(), false);
                string loyaltyText = snap.NonCapitalCityCount > 0
                    ? snap.AverageCityLoyalty.ToString("0.0")
                    : GetLoc("ne2.noble.capital_only");
                WriteRow(ref idx, GetLoc("ne2.noble.row_avg_loyalty"), loyaltyText, snap.NonCapitalCityCount == 0);
            }
        }

        private void RefreshDevelopmentSlotAndOwnedGrid(KingdomOverviewSnapshot snap)
        {
            var devLib = ModClass.I?.KingdomDevLibrary;
            var slotNode = devLib != null && !string.IsNullOrEmpty(snap.DevSlotNodeId)
                ? devLib.Get(snap.DevSlotNodeId)
                : null;

            _devCurrentRow.name_text.font = LocalizedTextManager.current_font;
            _devCurrentRow.value.font = LocalizedTextManager.current_font;
            _devCurrentRow.name_text.text = GetLoc("ne2.dev.row_current_node");
            if (slotNode != null)
            {
                string tierName = GetLoc(KingdomDevNodeAsset.GetTierLocaleKey(slotNode.tier));
                string pathName = slotNode.path != null ? GetLoc(slotNode.path.getLocaleID()) : string.Empty;
                string suffix = string.IsNullOrEmpty(pathName) ? tierName : $"{tierName} · {pathName}";
                _devCurrentRow.value.text = $"{GetLoc(slotNode.getLocaleID())} ({suffix})";
                _devCurrentRow.value.color = _defaultValueColor;
            }
            else
            {
                _devCurrentRow.value.text = GetLoc("ne2.dev.slot_empty");
                _devCurrentRow.value.color = MutedColor;
            }

            if (slotNode != null && snap.DevSlotRequiredXp > 0f)
            {
                _devXpBar.Set(
                    snap.DevSlotXp / snap.DevSlotRequiredXp,
                    $"{Mathf.FloorToInt(snap.DevSlotXp)} / {Mathf.FloorToInt(snap.DevSlotRequiredXp)}");
            }
            else
            {
                _devXpBar.Set(0f, $"{Mathf.FloorToInt(snap.DevSlotXp)} / —");
            }

            // Rebuild 1.0-style tier-grouped acquired development node grid (empty tiers hidden)
            for (int i = _devOwnedHost.childCount - 1; i >= 0; i--)
                Destroy(_devOwnedHost.GetChild(i).gameObject);

            if (snap.OwnedDevNodes.Count == 0)
            {
                _devOwnedHost.gameObject.SetActive(false);
                return;
            }

            _devOwnedHost.gameObject.SetActive(true);
            var tierNodes = new List<KingdomDevNodeAsset>();
            foreach (KingdomDevTier tier in System.Enum.GetValues(typeof(KingdomDevTier)))
            {
                tierNodes.Clear();
                for (int i = 0; i < snap.OwnedDevNodes.Count; i++)
                {
                    if (snap.OwnedDevNodes[i].tier == tier) tierNodes.Add(snap.OwnedDevNodes[i]);
                }
                if (tierNodes.Count == 0) continue;

                var heading = Ne2WindowFactory.CreateStatRow(_devOwnedHost, "Tier_" + tier);
                heading.name_text.font = LocalizedTextManager.current_font;
                heading.value.font = LocalizedTextManager.current_font;
                heading.name_text.text = GetLoc(KingdomDevNodeAsset.GetTierLocaleKey(tier));
                heading.name_text.color = Toolbox.makeColor(KingdomDevNodeAsset.GetTierColorHex(tier));
                heading.value.text = tierNodes.Count.ToString();

                var groupGo = new GameObject("Group_" + tier, typeof(RectTransform), typeof(Image), typeof(GridLayoutGroup), typeof(LayoutElement));
                groupGo.transform.SetParent(_devOwnedHost, false);
                var frameImg = groupGo.GetComponent<Image>();
                if (_rowPrefab != null && _rowPrefab.background != null)
                {
                    frameImg.sprite = _rowPrefab.background.sprite;
                    frameImg.type = _rowPrefab.background.type;
                    frameImg.color = _rowPrefab.even_color;
                }
                frameImg.raycastTarget = false;

                var grid = groupGo.GetComponent<GridLayoutGroup>();
                grid.cellSize = new Vector2(DevNodeCell, DevNodeCell);
                grid.spacing = new Vector2(DevNodeSpacing, DevNodeSpacing);
                grid.childAlignment = TextAnchor.UpperLeft;
                grid.padding = new RectOffset(DevGroupPadding, DevGroupPadding, DevGroupPadding, DevGroupPadding);

                for (int i = 0; i < tierNodes.Count; i++)
                    CreateOwnedDevNodeButton(groupGo.transform, tierNodes[i]);

                float availWidth = Mathf.Max(200f, DesignWidth - 64f);
                int cols = Mathf.Max(1, Mathf.FloorToInt((availWidth - DevGroupPadding * 2f + DevNodeSpacing) / (DevNodeCell + DevNodeSpacing)));
                int rows = Mathf.CeilToInt(tierNodes.Count / (float)cols);
                float h = DevGroupPadding * 2f + rows * DevNodeCell + Mathf.Max(0, rows - 1) * DevNodeSpacing;
                var le = groupGo.GetComponent<LayoutElement>();
                le.minHeight = h;
                le.preferredHeight = h;
            }
        }

        private void CreateOwnedDevNodeButton(Transform parent, KingdomDevNodeAsset node)
        {
            Sprite icon = node.getSprite() ?? SpriteTextureLoader.getSprite("ui/Icons/iconKnowledge");

            if (_nodeButtonPrefab == null) return;

            var button = Instantiate(_nodeButtonPrefab, parent);
            button.name = "DevNode_" + node.id;

            var traitButton = button.GetComponent<CultureTraitButton>();
            if (traitButton != null)
            {
                traitButton.create();
                traitButton.is_editor_button = true;
            }

            var draggable = button.GetComponent<DraggableLayoutElement>();
            if (draggable != null) Destroy(draggable);

            var iconImage = button.Find("TiltEffect/icon")?.GetComponent<Image>();
            if (iconImage != null)
            {
                iconImage.sprite = icon;
                iconImage.color = Color.white;
                iconImage.preserveAspect = true;
            }

            var lockedBg = button.Find("TiltEffect/locked_bg");
            if (lockedBg != null) lockedBg.gameObject.SetActive(false);

            var outline = traitButton?._outline;
            if (outline != null)
            {
                outline.checkInit();
                outline.gameObject.SetActive(true);
                outline._image.color = Toolbox.makeColor(KingdomDevNodeAsset.GetTierColorHex(node.tier));
            }

            var captured = node;
            var tip = button.gameObject.GetComponent<TipButton>() ?? button.gameObject.AddComponent<TipButton>();
            tip.type = DevNodeTooltipId;
            tip.showOnClick = false;
            tip.hoverAction = null;
            tip.setHoverAction(() => Tooltip.show(button.gameObject, DevNodeTooltipId, new TooltipData
            {
                custom_data_string = new CustomDataContainer<string> { ["node_id"] = captured.id }
            }));
        }

        private static void EnsureDevTooltipRegistered()
        {
            if (AssetManager.tooltips == null || AssetManager.tooltips.get(DevNodeTooltipId) != null) return;
            AssetManager.tooltips.add(new TooltipAsset
            {
                id = DevNodeTooltipId,
                prefab_id = "tooltips/tooltip_normal",
                callback = ShowDevNodeTooltip
            });
        }

        private static void ShowDevNodeTooltip(Tooltip pTooltip, string pType, TooltipData pData)
        {
            string nodeId = null;
            pData?.custom_data_string?.TryGetValue("node_id", out nodeId);
            var node = ModClass.I?.KingdomDevLibrary?.Get(nodeId);
            if (node == null) return;

            string tierName = GetLoc(KingdomDevNodeAsset.GetTierLocaleKey(node.tier));
            string pathName = node.path != null ? GetLoc(node.path.getLocaleID()) : string.Empty;
            var sb = new System.Text.StringBuilder();
            sb.Append('[').Append(tierName);
            if (!string.IsNullOrEmpty(pathName)) sb.Append(" · ").Append(pathName);
            sb.Append(']');
            if (node.tags != null && node.tags.Length > 0)
            {
                sb.AppendLine();
                for (int i = 0; i < node.tags.Length; i++)
                {
                    if (i > 0) sb.Append(" / ");
                    sb.Append(GetLoc(node.tags[i].getLocaleID()));
                }
            }
            sb.AppendLine().Append(GetLoc(node.getDescriptionID()));
            pTooltip.setTitle(GetLoc(node.getLocaleID()));
            pTooltip.setDescription(sb.ToString());
        }

        private void PopulateAcademyRows(KingdomOverviewSnapshot snap, ref int idx)
        {
            WriteRow(ref idx, GetLoc("ne2.dept.row_status"),
                GetLoc(snap.AcademyStatusKey),
                !snap.AcademyEstablished);
            WriteRow(ref idx, GetLoc("ne2.academy.row_chief"),
                string.IsNullOrEmpty(snap.ChiefScientistName) ? GetLoc("ne2.ui.vacant_fallback") : snap.ChiefScientistName,
                string.IsNullOrEmpty(snap.ChiefScientistName));
            WriteRow(ref idx, GetLoc("ne2.academy.row_direction"),
                GetLoc(snap.DirectionPolicyUnlocked ? snap.AcademyDirectionKey : "ne2.policy.balanced"),
                !snap.DirectionPolicyUnlocked);
            WriteRow(ref idx, GetLoc("ne2.academy.row_dir_exp_mult"), $"x{snap.DirectionExpMultiplier:0.00}", !snap.AcademyEstablished);
            WriteRow(ref idx, GetLoc("ne2.academy.row_tech_gain_mult"), $"x{snap.TechGainMultiplier:0.00}", !snap.AcademyEstablished);
        }

        private void PopulateLibraryRows(KingdomOverviewSnapshot snap, ref int idx)
        {
            WriteRow(ref idx, GetLoc("ne2.dept.row_status"),
                GetLoc(snap.LibraryEstablished ? "ne2.status.established" : "ne2.status.no_capital_library"),
                !snap.LibraryEstablished);
            WriteRow(ref idx, GetLoc("ne2.library.row_capital_buildings"), snap.CapitalLibraryCount.ToString(), snap.CapitalLibraryCount == 0);
            WriteRow(ref idx, GetLoc("ne2.library.row_chief"),
                string.IsNullOrEmpty(snap.ChiefCulturalOfficerName) ? GetLoc("ne2.ui.vacant_fallback") : snap.ChiefCulturalOfficerName,
                string.IsNullOrEmpty(snap.ChiefCulturalOfficerName));
            WriteRow(ref idx, GetLoc("ne2.library.row_integration_mult"), $"x{snap.IntegrationSpeedMultiplier:0.00}", !snap.LibraryEstablished);
            string spreadVal = snap.LibraryEstablished
                ? $"x{snap.SpreadMultiplier:0.00} ({Mathf.RoundToInt(snap.SpreadStrength * 100f)}%)"
                : $"x{snap.SpreadMultiplier:0.00}";
            WriteRow(ref idx, GetLoc("ne2.library.row_spread_mult"), spreadVal, !snap.LibraryEstablished);
            WriteRow(ref idx, GetLoc("ne2.library.row_loss_mitigation"), $"{Mathf.RoundToInt(snap.DailyLossMitigation * 100f)}%", !snap.LibraryEstablished);
            WriteRow(ref idx, GetLoc("ne2.library.row_recorded_books"), snap.RecordedTechBookCount.ToString(), snap.RecordedTechBookCount == 0);
            WriteRow(ref idx, GetLoc("ne2.library.row_active_integrations"), snap.ActiveIntegrationCount.ToString(), snap.ActiveIntegrationCount == 0);
            WriteRow(ref idx, GetLoc("ne2.library.row_culture_dominant"),
                GetLoc(snap.IsCultureDominant ? "ne2.ui.yes" : "ne2.ui.no"), !snap.IsCultureDominant);
        }

        private void RefreshAcademyCityOverview(KingdomOverviewSnapshot snap)
        {
            for (int i = _academyOverviewHost.childCount - 1; i >= 0; i--)
                Destroy(_academyOverviewHost.GetChild(i).gameObject);

            var heading = Ne2WindowFactory.CreateStatRow(_academyOverviewHost, "AcademyCityOverviewHeading");
            heading.name_text.font = LocalizedTextManager.current_font;
            heading.value.font = LocalizedTextManager.current_font;
            heading.name_text.text = GetLoc("ne2.academy.city_overview_title");
            heading.name_text.color = PrimaryActiveText;
            heading.value.text = snap.CityResearchStatuses.Count.ToString();

            for (int i = 0; i < snap.CityResearchStatuses.Count; i++)
            {
                var city = snap.CityResearchStatuses[i];
                var cityRow = Ne2WindowFactory.CreateStatRow(_academyOverviewHost, "CityOverview_" + city.CityId);
                cityRow.name_text.font = LocalizedTextManager.current_font;
                cityRow.value.font = LocalizedTextManager.current_font;
                string cityTitle = city.IsCapital
                    ? $"{city.CityName} ({GetLoc("ne2.academy.capital_tag")})"
                    : city.CityName;
                cityRow.name_text.text = cityTitle;
                cityRow.value.text = $"{GetLoc("ne2.city_technology.annual_experience")} {city.AnnualExperience:+0.#;-0.#;0} · {GetLoc("ne2.academy.active_techs")} {city.ActiveTechCount}";
                cityRow.value.color = _defaultValueColor;

                for (int s = 0; s < city.Projects.Count; s++)
                {
                    var proj = city.Projects[s];
                    bool active = !string.IsNullOrEmpty(proj.TechnologyId);
                    var slotRow = Ne2WindowFactory.CreateStatRow(_academyOverviewHost, $"CitySlot_{city.CityId}_{s}");
                    slotRow.name_text.font = LocalizedTextManager.current_font;
                    slotRow.value.font = LocalizedTextManager.current_font;
                    slotRow.name_text.text = $"  {GetLoc("ne2.city_technology.project")} {s + 1}";
                    slotRow.value.text = active
                        ? GetLoc("ne2_tech_" + proj.TechnologyId + "_name")
                        : GetLoc("ne2.city_technology.idle");
                    slotRow.value.color = active ? _defaultValueColor : MutedColor;

                    if (active && proj.RequiredExperience > 0f)
                    {
                        var bar = Ne2WindowFactory.CreateResearchBar($"CitySlotBar_{city.CityId}_{s}", _academyOverviewHost, 13f);
                        bar.Set(proj.Experience / proj.RequiredExperience, $"{proj.Experience:0.#} / {proj.RequiredExperience:0.#}");
                    }
                }
            }
        }

        private void RefreshLibraryIntegrations(KingdomOverviewSnapshot snap)
        {
            for (int i = _libraryOverviewHost.childCount - 1; i >= 0; i--)
                Destroy(_libraryOverviewHost.GetChild(i).gameObject);

            var heading = Ne2WindowFactory.CreateStatRow(_libraryOverviewHost, "LibraryIntegrationsHeading");
            heading.name_text.font = LocalizedTextManager.current_font;
            heading.value.font = LocalizedTextManager.current_font;
            heading.name_text.text = GetLoc("ne2.library.integrations_title");
            heading.name_text.color = PrimaryActiveText;
            heading.value.text = snap.ActiveIntegrations.Count.ToString();

            for (int i = 0; i < snap.ActiveIntegrations.Count; i++)
            {
                var job = snap.ActiveIntegrations[i];
                var row = Ne2WindowFactory.CreateStatRow(_libraryOverviewHost, "Integration_" + i);
                row.name_text.font = LocalizedTextManager.current_font;
                row.value.font = LocalizedTextManager.current_font;

                string topic = LM.Has("ne2_codex_" + job.DisplayTopicId + "_name")
                    ? GetLoc("ne2_codex_" + job.DisplayTopicId + "_name")
                    : GetLoc("ne2_tech_" + job.DisplayTopicId + "_name");
                row.name_text.text = topic;
                row.value.text = job.SourceCityName;
                row.value.color = _defaultValueColor;

                if (job.RequiredYears > 0f)
                {
                    var bar = Ne2WindowFactory.CreateResearchBar("IntegrationBar_" + i, _libraryOverviewHost, 13f);
                    bar.Set(job.ProgressYears / job.RequiredYears, $"{job.ProgressYears:0.#} / {job.RequiredYears:0.#}");
                }
            }
        }

        private void RefreshSubButton(AdminSubPanel panel, string key)
        {
            if (!_subButtons.TryGetValue(panel, out var tab)) return;
            bool active = panel == _activeAdminSub;
            tab.Label.font = LocalizedTextManager.current_font;
            tab.Label.text = GetLoc(key);
            tab.Label.color = active ? SubActiveText : SubInactiveText;
            tab.Background.color = active ? SubActiveBg : SubInactiveBg;
            tab.Underline.enabled = active;
        }

        private void WriteRow(ref int index, string label, string val, bool muted)
        {
            while (_rowPool.Count <= index)
                _rowPool.Add(Ne2WindowFactory.CreateStatRow(_rowsHost, "DeptRow_" + _rowPool.Count));

            var row = _rowPool[index++];
            row.gameObject.SetActive(true);
            row.name_text.font = LocalizedTextManager.current_font;
            row.value.font = LocalizedTextManager.current_font;
            row.name_text.text = label;
            row.value.text = val;
            row.value.color = muted ? MutedColor : _defaultValueColor;
        }

        private static string GetLoc(string key) => LM.Has(key) ? LM.Get(key) : key;
    }
}
