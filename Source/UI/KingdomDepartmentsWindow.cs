using System.Collections.Generic;
using NeoModLoader.General;
using NewEra2.Books;
using NewEra2.CityResearch;
using NewEra2.Const;
using NewEra2.KingdomManagement;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Native WorldBox-styled Kingdom Management departments window (Plan 1.2).
    /// </summary>
    public sealed class KingdomDepartmentsWindow : MonoBehaviour
    {
        private const string MgtOptionTooltipId = "ne2_mgt_option";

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
        private int _nativeFontSize = 7;
        private Color _defaultValueColor;

        private Sprite _primarySpriteOn;
        private Sprite _primarySpriteOff;
        private Sprite _innerSlicedSprite;

        private static readonly Color PrimaryActiveTint = Color.white;
        private static readonly Color PrimaryInactiveTint = new Color(0.78f, 0.80f, 0.76f, 1f);
        private static readonly Color PrimaryInactiveText = new Color(0.84f, 0.86f, 0.82f, 1f);

        private static readonly Color BodyPanelTint = new Color(1f, 1f, 1f, 0.42f);
        private static readonly Color SubActiveBg = new Color(1f, 0.96f, 0.82f, 0.45f);
        private static readonly Color SubInactiveBg = new Color(0.15f, 0.17f, 0.15f, 0.25f);
        private static readonly Color SubActiveText = new Color(1f, 0.94f, 0.74f, 1f);
        private static readonly Color SubInactiveText = new Color(0.74f, 0.76f, 0.70f, 1f);
        private static readonly Color SubUnderlineColor = new Color(0.95f, 0.76f, 0.30f, 1f);

        private sealed class OptionChipVisual
        {
            public Button Button;
            public Image Background;
            public Text Label;
            public string MgtNodeId;
        }

        private sealed class PolicyGroupCardVisual
        {
            public GameObject Root;
            public Text TitleText;
            public Text StatusText;
        }

        private sealed class AcademyCardSlotVisual
        {
            public GameObject Root;
            public Image TechIcon;
            public Text LabelText;
            public Text TechText;
            public Ne2ResearchBar ProgressBar;
        }

        private sealed class AcademyCityCardVisual
        {
            public long CityId;
            public GameObject Root;
            public Text CityNameText;
            public Text MetaText;
            public RectTransform SlotsHost;
            public readonly List<AcademyCardSlotVisual> Slots = new List<AcademyCardSlotVisual>();
        }

        private RectTransform _deptBar;
        private RectTransform _bodyPanel;
        private Ne2OfficerHeader _officerHeader;
        private RectTransform _subBar;
        private GameObject _subDivider;
        private RectTransform _rowsHost;
        private RectTransform _academyOverviewHost;
        private Ne2StoneBanner _academyBanner;
        private RectTransform _royalBookshelfHost;
        private Ne2StoneBanner _royalBookshelfBanner;
        private Transform _royalBooksGrid;
        private ObjectPoolGenericMono<CultureBookButton> _royalBooksPool;
        private Text _royalBooksEmptyText;
        private readonly List<Book> _royalBooksBound = new List<Book>();
        private readonly List<Book> _royalBooksLive = new List<Book>();
        private RectTransform _libraryOverviewHost;
        private Ne2StoneBanner _libraryJobsBanner;
        private KeyValueField _rowPrefab;
        private GameObject _controlsDivider;
        private RectTransform _policyControlsHost;
        private PolicyGroupCardVisual _policyGroupCard;
        private PolicyGroupCardVisual _appointGroupCard;
        private PolicyGroupCardVisual _ennobleGroupCard;

        private readonly Dictionary<string, PrimaryTabVisual> _deptButtons = new Dictionary<string, PrimaryTabVisual>();
        private readonly Dictionary<AdminSubPanel, SubTabVisual> _subButtons = new Dictionary<AdminSubPanel, SubTabVisual>();
        private readonly Dictionary<KingdomDirectionPolicy, OptionChipVisual> _policyChips = new Dictionary<KingdomDirectionPolicy, OptionChipVisual>();
        private readonly Dictionary<AppointmentRoute, OptionChipVisual> _appointChips = new Dictionary<AppointmentRoute, OptionChipVisual>();
        private readonly Dictionary<EnnoblementRule, OptionChipVisual> _ennobleChips = new Dictionary<EnnoblementRule, OptionChipVisual>();
        private readonly List<KeyValueField> _rowPool = new List<KeyValueField>();
        private float _nextAffairsRefresh;
        private readonly List<KeyValueField> _academyRowPool = new List<KeyValueField>();
        private readonly List<Ne2ResearchBar> _academyBarPool = new List<Ne2ResearchBar>();
        private readonly List<AcademyCityCardVisual> _academyCardPool = new List<AcademyCityCardVisual>();
        private readonly List<CityResearchStatusSnapshot> _otherCitiesScratch = new List<CityResearchStatusSnapshot>(16);
        private readonly List<KeyValueField> _libraryRowPool = new List<KeyValueField>();
        private readonly List<Ne2ResearchBar> _libraryBarPool = new List<Ne2ResearchBar>();

        private Kingdom _targetKingdom;
        private string _activeDepartmentId = KingdomDepartmentIds.AdminCenter;
        private AdminSubPanel _activeAdminSub = AdminSubPanel.PolicyAndOfficials;
        private int _visibleRowCount;

        internal string ActiveDepartmentId => _activeDepartmentId;
        internal AdminSubPanel ActiveAdminSub => _activeAdminSub;
        internal int VisibleRowCount => _visibleRowCount;
        internal bool IsHeaderActive => _officerHeader != null && _officerHeader.Root.activeSelf;

        internal static void Open(Kingdom kingdom, string initialDepartmentId = KingdomDepartmentIds.AdminCenter)
        {
            if (kingdom == null || kingdom.isRekt()) return;
            if (Instance == null) Create();
            Instance._targetKingdom = kingdom;
            if (!string.IsNullOrEmpty(initialDepartmentId))
                Instance._activeDepartmentId = initialDepartmentId;
            bool wasActive = Instance.isActiveAndEnabled;
            ScrollWindow.showWindow(Ne2Const.KingdomDepartmentsWindowId);
            if (wasActive || !Instance.isActiveAndEnabled) Instance.Refresh();
        }

        internal void SelectDepartment(string departmentId)
        {
            if (string.IsNullOrEmpty(departmentId)) return;
            Tooltip.hideTooltipNow();
            _activeDepartmentId = departmentId;
            Refresh();
        }

        internal void SelectAdminSubPanel(AdminSubPanel subPanel)
        {
            Tooltip.hideTooltipNow();
            if (subPanel == AdminSubPanel.History)
            {
                Ne2HistoryLedgerWindow.OpenScope(NewEra2.History.Ne2HistoryEntityType.Kingdom, _targetKingdom?.getID() ?? -1L);
                return;
            }
            _activeDepartmentId = KingdomDepartmentIds.AdminCenter;
            _activeAdminSub = subPanel;
            Refresh();
        }

        private static void Create()
        {
            var window = Ne2WindowFactory.CreatePortraitWindow(Ne2Const.KingdomDepartmentsWindowId, "kingdom", "iconCrown");

            var inst = window.gameObject.AddComponent<KingdomDepartmentsWindow>();
            Instance = inst;
            inst._window = window;

            var rowSample = Ne2WindowFactory.GetStatRowPrefab();
            inst._rowPrefab = rowSample;
            inst._nativeFontSize = rowSample.name_text.fontSize;
            inst._defaultValueColor = rowSample.value.color;
            inst._primarySpriteOff = SpriteTextureLoader.getSprite("ui/tab_button_sort");
            inst._primarySpriteOn = SpriteTextureLoader.getSprite("ui/tab_button_sort_selected") ?? inst._primarySpriteOff;
            inst._innerSlicedSprite = SpriteTextureLoader.getSprite("ui/special/windowInnerSliced");

            EnsureMgtTooltipRegistered();
            inst.BuildLayout(window);


            ScrollWindow._all_windows[Ne2Const.KingdomDepartmentsWindowId] = window;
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
            vLayout.padding = new RectOffset(4, 4, 4, 8);
            vLayout.spacing = 4f;
            vLayout.childControlWidth = true;
            vLayout.childForceExpandWidth = true;
            vLayout.childControlHeight = true;
            vLayout.childForceExpandHeight = false;

            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // 1. Primary top-level department bar (sits outside the recessed department body)
            _deptBar = CreateHorizontalBar("DepartmentBar", content, 30f, 3f);
            RebuildDepartmentButtons();

            // 2. Recessed native inner container for the active department's header, sub-tabs, and content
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

            _officerHeader = Ne2WindowFactory.CreateOfficerHeader(_bodyPanel, _nativeFontSize, "DepartmentOfficerHeader", stackMetrics: true);

            // 2a. Secondary Admin Center sub-panel strip (visually recessed inside body panel)
            _subBar = CreateHorizontalBar("AdminSubBar", _bodyPanel, 22f, 3f);
            var subBarLayout = _subBar.GetComponent<HorizontalLayoutGroup>();
            subBarLayout.padding = new RectOffset(2, 2, 0, 0);
            AddSubButton(AdminSubPanel.PolicyAndOfficials, "ne2.admin.sub_policy_officials");
            AddSubButton(AdminSubPanel.Affairs, "ne2.admin.sub_affairs");
            AddSubButton(AdminSubPanel.History, "ne2.admin.sub_history");

            // 2b. Thin pixel divider separating secondary sub-navigation from data body
            _subDivider = Ne2WindowFactory.CreateDivider(_bodyPanel, "SubDivider");

            // 2c. Extension-department KeyValueFieldStats host (hidden for 3 core departments which use visual cards/headers)
            _rowsHost = Ne2WindowFactory.CreateRect("RowsHost", _bodyPanel);
            var rowsLayout = _rowsHost.gameObject.AddComponent<VerticalLayoutGroup>();
            rowsLayout.spacing = 2f;
            rowsLayout.padding = new RectOffset(0, 0, 1, 0);
            rowsLayout.childControlWidth = true;
            rowsLayout.childForceExpandWidth = true;
            rowsLayout.childControlHeight = true;
            rowsLayout.childForceExpandHeight = false;

            _controlsDivider = Ne2WindowFactory.CreateDivider(_bodyPanel, "ControlsDivider");

            BuildPolicyAndOfficialsControls(_bodyPanel);

            _academyOverviewHost = CreateVerticalHost("AcademyCityOverviewHost", _bodyPanel, 3f);
            _academyBanner = Ne2WindowFactory.CreateStoneBanner(_academyOverviewHost, "AcademyBanner", _nativeFontSize, "ui/Icons/iconKnowledge");

            BuildRoyalBookshelf(_bodyPanel);

            _libraryOverviewHost = CreateVerticalHost("LibraryIntegrationsHost", _bodyPanel, 3f);
            _libraryJobsBanner = Ne2WindowFactory.CreateStoneBanner(_libraryOverviewHost, "LibraryJobsBanner", _nativeFontSize, "ui/Icons/iconBooks");
        }

        private void BuildRoyalBookshelf(Transform parent)
        {
            _royalBookshelfHost = CreateVerticalHost("RoyalBookshelfHost", parent, 3f);
            _royalBookshelfBanner = Ne2WindowFactory.CreateStoneBanner(_royalBookshelfHost, "RoyalBooksBanner", _nativeFontSize, "ui/Icons/iconBooks");

            var gridGo = new GameObject("RoyalBooksGrid", typeof(RectTransform), typeof(Image), typeof(GridLayoutGroup));
            gridGo.transform.SetParent(_royalBookshelfHost, false);
            var bg = gridGo.GetComponent<Image>();
            bg.sprite = _innerSlicedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, 0.45f);
            bg.raycastTarget = false;

            var grid = gridGo.GetComponent<GridLayoutGroup>();
            grid.padding = new RectOffset(6, 6, 5, 5);
            grid.spacing = new Vector2(4f, 4f);
            grid.cellSize = new Vector2(28f, 34f);
            grid.childAlignment = TextAnchor.UpperLeft;

            _royalBooksGrid = gridGo.transform;
            var bookPrefab = Resources.Load<CultureBookButton>("ui/PrefabBook");
            if (bookPrefab != null)
                _royalBooksPool = new ObjectPoolGenericMono<CultureBookButton>(bookPrefab, _royalBooksGrid);

            _royalBooksEmptyText = Ne2WindowFactory.CreateText("RoyalBooksEmpty", _royalBookshelfHost, Mathf.Max(6, _nativeFontSize - 1), Ne2WindowFactory.MutedColor, TextAnchor.MiddleCenter);
            var eLe = _royalBooksEmptyText.gameObject.AddComponent<LayoutElement>();
            eLe.minHeight = 16f;
            eLe.preferredHeight = 16f;
            _royalBooksEmptyText.gameObject.SetActive(false);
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

        private void BuildPolicyAndOfficialsControls(Transform parent)
        {
            _policyControlsHost = CreateControlsContainer("PolicyControlsHost", parent);

            _policyGroupCard = CreatePolicyGroupCard("PolicyGroupCard", _policyControlsHost, "ui/Icons/iconCulture", out var policyBody);
            var policyRow = CreateHorizontalBar("PolicyChips", policyBody, 16f, 3f);
            var secondPolicyRow = CreateHorizontalBar("PolicyChipsSecond", policyBody, 16f, 3f);
            foreach (var pair in new[]
            {
                (KingdomDirectionPolicy.Balanced, "mgt_dir_balanced"),
                (KingdomDirectionPolicy.Science, "mgt_dir_knowledge"),
                (KingdomDirectionPolicy.Industry, "mgt_dir_industry"),
                (KingdomDirectionPolicy.Governance, "mgt_dir_governance"),
                (KingdomDirectionPolicy.Military, "mgt_dir_military")
            })
            {
                var captured = pair.Item1;
                var row = _policyChips.Count < 3 ? policyRow : secondPolicyRow;
                _policyChips[captured] = CreateOptionChip("Policy_" + captured, row, () =>
                {
                    if (_targetKingdom == null || ModClass.I?.KingdomAdminSystem == null) return;
                    if (ModClass.I.KingdomAdminSystem.TrySetDirectionPolicy(_targetKingdom, captured, Date.getCurrentYear(), byPlayer: true))
                        Refresh();
                }, pair.Item2);
            }

            _appointGroupCard = CreatePolicyGroupCard("AppointGroupCard", _policyControlsHost, "ui/Icons/iconCrown", out var appointBody);
            var appointRow = CreateHorizontalBar("AppointChips", appointBody, 22f, 3f);
            foreach (var pair in new[]
            {
                (AppointmentRoute.RoyalFirst, "mgt_app_royal"),
                (AppointmentRoute.ClanRecommendation, "mgt_app_clan"),
                (AppointmentRoute.MeritExam, "mgt_app_merit")
            })
            {
                var captured = pair.Item1;
                _appointChips[captured] = CreateOptionChip("Appoint_" + captured, appointRow, () =>
                {
                    if (_targetKingdom == null || ModClass.I?.KingdomAdminSystem == null) return;
                    if (ModClass.I.KingdomAdminSystem.TrySetAppointmentRoute(_targetKingdom, captured, byPlayer: true))
                        Refresh();
                }, pair.Item2);
            }

            _ennobleGroupCard = CreatePolicyGroupCard("EnnobleGroupCard", _policyControlsHost, "ui/Icons/iconClan", out var ennobleBody);
            var ennobleRow = CreateHorizontalBar("EnnobleChips", ennobleBody, 22f, 3f);
            foreach (var pair in new[]
            {
                (EnnoblementRule.None, "mgt_enn_none"),
                (EnnoblementRule.OnAppointment, "mgt_enn_appoint"),
                (EnnoblementRule.OnTenure, "mgt_enn_tenure")
            })
            {
                var captured = pair.Item1;
                _ennobleChips[captured] = CreateOptionChip("Ennoble_" + captured, ennobleRow, () =>
                {
                    if (_targetKingdom == null || ModClass.I?.KingdomAdminSystem == null) return;
                    if (ModClass.I.KingdomAdminSystem.TrySetEnnoblementRule(_targetKingdom, captured))
                        Refresh();
                }, pair.Item2);
            }
        }

        private PolicyGroupCardVisual CreatePolicyGroupCard(string name, Transform parent, string iconPath, out Transform body)
        {
            var card = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
            card.transform.SetParent(parent, false);
            var bg = card.GetComponent<Image>();
            bg.sprite = _innerSlicedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, 0.48f);
            bg.raycastTarget = false;

            var v = card.GetComponent<VerticalLayoutGroup>();
            v.padding = new RectOffset(6, 6, 4, 5);
            v.spacing = 3f;
            v.childControlWidth = true;
            v.childForceExpandWidth = true;
            v.childControlHeight = true;
            v.childForceExpandHeight = false;

            var header = Ne2WindowFactory.CreateRect("Header", card.transform);
            var h = header.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 4f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childForceExpandWidth = false;
            h.childControlHeight = true;
            h.childForceExpandHeight = false;
            var hLe = header.gameObject.AddComponent<LayoutElement>();
            hLe.minHeight = 13f;

            var icon = Ne2WindowFactory.CreateImage("Icon", header);
            icon.preserveAspect = true;
            icon.sprite = Ne2WindowFactory.LoadIconSprite(iconPath);
            icon.gameObject.SetActive(icon.sprite != null);
            var iLe = icon.gameObject.AddComponent<LayoutElement>();
            iLe.minWidth = 12f;
            iLe.preferredWidth = 12f;
            iLe.minHeight = 12f;
            iLe.preferredHeight = 12f;

            var title = Ne2WindowFactory.CreateText("Title", header, Mathf.Max(6, _nativeFontSize - 1), new Color(0.88f, 0.91f, 0.85f, 1f), TextAnchor.MiddleLeft);
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            var tLe = title.gameObject.AddComponent<LayoutElement>();
            tLe.flexibleWidth = 1f;
            tLe.minHeight = 12f;

            var status = Ne2WindowFactory.CreateText("Status", header, Mathf.Max(5, _nativeFontSize - 1), Ne2WindowFactory.MutedColor, TextAnchor.MiddleRight);
            var sLe = status.gameObject.AddComponent<LayoutElement>();
            sLe.minHeight = 12f;

            body = card.transform;
            return new PolicyGroupCardVisual
            {
                Root = card,
                TitleText = title,
                StatusText = status
            };
        }

        private static RectTransform CreateControlsContainer(string name, Transform parent)
        {
            var host = Ne2WindowFactory.CreateRect(name, parent);
            var layout = host.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4f;
            layout.padding = new RectOffset(0, 0, 1, 0);
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            return host;
        }

        private OptionChipVisual CreateOptionChip(string name, Transform parent, UnityEngine.Events.UnityAction onClick, string mgtNodeId)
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

            var visual = new OptionChipVisual { Button = btn, Background = bg, Label = label, MgtNodeId = mgtNodeId };
            if (!string.IsNullOrEmpty(mgtNodeId))
            {
                var tip = go.AddComponent<TipButton>();
                tip.type = MgtOptionTooltipId;
                tip.showOnClick = false;
                tip.hoverAction = null;
                tip.setHoverAction(() =>
                {
                    Tooltip.show(go, MgtOptionTooltipId, new TooltipData
                    {
                        custom_data_string = new CustomDataContainer<string> { ["mgt_id"] = mgtNodeId }
                    });
                });
            }
            return visual;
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
            var layout = inner.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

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

            var label = Ne2WindowFactory.CreateText("Label", inner, _nativeFontSize, PrimaryInactiveText, TextAnchor.MiddleCenter);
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
            Ne2WindowFactory.FitPortrait((RectTransform)transform);
            if (_targetKingdom == null || _targetKingdom.isRekt())
                _targetKingdom = SelectedMetas.selected_kingdom;
            Refresh();
        }

        private void Update()
        {
            if (_activeDepartmentId != KingdomDepartmentIds.AdminCenter || _activeAdminSub != AdminSubPanel.Affairs
                || Time.unscaledTime < _nextAffairsRefresh || _targetKingdom == null || _targetKingdom.isRekt()) return;
            RefreshAffairs();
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
                tab.Label.color = active ? Ne2WindowFactory.GoldAccentColor : PrimaryInactiveText;
                if (tab.Icon != null)
                    tab.Icon.color = active ? Color.white : new Color(0.82f, 0.84f, 0.80f, 0.9f);
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)tab.Label.transform.parent);
            }

            bool isAdminCenter = _activeDepartmentId == KingdomDepartmentIds.AdminCenter;
            _subBar.gameObject.SetActive(isAdminCenter);
            if (_subDivider != null) _subDivider.SetActive(isAdminCenter);
            if (isAdminCenter)
            {
                RefreshSubButton(AdminSubPanel.PolicyAndOfficials, "ne2.admin.sub_policy_officials");
                RefreshSubButton(AdminSubPanel.Affairs, "ne2.admin.sub_affairs");
                RefreshSubButton(AdminSubPanel.History, "ne2.admin.sub_history");
            }

            var snap = mod.KingdomDepartmentProvider.BuildSnapshot(_targetKingdom);
            RefreshOfficerHeader(snap);

            int rowIndex = 0;
            if (isAdminCenter && _activeAdminSub == AdminSubPanel.Affairs)
            {
                RefreshAffairs();
                RefreshControlPanels(snap, true);
                return;
            }
            bool isExtension = _activeDepartmentId != KingdomDepartmentIds.AdminCenter
                && _activeDepartmentId != KingdomDepartmentIds.CapitalAcademy
                && _activeDepartmentId != KingdomDepartmentIds.RoyalLibrary;

            if (isExtension)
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
            if (_rowsHost != null) _rowsHost.gameObject.SetActive(rowIndex > 0);
            for (int i = rowIndex; i < _rowPool.Count; i++)
                _rowPool[i].gameObject.SetActive(false);

            RefreshControlPanels(snap, isAdminCenter);
            LayoutRebuilder.ForceRebuildLayoutImmediate(_window.transform_content);
        }

        private void RefreshOfficerHeader(KingdomOverviewSnapshot snap)
        {
            if (_officerHeader == null || _targetKingdom == null) return;
            var adminState = ModClass.I?.KingdomAdminManager?.Get(_targetKingdom);
            string kColor = _targetKingdom.getColor()?.color_text ?? "#FFEFC2";

            if (_activeDepartmentId == KingdomDepartmentIds.AdminCenter)
            {
                var king = _targetKingdom.king != null && !_targetKingdom.king.isRekt() ? _targetKingdom.king : null;
                string chiefVal = king != null
                    ? $"{Toolbox.coloredText(king.getName(), kColor)} ({king.stewardship})"
                    : GetLoc("ne2.ui.vacant");
                string capName = string.IsNullOrEmpty(snap.CapitalName) ? GetLoc("ne2.ui.none") : snap.CapitalName;
                string warStr = GetLoc(snap.IsAtWar ? "ne2.status.at_war" : "ne2.status.at_peace");
                string loyaltyMod = snap.GlobalLoyaltyModifier >= 0f
                    ? $"+{snap.GlobalLoyaltyModifier:0}"
                    : snap.GlobalLoyaltyModifier.ToString("0");
                Color loyaltyCol = snap.GlobalLoyaltyModifier < 0f ? Ne2WindowFactory.AlertColor : Ne2WindowFactory.GoldAccentColor;

                _officerHeader.Bind(
                    king,
                    $"{GetLoc("ne2.kingdom.row_chief_admin")} · {chiefVal}",
                    $"{capName} · {snap.CityCount} / {snap.TotalPopulation} · {warStr}",
                    ("ui/Icons/iconCrown", $"x{snap.AdminEfficiencyMultiplier:0.00}", Ne2WindowFactory.GoldAccentColor, "ne2.dev.row_efficiency", string.Empty),
                    ("ui/Icons/iconClan", loyaltyMod, loyaltyCol, "ne2.noble.row_loyalty_mod", string.Empty));
                _officerHeader.Root.SetActive(true);
            }
            else if (_activeDepartmentId == KingdomDepartmentIds.CapitalAcademy)
            {
                var sci = adminState != null
                    ? KingdomAdminSystem.ResolveLivingOfficer(_targetKingdom, adminState.ChiefScientistActorId)
                    : null;
                string sciVal = sci != null
                    ? $"{Toolbox.coloredText(sci.getName(), kColor)} ({sci.intelligence})"
                    : GetLoc("ne2.ui.vacant_fallback");
                string dirLabel = GetLoc(snap.DirectionPolicyUnlocked ? snap.AcademyDirectionKey : "ne2.policy.balanced");

                _officerHeader.Bind(
                    sci,
                    $"{GetLoc("ne2.academy.row_chief")} · {sciVal}",
                    $"{GetLoc(snap.AcademyStatusKey)} · {dirLabel}",
                    ("ui/Icons/iconKnowledge", $"x{snap.DirectionExpMultiplier:0.00}", new Color(0.56f, 0.88f, 1f, 1f), "ne2.academy.row_dir_exp_mult", string.Empty),
                    ("ui/Icons/iconFavoriteStar", $"x{snap.TechGainMultiplier:0.00}", new Color(0.62f, 0.90f, 0.56f, 1f), "ne2.academy.row_tech_gain_mult", string.Empty));
                _officerHeader.Root.SetActive(true);
            }
            else if (_activeDepartmentId == KingdomDepartmentIds.RoyalLibrary)
            {
                var cul = adminState != null
                    ? KingdomAdminSystem.ResolveLivingOfficer(_targetKingdom, adminState.ChiefCulturalOfficerActorId)
                    : null;
                string culVal = cul != null
                    ? $"{Toolbox.coloredText(cul.getName(), kColor)} ({cul.intelligence}/{cul.diplomacy})"
                    : GetLoc("ne2.ui.vacant_fallback");
                string domStar = snap.IsCultureDominant ? " ★" : string.Empty;
                string libStatus = GetLoc(snap.LibraryEstablished ? "ne2.status.established" : "ne2.status.no_capital_library");

                _officerHeader.Bind(
                    cul,
                    $"{GetLoc("ne2.library.row_chief")} · {culVal}{domStar}",
                    $"{libStatus} · {GetLoc("ne2.library.row_capital_buildings")} {snap.CapitalLibraryCount}",
                    ("ui/Icons/iconBooks", $"x{snap.IntegrationSpeedMultiplier:0.00}", new Color(0.56f, 0.88f, 1f, 1f), "ne2.library.row_integration_mult", string.Empty),
                    ("ui/Icons/iconCulture", $"{Mathf.RoundToInt(snap.SpreadStrength * 100f)}%", new Color(0.62f, 0.90f, 0.56f, 1f), "ne2.library.row_spread_mult", string.Empty),
                    ("ui/Icons/iconHealth", $"{Mathf.RoundToInt(snap.DailyLossMitigation * 100f)}%", Ne2WindowFactory.GoldAccentColor, "ne2.library.row_loss_mitigation", string.Empty));
                _officerHeader.Root.SetActive(true);
            }
            else
            {
                _officerHeader.Root.SetActive(false);
            }
        }

        private void RefreshControlPanels(KingdomOverviewSnapshot snap, bool isAdminCenter)
        {
            bool showPolicy = isAdminCenter && _activeAdminSub == AdminSubPanel.PolicyAndOfficials;
            bool showAcademy = _activeDepartmentId == KingdomDepartmentIds.CapitalAcademy;
            bool showLibrary = _activeDepartmentId == KingdomDepartmentIds.RoyalLibrary;

            bool hasAcademyOverview = showAcademy && snap.CityResearchStatuses.Count > 0;
            bool hasLibraryOverview = showLibrary && snap.ActiveIntegrations.Count > 0;

            if (_controlsDivider != null) _controlsDivider.SetActive(false);
            if (_policyControlsHost != null) _policyControlsHost.gameObject.SetActive(showPolicy);
            if (_academyOverviewHost != null) _academyOverviewHost.gameObject.SetActive(hasAcademyOverview);
            if (_royalBookshelfHost != null) _royalBookshelfHost.gameObject.SetActive(showLibrary);
            if (_libraryOverviewHost != null) _libraryOverviewHost.gameObject.SetActive(hasLibraryOverview);

            if (hasAcademyOverview) RefreshAcademyCityOverview(snap);
            if (showLibrary) RefreshRoyalBookshelf();
            if (hasLibraryOverview) RefreshLibraryIntegrations(snap);

            var adminSys = ModClass.I?.KingdomAdminSystem;

            if (showPolicy)
            {
                bool policyPaused = snap.ManualPolicyLocked && snap.LockedPolicy != snap.ActiveDirectionPolicy;
                bool routePaused = snap.ManualAppointmentLocked && snap.LockedRoute != snap.ActiveAppointmentRoute;
                BindPolicyGroupCard(
                    _policyGroupCard,
                    GetLoc("ne2_mgt_group_direction_policy"),
                    policyPaused ? string.Format(GetLoc("ne2.kingdom.pending_lock"), GetLoc(KingdomAdminLocalization.GetPolicyShortKey(snap.LockedPolicy)))
                        : snap.DirectionPolicyUnlocked || snap.ManualPolicyLocked
                        ? GetLoc(snap.ManualPolicyLocked ? "ne2.ui.mode_locked" : "ne2.kingdom.mode_king_auto")
                        : GetLoc(snap.CityCount < KingdomAdminSystem.DirectionPolicyCityThreshold
                            ? "ne2.status.locked" : "ne2.status.needs_office"),
                    snap.ManualPolicyLocked);

                foreach (var pair in _policyChips)
                {
                    bool active = pair.Key == snap.ActiveDirectionPolicy;
                    bool interactable = snap.DirectionPolicyUnlocked || pair.Key == KingdomDirectionPolicy.Balanced
                        || policyPaused && pair.Key == snap.LockedPolicy;
                    UpdateChip(pair.Value, GetLoc(KingdomAdminLocalization.GetPolicyShortKey(pair.Key)), active, interactable);
                }

                BindPolicyGroupCard(
                    _appointGroupCard,
                    GetLoc("ne2_mgt_group_appointment_route"),
                    routePaused ? string.Format(GetLoc("ne2.kingdom.pending_lock"), GetLoc(KingdomAdminLocalization.GetAppointmentKey(snap.LockedRoute)))
                        : GetLoc(snap.ManualAppointmentLocked ? "ne2.ui.mode_locked" : "ne2.kingdom.mode_king_auto"),
                    snap.ManualAppointmentLocked);
                foreach (var pair in _appointChips)
                {
                    bool unlocked = adminSys == null || adminSys.IsAppointmentUnlocked(_targetKingdom, pair.Key);
                    UpdateChip(pair.Value, GetLoc(KingdomAdminLocalization.GetAppointmentKey(pair.Key)),
                        pair.Key == snap.ActiveAppointmentRoute, unlocked || routePaused && pair.Key == snap.LockedRoute);
                }

                BindPolicyGroupCard(
                    _ennobleGroupCard,
                    GetLoc("ne2_mgt_group_ennoblement_rule"),
                    GetLoc(snap.ManualEnnoblementLocked ? "ne2.ui.mode_locked" : "ne2.kingdom.mode_king_auto"),
                    snap.ManualEnnoblementLocked);
                foreach (var pair in _ennobleChips)
                {
                    UpdateChip(pair.Value, GetLoc(KingdomAdminLocalization.GetEnnoblementKey(pair.Key)),
                        pair.Key == snap.ActiveEnnoblementRule, true);
                }
            }
        }

        private static void BindPolicyGroupCard(PolicyGroupCardVisual card, string title, string status, bool lockedByPlayer)
        {
            if (card == null) return;
            card.TitleText.font = LocalizedTextManager.current_font;
            card.TitleText.text = title;
            card.StatusText.font = LocalizedTextManager.current_font;
            card.StatusText.text = status;
            card.StatusText.color = lockedByPlayer ? Ne2WindowFactory.GoldAccentColor : Ne2WindowFactory.MutedColor;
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

        private static void EnsureMgtTooltipRegistered()
        {
            if (AssetManager.tooltips == null || AssetManager.tooltips.get(MgtOptionTooltipId) != null) return;
            AssetManager.tooltips.add(new TooltipAsset
            {
                id = MgtOptionTooltipId,
                prefab_id = "tooltips/tooltip_normal",
                callback = ShowMgtOptionTooltip
            });
        }

        private static void ShowMgtOptionTooltip(Tooltip pTooltip, string pType, TooltipData pData)
        {
            string mgtId = null;
            pData?.custom_data_string?.TryGetValue("mgt_id", out mgtId);
            var mod = ModClass.I;
            var mgtNode = mod?.KingdomMgtLibrary?.Get(mgtId);
            if (mgtNode == null) return;

            var sb = new System.Text.StringBuilder();
            sb.Append(GetLoc(mgtNode.DescKey));
            if (mgtId.StartsWith("mgt_dir_", System.StringComparison.Ordinal) && mgtId != "mgt_dir_balanced")
                sb.AppendLine().Append(string.Format(GetLoc("ne2.admin.topic_weight"), KingdomInstitutionsSystem.FocusedTopicWeight));
            if (mgtNode.RequirementCivIds.Count > 0)
            {
                sb.AppendLine().Append(GetLoc("ne2.ui.req_category")).Append(": ");
                bool first = true;
                for (int i = 0; i < mgtNode.RequirementCivIds.Count; i++)
                {
                    var civ = mod.CivNodeLibrary?.Get(mgtNode.RequirementCivIds[i]);
                    if (civ == null) continue;
                    if (!first) sb.Append(" · ");
                    first = false;
                    sb.Append(GetLoc(civ.NameKey));
                }
            }
            pTooltip.setTitle(GetLoc(mgtNode.NameKey));
            pTooltip.setDescription(sb.ToString());
        }

        private void RefreshRoyalBookshelf()
        {
            if (_royalBookshelfHost == null || _royalBookshelfBanner == null) return;

            _royalBooksLive.Clear();
            var capital = _targetKingdom?.capital;
            var booksSys = ModClass.I?.CityBooks;
            if (capital != null && !capital.isRekt() && booksSys != null && World.world?.books != null)
            {
                var localBooks = booksSys.GetBooks(capital, BookSection.Local);
                for (int i = 0; i < localBooks.Count; i++)
                {
                    long nativeId = localBooks[i].NativeBookId;
                    if (nativeId < 0) continue;
                    var entity = World.world.books.get(nativeId);
                    if (entity != null && !entity.isRekt())
                        _royalBooksLive.Add(entity);
                }
            }

            _royalBookshelfBanner.Set(GetLoc("ne2.library.row_recorded_books"), _royalBooksLive.Count.ToString(), "ui/Icons/iconBooks");

            bool changed = _royalBooksBound.Count != _royalBooksLive.Count;
            for (int i = 0; !changed && i < _royalBooksLive.Count; i++)
                changed = !ReferenceEquals(_royalBooksBound[i], _royalBooksLive[i]);

            if (changed && _royalBooksPool != null)
            {
                _royalBooksPool.clear();
                for (int i = 0; i < _royalBooksLive.Count; i++)
                {
                    var btn = _royalBooksPool.getNext();
                    btn.create();
                    btn.load(_royalBooksLive[i]);
                }
                _royalBooksBound.Clear();
                _royalBooksBound.AddRange(_royalBooksLive);
            }

            bool hasBooks = _royalBooksLive.Count > 0;
            if (_royalBooksGrid != null) _royalBooksGrid.gameObject.SetActive(hasBooks);
            if (_royalBooksEmptyText != null)
            {
                _royalBooksEmptyText.font = LocalizedTextManager.current_font;
                _royalBooksEmptyText.text = GetLoc("ne2.ui.none");
                _royalBooksEmptyText.gameObject.SetActive(!hasBooks);
            }
        }

        private void RefreshAcademyCityOverview(KingdomOverviewSnapshot snap)
        {
            int rowCursor = 0;
            int barCursor = 0;
            int siblingCursor = 0;

            if (_academyBanner != null)
            {
                _academyBanner.Root.transform.SetSiblingIndex(siblingCursor++);
                _academyBanner.Set(GetLoc("ne2.academy.city_overview_title"), snap.CityResearchStatuses.Count.ToString(), "ui/Icons/iconKnowledge");
            }

            _otherCitiesScratch.Clear();

            // 1. Capital renders first as a full-width horizontal strip + full-width progress bar(s)
            for (int i = 0; i < snap.CityResearchStatuses.Count; i++)
            {
                var city = snap.CityResearchStatuses[i];
                if (!city.IsCapital)
                {
                    _otherCitiesScratch.Add(city);
                    continue;
                }

                var cityRow = AcquirePooledRow(_academyOverviewHost, _academyRowPool, ref rowCursor, "AcademyRow_");
                cityRow.transform.SetSiblingIndex(siblingCursor++);
                string cityTitle = $"{city.CityName} ({GetLoc("ne2.academy.capital_tag")})";
                Ne2WindowFactory.BindStatRow(
                    cityRow,
                    cityTitle,
                    $"{GetLoc("ne2.academy.active_techs")} {city.ActiveTechCount}",
                    _defaultValueColor,
                    "ui/Icons/iconCrown");
                cityRow.name_text.color = SubActiveText;

                var annualRow = AcquirePooledRow(_academyOverviewHost, _academyRowPool, ref rowCursor, "AcademyRow_");
                annualRow.transform.SetSiblingIndex(siblingCursor++);
                Ne2WindowFactory.BindStatRow(annualRow, GetLoc("ne2.city_technology.annual_experience"),
                    $"{city.AnnualExperience:+0.#;-0.#;0}", _defaultValueColor);

                for (int s = 0; s < city.Projects.Count; s++)
                {
                    var proj = city.Projects[s];
                    bool active = !string.IsNullOrEmpty(proj.TechnologyId);
                    var slotRow = AcquirePooledRow(_academyOverviewHost, _academyRowPool, ref rowCursor, "AcademyRow_");
                    slotRow.transform.SetSiblingIndex(siblingCursor++);
                    Ne2WindowFactory.BindStatRow(
                        slotRow,
                        $"{GetLoc("ne2.city_technology.project")} {s + 1}",
                        active ? GetLoc("ne2_tech_" + proj.TechnologyId + "_name") : GetLoc("ne2.city_technology.idle"),
                        active ? _defaultValueColor : Ne2WindowFactory.MutedColor);
                    Ne2WindowFactory.SetRowSprite(slotRow, active ? Ne2WindowFactory.ResolveTechSprite(proj.TechnologyId) : null);
                    slotRow.name_text.color = _rowPrefab != null ? _rowPrefab.name_text.color : Color.white;

                    if (active && proj.RequiredExperience > 0f)
                    {
                        var bar = AcquirePooledBar(_academyOverviewHost, _academyBarPool, ref barCursor, "AcademyBar_", 13f);
                        bar.Root.transform.SetSiblingIndex(siblingCursor++);
                        BindProjectProgress(bar, proj);
                    }
                }
            }

            while (_academyCardPool.Count < _otherCitiesScratch.Count)
                _academyCardPool.Add(CreateAcademyCityCard(_academyOverviewHost, _academyCardPool.Count));

            for (int c = 0; c < _academyCardPool.Count; c++)
            {
                var card = _academyCardPool[c];
                if (c < _otherCitiesScratch.Count)
                {
                    card.Root.transform.SetSiblingIndex(siblingCursor++);
                    BindAcademyCityCard(card, _otherCitiesScratch[c]);
                    card.Root.SetActive(true);
                }
                else
                {
                    card.Root.SetActive(false);
                }
            }

            DeactivateUnused(_academyRowPool, rowCursor);
            DeactivateUnusedBars(_academyBarPool, barCursor);
        }

        private AcademyCityCardVisual CreateAcademyCityCard(Transform parent, int index)
        {
            var cardGo = new GameObject("AcademyCityCard_" + index, typeof(RectTransform), typeof(Image), typeof(Button), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            cardGo.transform.SetParent(parent, false);

            var bg = cardGo.GetComponent<Image>();
            bg.sprite = _innerSlicedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, 0.55f);
            bg.raycastTarget = true;

            var outline = cardGo.AddComponent<Outline>();
            outline.effectColor = new Color(0.07f, 0.08f, 0.07f, 0.65f);
            outline.effectDistance = new Vector2(0.75f, -0.75f);

            var le = cardGo.GetComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.preferredWidth = 0f;

            var vLayout = cardGo.GetComponent<VerticalLayoutGroup>();
            vLayout.padding = new RectOffset(6, 6, 5, 5);
            vLayout.spacing = 3f;
            vLayout.childControlWidth = true;
            vLayout.childForceExpandWidth = true;
            vLayout.childControlHeight = true;
            vLayout.childForceExpandHeight = false;

            // Card header row
            var header = Ne2WindowFactory.CreateRect("Header", cardGo.transform);
            var headerLe = header.gameObject.AddComponent<LayoutElement>();
            headerLe.minHeight = 14f;
            headerLe.preferredHeight = 14f;

            var nameText = Ne2WindowFactory.CreateText("CityName", header, _nativeFontSize, Ne2WindowFactory.GoldAccentColor, TextAnchor.MiddleLeft);
            nameText.rectTransform.anchorMin = new Vector2(0f, 0f);
            nameText.rectTransform.anchorMax = new Vector2(0.55f, 1f);
            nameText.rectTransform.offsetMin = Vector2.zero;
            nameText.rectTransform.offsetMax = Vector2.zero;

            var metaText = Ne2WindowFactory.CreateText("CityMeta", header, Mathf.Max(5, _nativeFontSize - 1), _defaultValueColor, TextAnchor.MiddleRight);
            metaText.rectTransform.anchorMin = new Vector2(0.55f, 0f);
            metaText.rectTransform.anchorMax = new Vector2(1f, 1f);
            metaText.rectTransform.offsetMin = Vector2.zero;
            metaText.rectTransform.offsetMax = Vector2.zero;

            Ne2WindowFactory.CreateDivider(cardGo.transform, "CardDivider");

            var slotsHost = CreateVerticalHost("Slots", cardGo.transform, 2f);

            var card = new AcademyCityCardVisual
            {
                Root = cardGo,
                CityNameText = nameText,
                MetaText = metaText,
                SlotsHost = slotsHost
            };

            var btn = cardGo.GetComponent<Button>();
            btn.targetGraphic = bg;
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() =>
            {
                if (card.CityId <= 0) return;
                var target = World.world?.cities?.get(card.CityId);
                if (target != null && !target.isRekt())
                {
                    SelectedMetas.selected_city = target;
                    ScrollWindow.showWindow("city");
                }
            });

            return card;
        }

        private static void BindProjectProgress(Ne2ResearchBar bar, CityResearchProjectSnapshot project)
        {
            bool ready = project.Experience >= project.RequiredExperience;
            float ratio = ready ? project.Breakthrough : project.Experience / project.RequiredExperience;
            string stage = project.Paused ? "paused" : project.IsImprovement ? "improvement" : ready ? "breakthrough" : "accumulation";
            string reference = project.ReferenceActive ? $" · {GetLoc("ne2.city_technology.reference")} ×{CityTechnologySystem.ReferenceMultiplier:0.#}" : string.Empty;
            bar.Set(ratio, $"{GetLoc("ne2.city_technology." + stage)} {ratio:0%}{reference}");
        }

        private AcademyCardSlotVisual CreateAcademyCardSlot(Transform parent, int index)
        {
            var slotRoot = CreateVerticalHost("CardSlot_" + index, parent, 1f);
            var line = Ne2WindowFactory.CreateRect("Line", slotRoot);
            var h = line.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 3f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childForceExpandWidth = false;
            h.childControlHeight = true;
            h.childForceExpandHeight = false;
            var lineLe = line.gameObject.AddComponent<LayoutElement>();
            lineLe.minHeight = 13f;
            lineLe.preferredHeight = 13f;

            var techIcon = Ne2WindowFactory.CreateImage("TechIcon", line);
            techIcon.preserveAspect = true;
            var iconLe = techIcon.gameObject.AddComponent<LayoutElement>();
            iconLe.minWidth = 11f;
            iconLe.preferredWidth = 11f;
            iconLe.minHeight = 11f;
            iconLe.preferredHeight = 11f;
            techIcon.gameObject.SetActive(false);

            var labelText = Ne2WindowFactory.CreateText("SlotLabel", line, Mathf.Max(5, _nativeFontSize - 1), Ne2WindowFactory.MutedColor, TextAnchor.MiddleLeft);
            labelText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var lLe = labelText.gameObject.AddComponent<LayoutElement>();
            lLe.minHeight = 12f;

            var techText = Ne2WindowFactory.CreateText("SlotTech", line, Mathf.Max(5, _nativeFontSize - 1), _defaultValueColor, TextAnchor.MiddleRight);
            techText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var tLe = techText.gameObject.AddComponent<LayoutElement>();
            tLe.flexibleWidth = 1f;
            tLe.minHeight = 12f;

            var bar = Ne2WindowFactory.CreateResearchBar("SlotBar", slotRoot, 11f);
            bar.Root.SetActive(false);

            return new AcademyCardSlotVisual
            {
                Root = slotRoot.gameObject,
                TechIcon = techIcon,
                LabelText = labelText,
                TechText = techText,
                ProgressBar = bar
            };
        }

        private void BindAcademyCityCard(AcademyCityCardVisual card, CityResearchStatusSnapshot city)
        {
            card.CityId = city.CityId;
            card.CityNameText.font = LocalizedTextManager.current_font;
            card.CityNameText.text = city.CityName;
            card.MetaText.font = LocalizedTextManager.current_font;
            card.MetaText.text = $"{city.AnnualExperience:+0.#;-0.#;0} · {GetLoc("ne2.academy.active_techs")} {city.ActiveTechCount}";

            while (card.Slots.Count < city.Projects.Count)
                card.Slots.Add(CreateAcademyCardSlot(card.SlotsHost, card.Slots.Count));

            for (int s = 0; s < card.Slots.Count; s++)
            {
                var slot = card.Slots[s];
                if (s < city.Projects.Count)
                {
                    var proj = city.Projects[s];
                    bool active = !string.IsNullOrEmpty(proj.TechnologyId);
                    var sp = active ? Ne2WindowFactory.ResolveTechSprite(proj.TechnologyId) : null;
                    slot.TechIcon.sprite = sp;
                    slot.TechIcon.gameObject.SetActive(sp != null);
                    slot.LabelText.font = LocalizedTextManager.current_font;
                    slot.LabelText.text = $"{GetLoc("ne2.city_technology.project")} {s + 1}";
                    slot.TechText.font = LocalizedTextManager.current_font;
                    slot.TechText.text = active ? GetLoc("ne2_tech_" + proj.TechnologyId + "_name") : GetLoc("ne2.city_technology.idle");
                    slot.TechText.color = active ? _defaultValueColor : Ne2WindowFactory.MutedColor;

                    bool showBar = active && proj.RequiredExperience > 0f;
                    slot.ProgressBar.Root.SetActive(showBar);
                    if (showBar)
                        BindProjectProgress(slot.ProgressBar, proj);

                    slot.Root.SetActive(true);
                }
                else
                {
                    slot.Root.SetActive(false);
                }
            }
        }

        private void RefreshLibraryIntegrations(KingdomOverviewSnapshot snap)
        {
            int rowCursor = 0;
            int barCursor = 0;
            int siblingCursor = 0;

            if (_libraryJobsBanner != null)
            {
                _libraryJobsBanner.Root.transform.SetSiblingIndex(siblingCursor++);
                _libraryJobsBanner.Set(GetLoc("ne2.library.integrations_title"), snap.ActiveIntegrations.Count.ToString(), "ui/Icons/iconBooks");
            }

            for (int i = 0; i < snap.ActiveIntegrations.Count; i++)
            {
                var job = snap.ActiveIntegrations[i];
                var row = AcquirePooledRow(_libraryOverviewHost, _libraryRowPool, ref rowCursor, "LibraryRow_");
                row.transform.SetSiblingIndex(siblingCursor++);
                string topic = LM.Has("ne2_codex_" + job.DisplayTopicId + "_name")
                    ? GetLoc("ne2_codex_" + job.DisplayTopicId + "_name")
                    : GetLoc("ne2_tech_" + job.DisplayTopicId + "_name");
                Ne2WindowFactory.BindStatRow(row, topic, job.SourceCityName, _defaultValueColor, "ui/Icons/iconBooks");
                row.name_text.color = _rowPrefab != null ? _rowPrefab.name_text.color : Color.white;

                if (job.RequiredYears > 0f)
                {
                    var bar = AcquirePooledBar(_libraryOverviewHost, _libraryBarPool, ref barCursor, "LibraryBar_", 13f);
                    bar.Root.transform.SetSiblingIndex(siblingCursor++);
                    bar.Set(job.ProgressYears / job.RequiredYears, $"{job.ProgressYears:0.#} / {job.RequiredYears:0.#}");
                }
            }

            DeactivateUnused(_libraryRowPool, rowCursor);
            DeactivateUnusedBars(_libraryBarPool, barCursor);
        }

        private static KeyValueField AcquirePooledRow(Transform parent, List<KeyValueField> pool, ref int cursor, string prefix)
        {
            while (pool.Count <= cursor)
                pool.Add(Ne2WindowFactory.CreateStatRow(parent, prefix + pool.Count));
            var row = pool[cursor++];
            row.gameObject.SetActive(true);
            return row;
        }

        private static Ne2ResearchBar AcquirePooledBar(Transform parent, List<Ne2ResearchBar> pool, ref int cursor, string prefix, float height)
        {
            while (pool.Count <= cursor)
                pool.Add(Ne2WindowFactory.CreateResearchBar(prefix + pool.Count, parent, height));
            var bar = pool[cursor++];
            bar.Root.SetActive(true);
            return bar;
        }

        private static void DeactivateUnused(List<KeyValueField> pool, int usedCount)
        {
            for (int i = usedCount; i < pool.Count; i++)
                pool[i].gameObject.SetActive(false);
        }

        private static void DeactivateUnusedBars(List<Ne2ResearchBar> pool, int usedCount)
        {
            for (int i = usedCount; i < pool.Count; i++)
                pool[i].Root.SetActive(false);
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

        internal static bool IsCurrentAffair(Plot plot, Kingdom kingdom)
        {
            if (kingdom == null || kingdom.isRekt() || plot == null || plot.isRekt() || !plot.isActive() || plot.getAsset() == null) return false;
            var author = plot.getAuthor();
            return author != null && !author.isRekt() && author.isAlive() && author.kingdom == kingdom;
        }

        private void RefreshAffairs()
        {
            _nextAffairsRefresh = Time.unscaledTime + 1f;
            int index = 0;
            foreach (var plot in World.world.plots)
            {
                if (!IsCurrentAffair(plot, _targetKingdom)) continue;
                string label = GetLoc(plot.getAsset().getLocaleID()) + " · " + plot.getAuthor().getName();
                string progress = plot.getProgressMax() > 0f ? $"{plot.getProgressPercentage()}%  ▸" : "▸";
                WriteRow(ref index, label, progress, false);
                long plotId = plot.getID();
                var button = Ne2WindowFactory.MakeRowClickable(_rowPool[index - 1], () =>
                {
                    if (ScrollWindow.isAnimationActive()) return;
                    var current = World.world.plots.get(plotId);
                    if (!IsCurrentAffair(current, _targetKingdom))
                    {
                        RefreshAffairs();
                        return;
                    }
                    SelectedMetas.selected_plot = current;
                    ScrollWindow.showWindow("plot");
                });
                button.interactable = true;
            }
            if (index == 0) WriteRow(ref index, GetLoc("ne2.admin.no_affairs"), string.Empty, true);
            _visibleRowCount = index;
            _rowsHost.gameObject.SetActive(true);
            DeactivateUnused(_rowPool, index);
        }

        private void WriteRow(ref int index, string label, string val, bool muted)
        {
            while (_rowPool.Count <= index)
                _rowPool.Add(Ne2WindowFactory.CreateStatRow(_rowsHost, "DeptRow_" + _rowPool.Count));

            var row = _rowPool[index++];
            if (row.TryGetComponent<Button>(out var button))
            {
                button.onClick.RemoveAllListeners();
                button.interactable = false;
                if (row.background != null) row.background.raycastTarget = false;
            }
            row.gameObject.SetActive(true);
            Ne2WindowFactory.BindStatRow(row, label, val, muted ? Ne2WindowFactory.MutedColor : _defaultValueColor);
        }

        private static string GetLoc(string key) => Ne2WindowFactory.Localize(key);
    }
}
