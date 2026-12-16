using System;
using System.Linq;
using NewEra2.KingdomManagement;
using UnityEngine;
using UnityEngine.UI;

namespace NewEra2.UI
{
    /// <summary>
    /// Native-styled Kingdom Management overview tab injected into KingdomWindow.
    /// Removes metrics already displayed in HeaderContainer and provides 3 clickable quick-jump
    /// department cards (Admin Center / Capital Academy / Royal Library).
    /// </summary>
    public sealed class KingdomManagementTab : MonoBehaviour
    {
        internal const string TabName = "NewEra2KingdomManagementTab";
        private const string ContentName = "NewEra2KingdomManagementContent";

        private sealed class DeptJumpCard
        {
            public Text Title;
            public Text Summary;
        }

        private ScrollWindow _window;
        private LayoutElement _size;
        private Sprite _innerSlicedSprite;
        private int _nativeFontSize = 7;
        private KeyValueField _rowChiefAdmin;
        private KeyValueField _rowCulture;
        private DeptJumpCard _adminCard;
        private DeptJumpCard _academyCard;
        private DeptJumpCard _libraryCard;
        private Color _defaultValueColor;

        internal static void Ensure(KingdomWindow owner)
        {
            if (owner?.scroll_window == null) return;
            try
            {
                Ne2WindowFactory.EnsureSidebarTab(
                    owner.scroll_window,
                    TabName,
                    ContentName,
                    "ui/Icons/iconCrown",
                    "ne2.kingdom.tab_name",
                    "ne2.kingdom.tab_desc",
                    (rootGo, _) =>
                    {
                        var view = rootGo.AddComponent<KingdomManagementTab>();
                        view._window = owner.scroll_window;
                        view._size = rootGo.GetComponent<LayoutElement>();
                        view._innerSlicedSprite = SpriteTextureLoader.getSprite("ui/special/windowInnerSliced");
                        view.Build(owner);
                    },
                    null,
                    out _,
                    out var contentTf,
                    tab =>
                    {
                        var le = tab.GetComponent<LayoutElement>() ?? tab.gameObject.AddComponent<LayoutElement>();
                        le.ignoreLayout = true;
                        if (tab.GetComponent<KingdomManagementTabPlacement>() == null)
                            tab.gameObject.AddComponent<KingdomManagementTabPlacement>();
                    });

                if (contentTf != null && contentTf.gameObject.activeInHierarchy)
                    contentTf.GetComponent<KingdomManagementTab>()?.Refresh();
            }
            catch (Exception e)
            {
                ModClass.LogWarning("KingdomManagementTab injection failed: " + e);
            }
        }

        private void Build(KingdomWindow owner)
        {
            float width = Ne2WindowFactory.ResolveContentWidth(owner.scroll_window);
            var rootRect = (RectTransform)transform;
            rootRect.sizeDelta = new Vector2(width, 0f);
            _size.minWidth = width;
            _size.preferredWidth = width;
            _size.flexibleWidth = 0f;

            _rowChiefAdmin = Ne2WindowFactory.CreateStatRow(transform, "RowChiefAdmin", "ui/Icons/iconKings");
            _defaultValueColor = _rowChiefAdmin.value.color;
            _nativeFontSize = _rowChiefAdmin.name_text.fontSize;
            Ne2WindowFactory.MakeRowClickable(_rowChiefAdmin, () =>
            {
                var king = SelectedMetas.selected_kingdom?.king;
                if (king != null && !king.isRekt() && !ScrollWindow.isAnimationActive())
                {
                    SelectedUnit.select(king);
                    ScrollWindow.showWindow("unit");
                }
            });

            _rowCulture = Ne2WindowFactory.CreateStatRow(transform, "RowCulture", "ui/Icons/iconCulture");
            Ne2WindowFactory.MakeRowClickable(_rowCulture, () =>
            {
                var cul = SelectedMetas.selected_kingdom?.culture;
                if (cul != null && !cul.isRekt() && !ScrollWindow.isAnimationActive())
                {
                    SelectedMetas.selected_culture = cul;
                    ScrollWindow.showWindow("culture");
                }
            });

            _adminCard = CreateDeptJumpCard("CardAdmin", "ui/Icons/iconCrown", KingdomDepartmentIds.AdminCenter);
            _academyCard = CreateDeptJumpCard("CardAcademy", "ui/Icons/iconKnowledge", KingdomDepartmentIds.CapitalAcademy);
            _libraryCard = CreateDeptJumpCard("CardLibrary", "ui/Icons/iconBooks", KingdomDepartmentIds.RoyalLibrary);
        }

        private DeptJumpCard CreateDeptJumpCard(string name, string iconPath, string departmentId)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(transform, false);

            var bg = go.GetComponent<Image>();
            bg.sprite = _innerSlicedSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1f, 1f, 1f, 0.50f);
            bg.raycastTarget = true;

            var le = go.GetComponent<LayoutElement>();
            le.minHeight = 32f;
            le.preferredHeight = 32f;

            var h = go.GetComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(6, 6, 4, 4);
            h.spacing = 6f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = true;
            h.childForceExpandWidth = false;
            h.childControlHeight = true;
            h.childForceExpandHeight = false;

            var icon = Ne2WindowFactory.CreateImage("Icon", go.transform);
            icon.sprite = Ne2WindowFactory.LoadIconSprite(iconPath);
            icon.preserveAspect = true;
            var iLe = icon.gameObject.AddComponent<LayoutElement>();
            iLe.minWidth = 18f;
            iLe.preferredWidth = 18f;
            iLe.minHeight = 18f;
            iLe.preferredHeight = 18f;

            var textCol = Ne2WindowFactory.CreateRect("TextCol", go.transform);
            var v = textCol.gameObject.AddComponent<VerticalLayoutGroup>();
            v.spacing = 1f;
            v.childAlignment = TextAnchor.MiddleLeft;
            v.childControlWidth = true;
            v.childForceExpandWidth = true;
            v.childControlHeight = true;
            v.childForceExpandHeight = false;
            var colLe = textCol.gameObject.AddComponent<LayoutElement>();
            colLe.flexibleWidth = 1f;
            colLe.minHeight = 24f;

            var title = Ne2WindowFactory.CreateText("Title", textCol, _nativeFontSize, Ne2WindowFactory.GoldAccentColor, TextAnchor.MiddleLeft);
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            var tLe = title.gameObject.AddComponent<LayoutElement>();
            tLe.minHeight = 12f;

            var summary = Ne2WindowFactory.CreateText("Summary", textCol, Mathf.Max(5, _nativeFontSize - 1), Ne2WindowFactory.MutedColor, TextAnchor.MiddleLeft);
            summary.horizontalOverflow = HorizontalWrapMode.Overflow;
            var sLe = summary.gameObject.AddComponent<LayoutElement>();
            sLe.minHeight = 11f;

            var arrow = Ne2WindowFactory.CreateText("Arrow", go.transform, _nativeFontSize, Ne2WindowFactory.GoldAccentColor, TextAnchor.MiddleRight);
            arrow.text = "\u25B8";
            var aLe = arrow.gameObject.AddComponent<LayoutElement>();
            aLe.minWidth = 10f;
            aLe.preferredWidth = 10f;

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = bg;
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => KingdomDepartmentsWindow.Open(SelectedMetas.selected_kingdom, departmentId));

            return new DeptJumpCard { Title = title, Summary = summary };
        }

        private void OnEnable()
        {
            if (_window != null) Refresh();
        }

        internal void Refresh()
        {
            var mod = ModClass.I;
            var kingdom = SelectedMetas.selected_kingdom;
            if (mod == null || kingdom == null || kingdom.isRekt() || _rowChiefAdmin == null) return;

            var snap = mod.KingdomDepartmentProvider.BuildSnapshot(kingdom);

            string adminText = string.IsNullOrEmpty(snap.ChiefAdminName)
                ? Ne2WindowFactory.Localize("ne2.ui.vacant")
                : $"{snap.ChiefAdminName} ({snap.ChiefAdminStewardship})";
            BindRow(_rowChiefAdmin, "ne2.kingdom.row_chief_admin", adminText, string.IsNullOrEmpty(snap.ChiefAdminName));

            string cultureText = string.IsNullOrEmpty(snap.CultureName)
                ? Ne2WindowFactory.Localize("ne2.ui.none")
                : $"{snap.CultureName} ({snap.CultureCompletedNodes})";
            BindRow(_rowCulture, "ne2.kingdom.row_culture", cultureText, string.IsNullOrEmpty(snap.CultureName));

            var devNode = !string.IsNullOrEmpty(snap.DevSlotNodeId) ? mod.KingdomDevLibrary?.Get(snap.DevSlotNodeId) : null;
            string adminSummary = devNode != null
                ? $"{Ne2WindowFactory.Localize(devNode.getLocaleID())} · {Ne2WindowFactory.Localize(snap.AppointmentRouteKey)}"
                : $"{Ne2WindowFactory.Localize("ne2.dev.row_unlocked")} {snap.DevUnlockedCount} · {Ne2WindowFactory.Localize(snap.AppointmentRouteKey)}";
            BindCard(_adminCard, "ne2.dept.admin_center", adminSummary, false);

            string academySummary = snap.AcademyEstablished
                ? $"{Ne2WindowFactory.Localize(snap.AcademyStatusKey)} · {(string.IsNullOrEmpty(snap.ChiefScientistName) ? Ne2WindowFactory.Localize("ne2.ui.vacant_fallback") : snap.ChiefScientistName)}"
                : Ne2WindowFactory.Localize(snap.AcademyStatusKey);
            BindCard(_academyCard, "ne2.dept.capital_academy", academySummary, !snap.AcademyEstablished);

            string librarySummary = snap.LibraryEstablished
                ? $"{Ne2WindowFactory.Localize("ne2.library.row_recorded_books")} {snap.RecordedTechBookCount} · {Mathf.RoundToInt(snap.SpreadStrength * 100f)}%"
                : Ne2WindowFactory.Localize("ne2.status.no_capital_library");
            BindCard(_libraryCard, "ne2.dept.royal_library", librarySummary, !snap.LibraryEstablished);
        }

        private static void BindCard(DeptJumpCard card, string titleKey, string summary, bool muted)
        {
            if (card == null) return;
            card.Title.font = LocalizedTextManager.current_font;
            card.Title.text = Ne2WindowFactory.Localize(titleKey);
            card.Summary.font = LocalizedTextManager.current_font;
            card.Summary.text = summary;
            card.Summary.color = muted ? Ne2WindowFactory.MutedColor : new Color(0.84f, 0.88f, 0.80f, 1f);
        }

        private void BindRow(KeyValueField row, string labelKey, string value, bool muted)
        {
            Ne2WindowFactory.BindStatRow(
                row,
                Ne2WindowFactory.Localize(labelKey),
                value,
                muted ? Ne2WindowFactory.MutedColor : _defaultValueColor);
        }
    }

    internal sealed class KingdomManagementTabPlacement : MonoBehaviour
    {
        private bool _pending;

        private void OnEnable() => _pending = true;

        private void LateUpdate()
        {
            if (!_pending) return;
            _pending = false;

            var tab = GetComponent<WindowMetaTab>();
            if (tab == null || tab.container == null) return;
            var tabs = tab.container;
            var container = (RectTransform)tabs.transform;
            LayoutRebuilder.ForceRebuildLayoutImmediate(container);

            var nativeTabs = tabs._tabs
                .Where(item => item != null && item != tab && item.gameObject.activeInHierarchy
                    && (item._canvas_group == null || item._canvas_group.alpha > 0.01f))
                .OrderByDescending(item => item.transform.localPosition.y)
                .ToArray();
            if (nativeTabs.Length == 0) return;

            var source = (RectTransform)nativeTabs[0].transform;
            var rect = (RectTransform)transform;
            rect.anchorMin = source.anchorMin;
            rect.anchorMax = source.anchorMax;
            rect.pivot = source.pivot;
            rect.sizeDelta = source.sizeDelta;

            var followingTab = nativeTabs[0];
            float y = source.localPosition.y + source.rect.height;
            for (int i = 1; i < nativeTabs.Length; i++)
            {
                var above = (RectTransform)nativeTabs[i - 1].transform;
                var below = (RectTransform)nativeTabs[i].transform;
                float gapTop = above.localPosition.y + above.rect.yMin;
                float gapBottom = below.localPosition.y + below.rect.yMax;
                if (gapTop - gapBottom + 0.1f < rect.rect.height) continue;
                y = (gapTop + gapBottom) * 0.5f - rect.rect.center.y;
                followingTab = nativeTabs[i];
                break;
            }

            rect.anchoredPosition = source.anchoredPosition + new Vector2(0f, y - source.localPosition.y);
            int idxBefore = followingTab.transform.GetSiblingIndex();
            if (transform.GetSiblingIndex() < idxBefore) idxBefore--;
            transform.SetSiblingIndex(idxBefore);
            tabs._tabs.Remove(tab);
            tabs._tabs.Insert(tabs._tabs.IndexOf(followingTab), tab);
            tabs.refillTabsWithContent();
        }
    }
}
